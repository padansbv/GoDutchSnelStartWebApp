using System.Net;
using System.Text;
using GoDutchSnelStartWebApp.Application.Abstractions.Repositories;
using GoDutchSnelStartWebApp.Application.Abstractions.Security;
using GoDutchSnelStartWebApp.Application.Configuration;
using GoDutchSnelStartWebApp.Domain.Entities;
using GoDutchSnelStartWebApp.Infrastructure.ExternalServices.GoDutch;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using Xunit;

namespace GoDutchSnelStartWebApp.Tests.GoDutchAccounts;

public class GoDutchAccountLookupConnectionTestTests
{
    private static readonly Guid TenantId = Guid.NewGuid();

    [Fact]
    public async Task TestConnectionAsync_Success_SendsBasicAuthToAccounts()
    {
        HttpRequestMessage? captured = null;
        var service = Create(
            new TenantGoDutchConnection { TenantId = TenantId, ApiBaseUrl = "https://backend.godutch.com", Username = "user", PasswordEncrypted = "enc", IsActive = true },
            req => { captured = req; return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("""{"results":[]}""") }; });

        var result = await service.TestConnectionAsync(TenantId);

        Assert.True(result.Success);
        Assert.Equal(200, result.StatusCode);
        Assert.Equal("https://backend.godutch.com/api/accounts", captured!.RequestUri!.ToString());
        Assert.Equal("Basic", captured.Headers.Authorization!.Scheme);
        Assert.Equal(Convert.ToBase64String(Encoding.UTF8.GetBytes("user:secret")), captured.Headers.Authorization.Parameter);
    }

    [Fact]
    public async Task TestConnectionAsync_Unauthorized_ReturnsFailureWithoutThrowing()
    {
        var service = Create(
            new TenantGoDutchConnection { TenantId = TenantId, ApiBaseUrl = "https://backend.godutch.com/", Username = "user", PasswordEncrypted = "enc", IsActive = false },
            _ => new HttpResponseMessage(HttpStatusCode.Unauthorized) { Content = new StringContent("""{"detail":"Invalid username/password."}""") });

        var result = await service.TestConnectionAsync(TenantId);

        Assert.False(result.Success);
        Assert.Equal(401, result.StatusCode);
        Assert.Contains("weigert", result.Message);
        Assert.Contains("Invalid username/password.", result.Message);
    }

    [Fact]
    public async Task TestConnectionAsync_NoConnection_DoesNotCallGoDutch()
    {
        var called = false;
        var service = Create(null, _ => { called = true; return new HttpResponseMessage(HttpStatusCode.OK); });

        var result = await service.TestConnectionAsync(TenantId);

        Assert.False(result.Success);
        Assert.False(called);
    }

    private static GoDutchAccountLookupService Create(
        TenantGoDutchConnection? connection,
        Func<HttpRequestMessage, HttpResponseMessage> respond)
    {
        var connections = new Mock<ITenantGoDutchConnectionRepository>();
        connections.Setup(x => x.GetByTenantIdAsync(TenantId, It.IsAny<CancellationToken>())).ReturnsAsync(connection);

        var encryption = new Mock<ISecretEncryptionService>();
        encryption.Setup(x => x.Decrypt("enc")).Returns("secret");

        return new GoDutchAccountLookupService(
            new HttpClient(new StubHandler(respond)),
            connections.Object,
            Mock.Of<IBankAccountRepository>(),
            Mock.Of<ITenantRepository>(),
            encryption.Object,
            NullLogger<GoDutchAccountLookupService>.Instance,
            Options.Create(new GoDutchApiRetryOptions()));
    }

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(respond(request));
    }
}
