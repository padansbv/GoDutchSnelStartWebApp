using System.Net;
using GoDutchSnelStartWebApp.Application.Abstractions.Repositories;
using GoDutchSnelStartWebApp.Application.Abstractions.Security;
using GoDutchSnelStartWebApp.Application.Configuration;
using GoDutchSnelStartWebApp.Application.GoDutchPartner.Dtos;
using GoDutchSnelStartWebApp.Application.GoDutchPartner.Interfaces;
using GoDutchSnelStartWebApp.Domain.Entities;
using GoDutchSnelStartWebApp.Infrastructure.ExternalServices.GoDutch;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using Xunit;

namespace GoDutchSnelStartWebApp.Tests.GoDutchPartner;

public class GoDutchAccountLookupRouterTests
{
    private static readonly Guid TenantId = Guid.NewGuid();

    [Fact]
    public async Task GetAccountsAsync_NoManagedIntegration_UsesV1()
    {
        var v1Calls = 0;
        var router = Create(
            integration: null,
            v1Handler: _ => { v1Calls++; return OkJson("""{"results":[]}"""); },
            partnerClientSetup: null);

        await router.GetAccountsAsync(TenantId);

        Assert.Equal(1, v1Calls);
    }

    [Fact]
    public async Task GetAccountsAsync_UseV2ForSyncWithActiveManager_UsesV2_AndDoesNotCallV1()
    {
        var v1Calls = 0;
        var integration = ActiveManagerIntegration();

        var router = Create(
            integration,
            v1Handler: _ => { v1Calls++; return OkJson("""{"results":[]}"""); },
            partnerClientSetup: client => client
                .Setup(x => x.GetAccountsAsync("mk-plain", It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<GoDutchPartnerAccountDto>
                {
                    new() { Id = "ACC-1", Iban = "NL91SNSB0417164300", Name = "Acme" }
                }));

        var result = await router.GetAccountsAsync(TenantId);

        Assert.Equal(0, v1Calls);
        Assert.Contains(result, x => x.GoDutchAccountId == "ACC-1");
    }

    [Fact]
    public async Task GetAccountsAsync_UseV2ForSyncButManagerKeyExpiredSince_FallsBackToV1()
    {
        var v1Calls = 0;

        // UseV2ForSync kan niet op true gezet worden zonder actieve manager (domeinregel), maar de
        // manager-key kan daarna alsnog verlopen terwijl UseV2ForSync true blijft staan.
        var integration = ActiveManagerIntegration();
        integration.MarkManagerKeyExpired(DateTime.UtcNow);

        var router = Create(
            integration,
            v1Handler: _ => { v1Calls++; return OkJson("""{"results":[]}"""); },
            partnerClientSetup: null);

        await router.GetAccountsAsync(TenantId);

        Assert.Equal(1, v1Calls);
    }

    [Fact]
    public async Task TestConnectionAsync_AlwaysUsesV1_RegardlessOfUseV2ForSync()
    {
        var v1Calls = 0;
        var integration = ActiveManagerIntegration();

        var router = Create(
            integration,
            v1Handler: _ => { v1Calls++; return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("""{"results":[]}""") }; },
            partnerClientSetup: null);

        await router.TestConnectionAsync(TenantId);

        Assert.Equal(1, v1Calls);
    }

    private static TenantGoDutchManagedIntegration ActiveManagerIntegration()
    {
        var integration = TenantGoDutchManagedIntegration.Create(TenantId, DateTime.UtcNow);
        integration.SetManager("enc(mk-plain)", null, null, DateTime.UtcNow);
        integration.SetUseV2ForSync(true, DateTime.UtcNow);
        return integration;
    }

    private static HttpResponseMessage OkJson(string body) =>
        new(HttpStatusCode.OK) { Content = new StringContent(body) };

    private static IBankAccountRepository EmptyBankAccountRepository()
    {
        var mock = new Mock<IBankAccountRepository>();
        mock.Setup(x => x.GetByTenantIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Array.Empty<BankAccount>());
        mock.Setup(x => x.GetByIbanAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Array.Empty<BankAccount>());
        return mock.Object;
    }

    private static GoDutchAccountLookupRouter Create(
        TenantGoDutchManagedIntegration? integration,
        Func<HttpRequestMessage, HttpResponseMessage> v1Handler,
        Action<Mock<IGoDutchPartnerClient>>? partnerClientSetup)
    {
        var encryption = new Mock<ISecretEncryptionService>();
        encryption.Setup(x => x.Decrypt(It.Is<string?>(s => s == "enc(mk-plain)"))).Returns("mk-plain");

        var connectionEncryption = new Mock<ISecretEncryptionService>();
        connectionEncryption.Setup(x => x.Decrypt("enc")).Returns("secret");

        var v1 = new GoDutchAccountLookupService(
            new HttpClient(new StubHandler(v1Handler)),
            Mock.Of<ITenantGoDutchConnectionRepository>(x =>
                x.GetByTenantIdAsync(TenantId, It.IsAny<CancellationToken>()) ==
                Task.FromResult<TenantGoDutchConnection?>(new TenantGoDutchConnection
                {
                    TenantId = TenantId,
                    ApiBaseUrl = "https://backend.godutch.com",
                    Username = "user",
                    PasswordEncrypted = "enc",
                    IsActive = true
                })),
            EmptyBankAccountRepository(),
            Mock.Of<ITenantRepository>(),
            connectionEncryption.Object,
            NullLogger<GoDutchAccountLookupService>.Instance,
            Options.Create(new GoDutchApiRetryOptions()));

        var partnerClient = new Mock<IGoDutchPartnerClient>();
        partnerClientSetup?.Invoke(partnerClient);

        var v2 = new GoDutchAccountLookupServiceV2(
            partnerClient.Object,
            EmptyBankAccountRepository(),
            Mock.Of<ITenantRepository>(),
            NullLogger<GoDutchAccountLookupServiceV2>.Instance);

        var managedIntegrationRepository = new Mock<ITenantGoDutchManagedIntegrationRepository>();
        managedIntegrationRepository
            .Setup(x => x.GetByTenantIdAsync(TenantId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(integration);

        return new GoDutchAccountLookupRouter(
            v1,
            v2,
            managedIntegrationRepository.Object,
            encryption.Object,
            NullLogger<GoDutchAccountLookupRouter>.Instance);
    }

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(respond(request));
    }
}
