using System.Net;
using System.Text;
using System.Text.Json;
using GoDutchSnelStartWebApp.Application.Configuration;
using GoDutchSnelStartWebApp.Application.GoDutchPartner;
using GoDutchSnelStartWebApp.Application.GoDutchPartner.Dtos;
using GoDutchSnelStartWebApp.Application.GoDutchPartner.Interfaces;
using GoDutchSnelStartWebApp.Infrastructure.ExternalServices.GoDutch;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using Xunit;

namespace GoDutchSnelStartWebApp.Tests.GoDutchPartner;

public class GoDutchPartnerClientTests
{
    private const string OnboardingJson = """
        {"id":"123e4567-e89b-12d3-a456-426614174000","external_reference":"tenant-1","type":"company",
         "status":"pending","onboarding_url":"https://app.godutch.com/onboard/abc","errors":null,
         "account_holder_status":null,"kvk_number":null,"created_at":"2026-12-10T13:13:36.145Z",
         "updated_at":"2026-12-10T13:13:36.145Z"}
        """;

    private const string ManagerJson = """
        {"manager_key":"mk-new","name":"Tenant 1","email":"a@b.nl","external_id":"tenant-1",
         "is_active":true,"created_at":"2026-12-10T13:11:53.191Z","signup_url":"https://godutch.com/signup/mk-new"}
        """;

    [Fact]
    public async Task TestConnectionAsync_ParsesPartnerProfile()
    {
        var handler = new RecordingHandler((_, _) => Json(HttpStatusCode.OK,
            """{"name":"Padans B.V.","type":"INTEGRATION","capabilities":["onboarding"]}"""));
        var (client, _) = Create(handler);

        var result = await client.TestConnectionAsync();

        Assert.True(result.Success);
        Assert.Equal("Padans B.V.", result.PartnerName);
        Assert.Equal("INTEGRATION", result.PartnerType);
        Assert.Equal(new[] { "onboarding" }, result.Capabilities);
        Assert.Equal("https://backend.godutch.com/api/v2/partners/me", handler.Requests.Single().Uri);
    }

    [Fact]
    public async Task TestConnectionAsync_WithoutCredentials_ReturnsConfigStage()
    {
        var handler = new RecordingHandler((_, _) => Json(HttpStatusCode.OK, "{}"));
        var (client, _) = Create(handler, new GoDutchGlobalOptions());

        var result = await client.TestConnectionAsync();

        Assert.False(result.Success);
        Assert.Equal("config", result.Stage);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task CreateOnboardingAsync_SendsV3Body_WithManagerToken()
    {
        var handler = new RecordingHandler((_, _) => Json(HttpStatusCode.Created, OnboardingJson));
        var (client, tokens) = Create(handler);

        var result = await client.CreateOnboardingAsync(
            new CreateGoDutchOnboardingRequest
            {
                Type = "company",
                ExternalReference = "tenant-1",
                Email = " klant@example.com ",
                SendInvitation = true
            },
            managerKey: "mk-1");

        var request = handler.Requests.Single();
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("https://backend.godutch.com/api/v2/partners/onboardings", request.Uri);
        Assert.Equal("Bearer tok-mk-1", request.Authorization);

        using var body = JsonDocument.Parse(request.Body);
        Assert.Equal("company", body.RootElement.GetProperty("type").GetString());
        Assert.Equal("tenant-1", body.RootElement.GetProperty("external_reference").GetString());
        Assert.True(body.RootElement.GetProperty("send_invitation").GetBoolean());
        Assert.Equal("klant@example.com", body.RootElement.GetProperty("data").GetProperty("email").GetString());

        Assert.Equal("123e4567-e89b-12d3-a456-426614174000", result.Id);
        Assert.Equal("pending", result.Status);
        Assert.Equal("https://app.godutch.com/onboard/abc", result.OnboardingUrl);
        tokens.Verify(x => x.GetTokenAsync("mk-1", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task CreateOnboardingAsync_WithoutEmail_Throws_WithoutHttpCall()
    {
        var handler = new RecordingHandler((_, _) => Json(HttpStatusCode.Created, OnboardingJson));
        var (client, _) = Create(handler);

        await Assert.ThrowsAsync<ArgumentException>(() =>
            client.CreateOnboardingAsync(new CreateGoDutchOnboardingRequest { Email = " " }, null));
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task GetOnboardingAsync_ErrorStatus_ThrowsApiException()
    {
        var handler = new RecordingHandler((_, _) => Json(HttpStatusCode.Forbidden, """{"detail":"nope"}"""));
        var (client, _) = Create(handler);

        var ex = await Assert.ThrowsAsync<GoDutchApiException>(() => client.GetOnboardingAsync("abc", null));

        Assert.Equal(403, ex.StatusCode);
        Assert.Equal("https://backend.godutch.com/api/v2/partners/onboardings/abc", handler.Requests.Single().Uri);
    }

    [Fact]
    public async Task SendAsync_On401_RefreshesTokenOnce_AndRetries()
    {
        var handler = new RecordingHandler((_, n) => n == 1
            ? Json(HttpStatusCode.Unauthorized, "{}")
            : Json(HttpStatusCode.OK, OnboardingJson));
        var (client, tokens) = Create(handler);

        var result = await client.GetOnboardingAsync("abc", "mk-1");

        Assert.Equal("pending", result.Status);
        Assert.Equal(2, handler.Requests.Count);
        tokens.Verify(x => x.Invalidate("mk-1"), Times.Once);
    }

    [Fact]
    public async Task RefreshManagerKeyAsync_Success_UsesPartnerToken_AndHeader()
    {
        var handler = new RecordingHandler((_, _) => Json(HttpStatusCode.OK, ManagerJson));
        var (client, tokens) = Create(handler);

        var result = await client.RefreshManagerKeyAsync("mk-old");

        Assert.Equal(GoDutchManagerKeyRefreshOutcome.Refreshed, result.Outcome);
        Assert.Equal("mk-new", result.Manager!.ManagerKey);
        Assert.Equal("tenant-1", result.Manager.ExternalId);

        var request = handler.Requests.Single();
        Assert.Equal("https://backend.godutch.com/api/v2/partners/managers/refresh", request.Uri);
        Assert.Equal("mk-old", request.ManagerKeyHeader);
        Assert.Equal("Bearer tok-partner", request.Authorization);
        tokens.Verify(x => x.Invalidate("mk-old"), Times.Once);
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest, GoDutchManagerKeyRefreshOutcome.NotYetDue)]
    [InlineData(HttpStatusCode.NotFound, GoDutchManagerKeyRefreshOutcome.InvalidOrExpired)]
    public async Task RefreshManagerKeyAsync_MapsStatusToOutcome(HttpStatusCode status, GoDutchManagerKeyRefreshOutcome expected)
    {
        var handler = new RecordingHandler((_, _) => Json(status, "{}"));
        var (client, _) = Create(handler);

        var result = await client.RefreshManagerKeyAsync("mk-old");

        Assert.Equal(expected, result.Outcome);
        Assert.Null(result.Manager);
    }

    [Fact]
    public async Task GetAccountsAsync_ParsesBareArray_WithManagerToken()
    {
        const string accountsJson = """
            [
              {"id":"ACC-1","name":"My Account","status":"Opened","iban":"NL91SNSB0417164300",
               "account_holder_id":"AH-1","holder":{"name":"Acme B.V."}}
            ]
            """;
        var handler = new RecordingHandler((_, _) => Json(HttpStatusCode.OK, accountsJson));
        var (client, tokens) = Create(handler);

        var accounts = await client.GetAccountsAsync("mk-1");

        var account = Assert.Single(accounts);
        Assert.Equal("ACC-1", account.Id);
        Assert.Equal("NL91SNSB0417164300", account.Iban);
        Assert.Equal("Acme B.V.", account.Holder!.Name);
        Assert.Equal("https://backend.godutch.com/api/v2/partners/accounts", handler.Requests.Single().Uri);
        tokens.Verify(x => x.GetTokenAsync("mk-1", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task GetAccountTransactionsAsync_ParsesBareArray()
    {
        const string transactionsJson = """
            [{"id":"tx-1","amount":{"currency":"EUR","value":"12.34"},"side":"Credit","status":"Booked",
              "booking_date":"2026-12-01T10:00:00Z","label":"Test"}]
            """;
        var handler = new RecordingHandler((_, _) => Json(HttpStatusCode.OK, transactionsJson));
        var (client, _) = Create(handler);

        var transactions = await client.GetAccountTransactionsAsync("ACC-1", "mk-1");

        var tx = Assert.Single(transactions);
        Assert.Equal("tx-1", tx.Id);
        Assert.Equal("12.34", tx.Amount!.Value);
        Assert.Equal("https://backend.godutch.com/api/v2/partners/accounts/ACC-1/transactions", handler.Requests.Single().Uri);
    }

    [Fact]
    public async Task GetAccountTransactionsAsync_ParsesResultsEnvelope()
    {
        const string transactionsJson = """
            {"results":[{"id":"tx-1","amount":{"currency":"EUR","value":"5.00"},"side":"Debit","status":"Booked",
              "booking_date":"2026-12-01T10:00:00Z"}]}
            """;
        var handler = new RecordingHandler((_, _) => Json(HttpStatusCode.OK, transactionsJson));
        var (client, _) = Create(handler);

        var transactions = await client.GetAccountTransactionsAsync("ACC-1", "mk-1");

        var tx = Assert.Single(transactions);
        Assert.Equal("tx-1", tx.Id);
        Assert.Equal("Debit", tx.Side);
    }

    [Fact]
    public async Task GetAccountTransactionsAsync_UnexpectedShape_ReturnsEmpty_WithoutThrowing()
    {
        var handler = new RecordingHandler((_, _) => Json(HttpStatusCode.OK, """{"unexpected":true}"""));
        var (client, _) = Create(handler);

        var transactions = await client.GetAccountTransactionsAsync("ACC-1", "mk-1");

        Assert.Empty(transactions);
    }

    [Fact]
    public async Task CreateManagerAsync_PostsNameEmailExternalId()
    {
        var handler = new RecordingHandler((_, _) => Json(HttpStatusCode.Created, ManagerJson));
        var (client, _) = Create(handler);

        var manager = await client.CreateManagerAsync(new CreateGoDutchManagerRequest
        {
            Name = "Tenant 1",
            Email = "a@b.nl",
            ExternalId = "tenant-1"
        });

        using var body = JsonDocument.Parse(handler.Requests.Single().Body);
        Assert.Equal("Tenant 1", body.RootElement.GetProperty("name").GetString());
        Assert.Equal("tenant-1", body.RootElement.GetProperty("external_id").GetString());
        Assert.Equal("mk-new", manager.ManagerKey);
        Assert.Equal("https://godutch.com/signup/mk-new", manager.SignupUrl);
    }

    private static (GoDutchPartnerClient Client, Mock<IGoDutchAccessTokenProvider> Tokens) Create(
        RecordingHandler handler,
        GoDutchGlobalOptions? options = null)
    {
        options ??= new GoDutchGlobalOptions { ClientId = "cid", ClientSecret = "secret" };

        var factory = new Mock<IHttpClientFactory>();
        factory.Setup(x => x.CreateClient(It.IsAny<string>())).Returns(() => new HttpClient(handler, disposeHandler: false));

        var monitor = new Mock<IOptionsMonitor<GoDutchGlobalOptions>>();
        monitor.Setup(x => x.CurrentValue).Returns(options);

        var tokens = new Mock<IGoDutchAccessTokenProvider>();
        tokens
            .Setup(x => x.GetTokenAsync(It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string? key, CancellationToken _) =>
                new GoDutchAccessToken("tok-" + (key ?? "partner"), DateTimeOffset.UtcNow.AddHours(1), "read write"));

        var client = new GoDutchPartnerClient(
            factory.Object, tokens.Object, monitor.Object, NullLogger<GoDutchPartnerClient>.Instance);

        return (client, tokens);
    }

    private static HttpResponseMessage Json(HttpStatusCode status, string body) =>
        new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private sealed record RecordedRequest(HttpMethod Method, string Uri, string Body, string? Authorization, string? ManagerKeyHeader);

    private sealed class RecordingHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, int, HttpResponseMessage> _respond;

        public RecordingHandler(Func<HttpRequestMessage, int, HttpResponseMessage> respond) => _respond = respond;

        public List<RecordedRequest> Requests { get; } = new();

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var body = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(ct);
            request.Headers.TryGetValues("X-Manager-Key", out var managerKeys);
            Requests.Add(new RecordedRequest(
                request.Method,
                request.RequestUri!.ToString(),
                body,
                request.Headers.Authorization?.ToString(),
                managerKeys?.FirstOrDefault()));
            return _respond(request, Requests.Count);
        }
    }
}
