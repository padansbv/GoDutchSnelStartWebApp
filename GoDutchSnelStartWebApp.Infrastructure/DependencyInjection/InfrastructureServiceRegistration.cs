using Microsoft.Extensions.DependencyInjection.Extensions;
using GoDutchSnelStartWebApp.Application.Abstractions.Repositories;
using GoDutchSnelStartWebApp.Application.Abstractions.Repositories.Billing;
using GoDutchSnelStartWebApp.Application.Abstractions.Repositories.MyPos;
using GoDutchSnelStartWebApp.Application.Abstractions.Repositories.SnelStart;
using GoDutchSnelStartWebApp.Application.Abstractions.Security;
using GoDutchSnelStartWebApp.Application.Billing.Interfaces;
using GoDutchSnelStartWebApp.Infrastructure.Repositories;
using GoDutchSnelStartWebApp.Application.Configuration;
using GoDutchSnelStartWebApp.Application.ConnectivityTests.Interfaces;
using GoDutchSnelStartWebApp.Application.GoDutchAccounts.Interfaces;
using GoDutchSnelStartWebApp.Application.GoDutchPartner.Interfaces;
using GoDutchSnelStartWebApp.Application.GoDutchTransactions.Interfaces;
using GoDutchSnelStartWebApp.Application.MyPos.Interfaces;
using GoDutchSnelStartWebApp.Application.Notifications.Interfaces;
using GoDutchSnelStartWebApp.Infrastructure.ExternalServices.Email;
using GoDutchSnelStartWebApp.Application.SnelStartLookups.Interfaces;
using GoDutchSnelStartWebApp.Infrastructure.ExternalServices;
using GoDutchSnelStartWebApp.Infrastructure.ExternalServices.BackgroundWorkers;
using GoDutchSnelStartWebApp.Infrastructure.ExternalServices.Generators;
using GoDutchSnelStartWebApp.Infrastructure.ExternalServices.GoDutch;
using GoDutchSnelStartWebApp.Infrastructure.ExternalServices.MyPos;
using GoDutchSnelStartWebApp.Infrastructure.ExternalServices.SnelStart;
using GoDutchSnelStartWebApp.Infrastructure.Persistence;
using GoDutchSnelStartWebApp.Infrastructure.Repositories.Billing;
using GoDutchSnelStartWebApp.Infrastructure.Repositories.MyPos;
using GoDutchSnelStartWebApp.Infrastructure.Repositories.SnelStart;
using GoDutchSnelStartWebApp.Infrastructure.Security;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using System.Net;
using System.Runtime.Versioning;

namespace GoDutchSnelStartWebApp.Infrastructure.DependencyInjection;

public static class InfrastructureServiceRegistration
{
    [SupportedOSPlatform("windows")]
    public static IServiceCollection AddInfrastructureServices(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddSingleton<ISqlConnectionFactory, SqlConnectionFactory>();
        services.AddSingleton<ISecretEncryptionService, DpapiSecretEncryptionService>();

        services.Configure<GoDutchAutoSyncOptions>(
            configuration.GetSection(GoDutchAutoSyncOptions.SectionName));
        services.Configure<MyPosAutoSyncOptions>(
            configuration.GetSection(MyPosAutoSyncOptions.SectionName));
        services.Configure<SnelStartImportRetryOptions>(
            configuration.GetSection(SnelStartImportRetryOptions.SectionName));
        services.Configure<GoDutchApiRetryOptions>(
            configuration.GetSection(GoDutchApiRetryOptions.SectionName));
        services.Configure<EmailOptions>(
            configuration.GetSection(EmailOptions.SectionName));
        services.Configure<SnelStartGlobalOptions>(
            configuration.GetSection(SnelStartGlobalOptions.SectionName));
        services.Configure<GoDutchGlobalOptions>(
            configuration.GetSection(GoDutchGlobalOptions.SectionName));

        // Repositories
        services.AddScoped<ITenantRepository, TenantRepository>();
        services.AddScoped<IBankAccountRepository, BankAccountRepository>();
        services.AddScoped<IBankAccountSettingsRepository, BankAccountSettingsRepository>();
        services.AddScoped<ITenantGoDutchConnectionRepository, TenantGoDutchConnectionRepository>();
        services.AddScoped<ITenantGoDutchManagedIntegrationRepository, TenantGoDutchManagedIntegrationRepository>();
        services.AddScoped<ISnelStartAdministrationRepository, SnelStartAdministrationRepository>();
        services.AddScoped<ITenantSnelStartConnectionRepository, TenantSnelStartConnectionRepository>();
        services.AddScoped<ITenantMyPosConnectionRepository, TenantMyPosConnectionRepository>();
        services.AddScoped<IMyPosTransactionTypeMappingRepository, MyPosTransactionTypeMappingRepository>();
        services.AddScoped<IBankAccountSnelStartLinkRepository, BankAccountSnelStartLinkRepository>();
        services.AddScoped<IGoDutchImportRunRepository, GoDutchImportRunRepository>();
        services.AddScoped<IMyPosExportBatchRepository, MyPosExportBatchRepository>();
        services.AddScoped<IMyPosRawTransactionRepository, MyPosRawTransactionRepository>();
        services.AddScoped<IPasswordResetTokenRepository, PasswordResetTokenRepository>();
        services.AddScoped<ISnelStartBillingConnectionRepository, SnelStartBillingConnectionRepository>();
        services.AddScoped<ISubscriptionPlanRepository, SubscriptionPlanRepository>();
        services.AddScoped<ITenantSubscriptionRepository, TenantSubscriptionRepository>();
        services.AddScoped<ISubscriptionInvoiceRunRepository, SubscriptionInvoiceRunRepository>();

        // HTTP clients (external services). De v1-implementaties blijven zelf resolvebaar (concreet
        // type, met eigen HttpClient); de v1/v2-router wordt als interface geregistreerd en kiest per
        // tenant op basis van TenantGoDutchManagedIntegration.UseV2ForSync.
        services.AddHttpClient<GoDutchTransactionService>();
        services.AddHttpClient<GoDutchAccountLookupService>();
        services.AddScoped<GoDutchTransactionServiceV2>();
        services.AddScoped<GoDutchAccountLookupServiceV2>();
        services.AddScoped<IGoDutchTransactionService, GoDutchTransactionRouter>();
        services.AddScoped<IGoDutchAccountLookupService, GoDutchAccountLookupRouter>();

        // GoDutch Partner-API v2 (OAuth2). Token-provider is singleton zodat de token-cache
        // over requests heen leeft.
        services.AddHttpClient(GoDutchAccessTokenProvider.HttpClientName, client =>
        {
            client.Timeout = TimeSpan.FromSeconds(30);
        });
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<IGoDutchAccessTokenProvider, GoDutchAccessTokenProvider>();
        services.AddScoped<IGoDutchPartnerClient, GoDutchPartnerClient>();
        services.AddHttpClient<ISnelStartConnectionTestClient, SnelStartConnectionTestClient>(client =>
        {
            client.Timeout = TimeSpan.FromSeconds(45);
        });
        services.AddHttpClient<ISnelStartLookupService, SnelStartLookupService>(client =>
        {
            client.Timeout = TimeSpan.FromSeconds(30);
        });
        services.AddHttpClient<ISnelStartBillingClient, SnelStartBillingClient>(client =>
        {
            client.Timeout = TimeSpan.FromSeconds(30);
        });
        services.AddHttpClient<ISnelStartBankStatementImporter, SnelStartBankStatementImporter>();
        services.AddHttpClient<IMyPosTransactionImportService, MyPosTransactionImportService>(client =>
        {
            // Per individuele myPOS-aanroep (niet cumulatief over alle paginas van een
            // saldo-overzicht, dat kan meerdere minuten duren en heeft eigen retries).
            client.Timeout = TimeSpan.FromSeconds(90);

            // myPOS' API staat achter Cloudflare; .NET's HttpClient stuurt standaard geen
            // User-Agent mee, en Cloudflare's bot-detectie beantwoordt zo'n request met een
            // "Just a moment..."-JS-challenge (HTTP 403) i.p.v. de echte API-respons.
            client.DefaultRequestHeaders.UserAgent.ParseAdd(
                "Mozilla/5.0 (Windows NT 10.0; Win64; x64) GoDutchSnelStartWebApp/1.0");

            // curl op dezelfde server komt wel door Cloudflare heen met identieke headers en
            // credentials; HttpClient onderhandelt standaard HTTP/2, curl gebruikt HTTP/1.1.
            // Cloudflare's bot-detectie kan op dat verschil fingerprinten, dus dwingen we hier
            // ook HTTP/1.1 af.
            client.DefaultRequestVersion = HttpVersion.Version11;
            client.DefaultVersionPolicy = HttpVersionPolicy.RequestVersionExact;
        });
        services.AddHttpClient<IMyPosExportBatchExportService, MyPosExportBatchExportService>(client =>
        {
            client.Timeout = TimeSpan.FromMinutes(5);
        });

        // Infrastructure generators
        services.AddScoped<IMt940Generator, Mt940Generator>();
        services.AddScoped<ICamt053Generator, Camt053Generator>();

        services.AddScoped<IAppUserRepository, AppUserRepository>();
        services.AddSingleton<IPasswordHashingService, PasswordHashingService>();

        services.AddScoped<IGoDutchLeadRepository, GoDutchLeadRepository>();
        services.AddScoped<IMyPosAutoSyncSettingsRepository, MyPosAutoSyncSettingsRepository>();
        services.AddScoped<INotificationRepository, NotificationRepository>();
        services.AddScoped<IEmailNotificationService, SmtpEmailNotificationService>();

        // Background workers
        services.AddHostedService<GoDutchAutoSyncBackgroundWorker>();
        services.AddHostedService<GoDutchManagerKeyRefreshBackgroundWorker>();
        services.AddHostedService<MyPosAutoSyncBackgroundWorker>();
        services.AddHostedService<SnelStartKeyExpiryBackgroundWorker>();

        return services;
    }
}
