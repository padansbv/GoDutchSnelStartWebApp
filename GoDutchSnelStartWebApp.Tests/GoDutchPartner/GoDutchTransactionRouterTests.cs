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

public class GoDutchTransactionRouterTests
{
    private static readonly Guid TenantId = Guid.NewGuid();
    private static readonly Guid BankAccountId = Guid.NewGuid();
    private const string Iban = "NL91SNSB0417164300";

    [Fact]
    public async Task GetTransactionsAsync_NoManagedIntegration_UsesV1()
    {
        var v1Calls = 0;
        var router = Create(
            integration: null,
            v1Handler: _ => { v1Calls++; return OkJson("""{"results":[]}"""); },
            partnerClientSetup: null);

        await router.GetTransactionsAsync(TenantId, BankAccountId, Iban, DateTime.UtcNow.AddDays(-1), DateTime.UtcNow);

        Assert.True(v1Calls > 0);
    }

    [Fact]
    public async Task GetTransactionsAsync_UseV2ForSyncWithActiveManager_UsesV2_AndDoesNotCallV1()
    {
        var v1Calls = 0;
        var integration = ActiveManagerIntegration();

        var router = Create(
            integration,
            v1Handler: _ => { v1Calls++; return OkJson("""{"results":[]}"""); },
            partnerClientSetup: client =>
            {
                client.Setup(x => x.GetAccountsAsync("mk-plain", It.IsAny<CancellationToken>()))
                    .ReturnsAsync(new List<GoDutchPartnerAccountDto> { new() { Id = "ACC-1", Iban = Iban } });
                client.Setup(x => x.GetAccountTransactionsAsync("ACC-1", "mk-plain", It.IsAny<CancellationToken>()))
                    .ReturnsAsync(new List<GoDutchPartnerTransactionDto>
                    {
                        new()
                        {
                            Id = "tx-1",
                            Amount = new GoDutchPartnerAmountDto { Currency = "EUR", Value = "10.00" },
                            Side = "Credit",
                            Status = "Booked",
                            BookingDate = DateTime.Today.ToString("yyyy-MM-dd")
                        }
                    });
            });

        var result = await router.GetTransactionsAsync(TenantId, BankAccountId, Iban, DateTime.Today.AddDays(-1), DateTime.Today);

        Assert.Equal(0, v1Calls);
        Assert.Contains(result, x => x.Id == "tx-1");
    }

    [Fact]
    public async Task GetTransactionsAsync_ManagerKeyCannotBeDecrypted_FallsBackToV1()
    {
        var v1Calls = 0;
        var integration = ActiveManagerIntegration();

        var encryption = new Mock<ISecretEncryptionService>();
        encryption.Setup(x => x.Decrypt(It.IsAny<string?>())).Returns((string?)null);

        var router = Create(
            integration,
            v1Handler: _ => { v1Calls++; return OkJson("""{"results":[]}"""); },
            partnerClientSetup: null,
            encryptionOverride: encryption);

        await router.GetTransactionsAsync(TenantId, BankAccountId, Iban, DateTime.UtcNow.AddDays(-1), DateTime.UtcNow);

        Assert.True(v1Calls > 0);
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

    private static GoDutchTransactionRouter Create(
        TenantGoDutchManagedIntegration? integration,
        Func<HttpRequestMessage, HttpResponseMessage> v1Handler,
        Action<Mock<IGoDutchPartnerClient>>? partnerClientSetup,
        Mock<ISecretEncryptionService>? encryptionOverride = null)
    {
        var connectionEncryption = new Mock<ISecretEncryptionService>();
        connectionEncryption.Setup(x => x.Decrypt("enc")).Returns("secret");

        var v1 = new GoDutchTransactionService(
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
            connectionEncryption.Object,
            NullLogger<GoDutchTransactionService>.Instance,
            Options.Create(new GoDutchApiRetryOptions()));

        var partnerClient = new Mock<IGoDutchPartnerClient>();
        partnerClientSetup?.Invoke(partnerClient);

        var v2 = new GoDutchTransactionServiceV2(
            partnerClient.Object,
            NullLogger<GoDutchTransactionServiceV2>.Instance);

        var managedIntegrationRepository = new Mock<ITenantGoDutchManagedIntegrationRepository>();
        managedIntegrationRepository
            .Setup(x => x.GetByTenantIdAsync(TenantId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(integration);

        var managerKeyEncryption = encryptionOverride ?? Default();

        return new GoDutchTransactionRouter(
            v1,
            v2,
            managedIntegrationRepository.Object,
            managerKeyEncryption.Object,
            NullLogger<GoDutchTransactionRouter>.Instance);

        Mock<ISecretEncryptionService> Default()
        {
            var mock = new Mock<ISecretEncryptionService>();
            mock.Setup(x => x.Decrypt(It.Is<string?>(s => s == "enc(mk-plain)"))).Returns("mk-plain");
            return mock;
        }
    }

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(respond(request));
    }
}
