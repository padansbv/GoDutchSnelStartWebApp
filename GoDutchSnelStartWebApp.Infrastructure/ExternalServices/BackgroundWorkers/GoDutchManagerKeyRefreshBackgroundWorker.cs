using GoDutchSnelStartWebApp.Application.Configuration;
using GoDutchSnelStartWebApp.Application.GoDutchPartner.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GoDutchSnelStartWebApp.Infrastructure.ExternalServices.BackgroundWorkers;

/// <summary>
/// Vernieuwt dagelijks de GoDutch manager-keys. GoDutch geeft alleen een nieuwe key uit als de huidige
/// binnen het refresh-venster valt (anders 400 = "nog niet aan de beurt"), dus we hoeven de
/// verloopdatum niet te kennen: gewoon elke dag proberen.
/// </summary>
public sealed class GoDutchManagerKeyRefreshBackgroundWorker : BackgroundService
{
    private static readonly TimeSpan InitialDelay = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan Interval = TimeSpan.FromHours(24);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IOptionsMonitor<GoDutchGlobalOptions> _options;
    private readonly ILogger<GoDutchManagerKeyRefreshBackgroundWorker> _logger;

    public GoDutchManagerKeyRefreshBackgroundWorker(
        IServiceScopeFactory scopeFactory,
        IOptionsMonitor<GoDutchGlobalOptions> options,
        ILogger<GoDutchManagerKeyRefreshBackgroundWorker> logger)
    {
        _scopeFactory = scopeFactory;
        _options = options;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(InitialDelay, stoppingToken);

            while (!stoppingToken.IsCancellationRequested)
            {
                await RunOnceAsync(stoppingToken);
                await Task.Delay(Interval, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Afsluiten.
        }
    }

    private async Task RunOnceAsync(CancellationToken cancellationToken)
    {
        if (!_options.CurrentValue.HasClientCredentials)
        {
            _logger.LogDebug("GoDutch manager-key refresh overgeslagen: v2-credentials niet geconfigureerd.");
            return;
        }

        try
        {
            using var scope = _scopeFactory.CreateScope();
            var service = scope.ServiceProvider.GetRequiredService<IGoDutchManagedIntegrationService>();

            var summary = await service.RefreshManagerKeysAsync(cancellationToken);

            if (summary.Checked > 0)
            {
                _logger.LogInformation(
                    "GoDutch manager-key refresh: {Checked} gecontroleerd, {Refreshed} vernieuwd, {NotYetDue} nog niet aan de beurt, {Expired} verlopen, {Failed} mislukt.",
                    summary.Checked,
                    summary.Refreshed,
                    summary.NotYetDue,
                    summary.Expired,
                    summary.Failed);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "GoDutch manager-key refresh mislukt.");
        }
    }
}
