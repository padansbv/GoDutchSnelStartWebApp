using GoDutchSnelStartWebApp.Application.Abstractions.Repositories;
using GoDutchSnelStartWebApp.Application.Abstractions.Security;
using GoDutchSnelStartWebApp.Application.Configuration;
using GoDutchSnelStartWebApp.Application.GoDutchPartner.Dtos;
using GoDutchSnelStartWebApp.Application.GoDutchPartner.Interfaces;
using GoDutchSnelStartWebApp.Application.GoDutchPartner.Services;
using GoDutchSnelStartWebApp.Domain.Entities;
using GoDutchSnelStartWebApp.Domain.Enums;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using Xunit;

namespace GoDutchSnelStartWebApp.Tests.GoDutchPartner;

public class GoDutchManagedIntegrationServiceTests
{
    private static readonly Guid TenantId = Guid.Parse("11111111-2222-3333-4444-555555555555");

    private readonly Mock<ITenantGoDutchManagedIntegrationRepository> _repository = new();
    private readonly Mock<ITenantRepository> _tenants = new();
    private readonly Mock<IGoDutchPartnerClient> _client = new();
    private readonly List<string> _savedKeys = new();
    private TenantGoDutchManagedIntegration? _stored;

    public GoDutchManagedIntegrationServiceTests()
    {
        _tenants.Setup(x => x.GetByIdAsync(TenantId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Tenant { Id = TenantId, Name = "Klant BV", CompanyName = "Klant B.V.", Email = "info@klant.nl" });

        _repository.Setup(x => x.GetByTenantIdAsync(TenantId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => _stored);
        _repository.Setup(x => x.UpsertAsync(It.IsAny<TenantGoDutchManagedIntegration>(), It.IsAny<CancellationToken>()))
            .Callback((TenantGoDutchManagedIntegration i, CancellationToken _) =>
            {
                _stored = i;
                _savedKeys.Add(i.ManagerKeyEncrypted ?? "");
            })
            .Returns(Task.CompletedTask);

        _client.Setup(x => x.CreateManagerAsync(It.IsAny<CreateGoDutchManagerRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new GoDutchManagerDto
            {
                ManagerKey = "mk-1",
                ExternalId = TenantId.ToString(),
                IsActive = true,
                SignupUrl = "https://godutch.com/signup/mk-1"
            });
        _client.Setup(x => x.CreateOnboardingAsync(It.IsAny<CreateGoDutchOnboardingRequest>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new GoDutchOnboardingDto { Id = "ob-1", Status = "pending", OnboardingUrl = "https://onboard/x" });
    }

    [Fact]
    public async Task StartOnboarding_CreatesManager_StoresEncryptedKey_ThenOnboardsWithManagerKey()
    {
        var service = CreateService();

        var status = await service.StartOnboardingAsync(TenantId, new StartGoDutchOnboardingRequest { SendInvitation = true });

        _client.Verify(x => x.CreateManagerAsync(
            It.Is<CreateGoDutchManagerRequest>(r =>
                r.Name == "Klant B.V." && r.Email == "info@klant.nl" && r.ExternalId == TenantId.ToString()),
            It.IsAny<CancellationToken>()), Times.Once);

        _client.Verify(x => x.CreateOnboardingAsync(
            It.Is<CreateGoDutchOnboardingRequest>(r =>
                r.Type == "company" && r.Email == "info@klant.nl" && r.ExternalReference == TenantId.ToString() && r.SendInvitation),
            "mk-1",
            It.IsAny<CancellationToken>()), Times.Once);

        // Eerst opgeslagen na het aanmaken van de manager, daarna na de onboarding.
        Assert.Equal(2, _savedKeys.Count);
        Assert.All(_savedKeys, k => Assert.Equal("enc(mk-1)", k));

        Assert.True(status.HasManager);
        Assert.Equal("Active", status.ManagerKeyStatus);
        Assert.Equal("https://godutch.com/signup/mk-1", status.ManagerSignupUrl);
        Assert.Equal("ob-1", status.OnboardingId);
        Assert.Equal("pending", status.OnboardingStatus);
        Assert.Equal("https://onboard/x", status.OnboardingUrl);
        Assert.Equal("info@klant.nl", status.OnboardingEmail);
    }

    [Fact]
    public async Task CreateManagerOnly_NoExistingManager_CreatesManager_WithoutStartingOnboarding()
    {
        var service = CreateService();

        var status = await service.CreateManagerOnlyAsync(TenantId, new CreateGoDutchManagerOnlyRequest());

        _client.Verify(x => x.CreateManagerAsync(
            It.Is<CreateGoDutchManagerRequest>(r => r.Email == "info@klant.nl" && r.ExternalId == TenantId.ToString()),
            It.IsAny<CancellationToken>()), Times.Once);
        _client.Verify(x => x.CreateOnboardingAsync(It.IsAny<CreateGoDutchOnboardingRequest>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Never);

        Assert.True(status.HasManager);
        Assert.Equal("https://godutch.com/signup/mk-1", status.ManagerSignupUrl);
        Assert.False(status.OnboardingId is not null);
    }

    [Fact]
    public async Task CreateManagerOnly_AlreadyHasActiveManager_IsNoOp()
    {
        _stored = TenantGoDutchManagedIntegration.Create(TenantId, DateTime.UtcNow);
        _stored.SetManager("enc(mk-existing)", null, "https://godutch.com/signup/mk-existing", DateTime.UtcNow);
        var service = CreateService();

        var status = await service.CreateManagerOnlyAsync(TenantId, new CreateGoDutchManagerOnlyRequest());

        _client.Verify(x => x.CreateManagerAsync(It.IsAny<CreateGoDutchManagerRequest>(), It.IsAny<CancellationToken>()), Times.Never);
        Assert.Equal("https://godutch.com/signup/mk-existing", status.ManagerSignupUrl);
    }

    [Fact]
    public async Task CreateManagerOnly_WithoutAnyEmail_Throws()
    {
        _tenants.Setup(x => x.GetByIdAsync(TenantId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Tenant { Id = TenantId, Name = "Klant" });
        var service = CreateService();

        await Assert.ThrowsAsync<ArgumentException>(() =>
            service.CreateManagerOnlyAsync(TenantId, new CreateGoDutchManagerOnlyRequest()));
        _client.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task StartOnboarding_WhenOnboardingFails_ManagerIsStillSaved()
    {
        _client.Setup(x => x.CreateOnboardingAsync(It.IsAny<CreateGoDutchOnboardingRequest>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException("boom"));
        var service = CreateService();

        await Assert.ThrowsAsync<HttpRequestException>(() =>
            service.StartOnboardingAsync(TenantId, new StartGoDutchOnboardingRequest()));

        Assert.NotNull(_stored);
        Assert.True(_stored!.HasActiveManager);
        Assert.False(_stored.HasOnboarding);
    }

    [Fact]
    public async Task StartOnboarding_ReusesExistingActiveManager()
    {
        _stored = TenantGoDutchManagedIntegration.Create(TenantId, DateTime.UtcNow);
        _stored.SetManager("enc(mk-existing)", TenantId.ToString(), null, DateTime.UtcNow);
        var service = CreateService();

        await service.StartOnboardingAsync(TenantId, new StartGoDutchOnboardingRequest { Email = "ander@klant.nl" });

        _client.Verify(x => x.CreateManagerAsync(It.IsAny<CreateGoDutchManagerRequest>(), It.IsAny<CancellationToken>()), Times.Never);
        _client.Verify(x => x.CreateOnboardingAsync(
            It.Is<CreateGoDutchOnboardingRequest>(r => r.Email == "ander@klant.nl"),
            "mk-existing",
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task StartOnboarding_WhenOnboardingExists_RequiresRestart()
    {
        _stored = TenantGoDutchManagedIntegration.Create(TenantId, DateTime.UtcNow);
        _stored.SetManager("enc(mk-1)", null, null, DateTime.UtcNow);
        _stored.StartOnboarding("ob-old", "pending", null, "info@klant.nl", DateTime.UtcNow);
        var service = CreateService();

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.StartOnboardingAsync(TenantId, new StartGoDutchOnboardingRequest()));

        var status = await service.StartOnboardingAsync(TenantId, new StartGoDutchOnboardingRequest { Restart = true });
        Assert.Equal("ob-1", status.OnboardingId);
    }

    [Fact]
    public async Task StartOnboarding_WithoutAnyEmail_Throws()
    {
        _tenants.Setup(x => x.GetByIdAsync(TenantId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Tenant { Id = TenantId, Name = "Klant" });
        var service = CreateService();

        await Assert.ThrowsAsync<ArgumentException>(() =>
            service.StartOnboardingAsync(TenantId, new StartGoDutchOnboardingRequest()));
        _client.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task StartOnboarding_WhenV2NotConfigured_Throws_WithoutCallingGoDutch()
    {
        var service = CreateService(new GoDutchGlobalOptions());

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.StartOnboardingAsync(TenantId, new StartGoDutchOnboardingRequest()));
        _client.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task RefreshOnboardingStatus_UpdatesStatus_KeepsUrlWhenOmitted()
    {
        _stored = TenantGoDutchManagedIntegration.Create(TenantId, DateTime.UtcNow);
        _stored.SetManager("enc(mk-1)", null, null, DateTime.UtcNow);
        _stored.StartOnboarding("ob-1", "pending", "https://onboard/x", "info@klant.nl", DateTime.UtcNow);
        _client.Setup(x => x.GetOnboardingAsync("ob-1", "mk-1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new GoDutchOnboardingDto { Id = "ob-1", Status = "converted", OnboardingUrl = null });
        var service = CreateService();

        var status = await service.RefreshOnboardingStatusAsync(TenantId);

        Assert.Equal("converted", status.OnboardingStatus);
        Assert.Equal("https://onboard/x", status.OnboardingUrl);
    }

    [Fact]
    public async Task RefreshManagerKeys_HandlesEachOutcome_AndContinuesAfterFailure()
    {
        var refreshedOne = Integration("mk-a");
        var notDue = Integration("mk-b");
        var expired = Integration("mk-c");
        var failing = Integration("mk-d");

        _repository.Setup(x => x.GetWithActiveManagerKeyAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new[] { refreshedOne, notDue, expired, failing });

        _client.Setup(x => x.RefreshManagerKeyAsync("mk-a", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new GoDutchManagerKeyRefreshResult(GoDutchManagerKeyRefreshOutcome.Refreshed, new GoDutchManagerDto { ManagerKey = "mk-a2" }));
        _client.Setup(x => x.RefreshManagerKeyAsync("mk-b", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new GoDutchManagerKeyRefreshResult(GoDutchManagerKeyRefreshOutcome.NotYetDue, null));
        _client.Setup(x => x.RefreshManagerKeyAsync("mk-c", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new GoDutchManagerKeyRefreshResult(GoDutchManagerKeyRefreshOutcome.InvalidOrExpired, null));
        _client.Setup(x => x.RefreshManagerKeyAsync("mk-d", It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException("down"));

        var summary = await CreateService().RefreshManagerKeysAsync();

        Assert.Equal(new GoDutchManagerKeyRefreshSummary(4, 1, 1, 1, 1), summary);
        Assert.Equal("enc(mk-a2)", refreshedOne.ManagerKeyEncrypted);
        Assert.NotNull(refreshedOne.ManagerKeyRefreshedUtc);
        Assert.Equal(GoDutchManagerKeyStatus.Expired, expired.ManagerKeyStatus);
        Assert.Equal("enc(mk-b)", notDue.ManagerKeyEncrypted);
        _repository.Verify(x => x.UpsertAsync(It.IsAny<TenantGoDutchManagedIntegration>(), It.IsAny<CancellationToken>()), Times.Exactly(2));
    }

    [Fact]
    public async Task SetUseV2ForSync_WithActiveManager_Enables()
    {
        _stored = TenantGoDutchManagedIntegration.Create(TenantId, DateTime.UtcNow);
        _stored.SetManager("enc(mk-1)", null, null, DateTime.UtcNow);
        var service = CreateService();

        var status = await service.SetUseV2ForSyncAsync(TenantId, enabled: true);

        Assert.True(status.UseV2ForSync);
        Assert.True(_stored.UseV2ForSync);
    }

    [Fact]
    public async Task SetUseV2ForSync_WithoutActiveManager_Throws()
    {
        _stored = TenantGoDutchManagedIntegration.Create(TenantId, DateTime.UtcNow);
        var service = CreateService();

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.SetUseV2ForSyncAsync(TenantId, enabled: true));
    }

    [Fact]
    public async Task SetUseV2ForSync_NoIntegrationYet_Throws()
    {
        var service = CreateService();

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.SetUseV2ForSyncAsync(TenantId, enabled: true));
    }

    [Fact]
    public async Task SetUseV2ForSync_CanAlwaysDisable()
    {
        _stored = TenantGoDutchManagedIntegration.Create(TenantId, DateTime.UtcNow);
        var service = CreateService();

        var status = await service.SetUseV2ForSyncAsync(TenantId, enabled: false);

        Assert.False(status.UseV2ForSync);
    }

    private static TenantGoDutchManagedIntegration Integration(string managerKey)
    {
        var i = TenantGoDutchManagedIntegration.Create(Guid.NewGuid(), DateTime.UtcNow);
        i.SetManager($"enc({managerKey})", null, null, DateTime.UtcNow);
        return i;
    }

    private GoDutchManagedIntegrationService CreateService(GoDutchGlobalOptions? options = null)
    {
        options ??= new GoDutchGlobalOptions { ClientId = "cid", ClientSecret = "secret" };
        var monitor = new Mock<IOptionsMonitor<GoDutchGlobalOptions>>();
        monitor.Setup(x => x.CurrentValue).Returns(options);

        return new GoDutchManagedIntegrationService(
            _repository.Object,
            _tenants.Object,
            _client.Object,
            new FakeEncryption(),
            monitor.Object,
            TimeProvider.System,
            NullLogger<GoDutchManagedIntegrationService>.Instance);
    }

    private sealed class FakeEncryption : ISecretEncryptionService
    {
        public string? Encrypt(string? plainText) => plainText is null ? null : $"enc({plainText})";

        public string? Decrypt(string? encryptedText) =>
            encryptedText is { Length: > 5 } && encryptedText.StartsWith("enc(") ? encryptedText[4..^1] : null;
    }
}
