using System.Net;
using GoDutchSnelStartWebApp.Application.Configuration;
using GoDutchSnelStartWebApp.Application.GoDutchPartner;
using GoDutchSnelStartWebApp.Infrastructure.ExternalServices.GoDutch;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using Xunit;

namespace GoDutchSnelStartWebApp.Tests.GoDutchPartner;

public class GoDutchAccessTokenProviderTests
{
    private const string TokenJson =
        """{"access_token":"tok-1","token_type":"Bearer","expires_in":3600,"scope":"read write"}""";

    [Fact]
    public async Task GetTokenAsync_PostsClientCredentials_AndCachesToken()
    {
        var handler = new RecordingHandler(_ => Json(HttpStatusCode.OK, TokenJson));
        var provider = CreateProvider(handler, new ManualTimeProvider());

        var first = await provider.GetTokenAsync(null);
        var second = await provider.GetTokenAsync(null);

        Assert.Equal("tok-1", first.AccessToken);
        Assert.Equal("read write", first.Scope);
        Assert.Same(first, second);
        Assert.Single(handler.Requests);

        var request = handler.Requests[0];
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("https://backend.godutch.com/api/v2/oauth/token/", request.Uri);
        Assert.Contains("grant_type=client_credentials", request.Body);
        Assert.Contains("client_id=cid", request.Body);
        Assert.Contains("client_secret=secret", request.Body);
        Assert.DoesNotContain("manager_key", request.Body);
    }

    [Fact]
    public async Task GetTokenAsync_WithManagerKey_SendsManagerKey_AndUsesSeparateCacheEntry()
    {
        var handler = new RecordingHandler(_ => Json(HttpStatusCode.OK, TokenJson));
        var provider = CreateProvider(handler, new ManualTimeProvider());

        await provider.GetTokenAsync(null);
        await provider.GetTokenAsync("mk-123");
        await provider.GetTokenAsync("mk-123");

        Assert.Equal(2, handler.Requests.Count);
        Assert.Contains("manager_key=mk-123", handler.Requests[1].Body);
    }

    [Fact]
    public async Task GetTokenAsync_RefreshesShortlyBeforeExpiry()
    {
        var time = new ManualTimeProvider();
        var handler = new RecordingHandler(_ => Json(HttpStatusCode.OK, TokenJson));
        var provider = CreateProvider(handler, time);

        await provider.GetTokenAsync(null);

        time.Advance(TimeSpan.FromSeconds(3600 - 61));
        await provider.GetTokenAsync(null);
        Assert.Single(handler.Requests);

        time.Advance(TimeSpan.FromSeconds(2));
        await provider.GetTokenAsync(null);
        Assert.Equal(2, handler.Requests.Count);
    }

    [Fact]
    public async Task Invalidate_ForcesNewTokenRequest()
    {
        var handler = new RecordingHandler(_ => Json(HttpStatusCode.OK, TokenJson));
        var provider = CreateProvider(handler, new ManualTimeProvider());

        await provider.GetTokenAsync(null);
        provider.Invalidate(null);
        await provider.GetTokenAsync(null);

        Assert.Equal(2, handler.Requests.Count);
    }

    [Fact]
    public async Task GetTokenAsync_ErrorResponse_ThrowsAuthenticationException()
    {
        var handler = new RecordingHandler(_ => Json(HttpStatusCode.Unauthorized, """{"error":"invalid_client"}"""));
        var provider = CreateProvider(handler, new ManualTimeProvider());

        var ex = await Assert.ThrowsAsync<GoDutchAuthenticationException>(() => provider.GetTokenAsync(null));

        Assert.Equal(401, ex.StatusCode);
        Assert.Contains("invalid_client", ex.Message);
    }

    [Fact]
    public async Task GetTokenAsync_WithoutConfiguredCredentials_Throws_WithoutHttpCall()
    {
        var handler = new RecordingHandler(_ => Json(HttpStatusCode.OK, TokenJson));
        var provider = CreateProvider(handler, new ManualTimeProvider(), new GoDutchGlobalOptions());

        await Assert.ThrowsAsync<InvalidOperationException>(() => provider.GetTokenAsync(null));
        Assert.Empty(handler.Requests);
    }

    private static GoDutchAccessTokenProvider CreateProvider(
        RecordingHandler handler,
        TimeProvider time,
        GoDutchGlobalOptions? options = null)
    {
        options ??= new GoDutchGlobalOptions { ClientId = "cid", ClientSecret = "secret" };

        var factory = new Mock<IHttpClientFactory>();
        factory.Setup(x => x.CreateClient(It.IsAny<string>())).Returns(() => new HttpClient(handler, disposeHandler: false));

        var monitor = new Mock<IOptionsMonitor<GoDutchGlobalOptions>>();
        monitor.Setup(x => x.CurrentValue).Returns(options);

        return new GoDutchAccessTokenProvider(
            factory.Object,
            monitor.Object,
            time,
            NullLogger<GoDutchAccessTokenProvider>.Instance);
    }

    private static HttpResponseMessage Json(HttpStatusCode status, string body) =>
        new(status) { Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json") };

    private sealed record RecordedRequest(HttpMethod Method, string Uri, string Body);

    private sealed class RecordingHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _respond;

        public RecordingHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) => _respond = respond;

        public List<RecordedRequest> Requests { get; } = new();

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var body = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(ct);
            Requests.Add(new RecordedRequest(request.Method, request.RequestUri!.ToString(), body));
            return _respond(request);
        }
    }

    private sealed class ManualTimeProvider : TimeProvider
    {
        private DateTimeOffset _now = new(2026, 12, 10, 9, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan by) => _now += by;
    }
}
