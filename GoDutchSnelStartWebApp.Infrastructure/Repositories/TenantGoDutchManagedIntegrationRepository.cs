using System.Data;
using GoDutchSnelStartWebApp.Application.Abstractions.Repositories;
using GoDutchSnelStartWebApp.Domain.Entities;
using GoDutchSnelStartWebApp.Domain.Enums;
using GoDutchSnelStartWebApp.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;

namespace GoDutchSnelStartWebApp.Infrastructure.Repositories;

public sealed class TenantGoDutchManagedIntegrationRepository : ITenantGoDutchManagedIntegrationRepository
{
    private readonly ISqlConnectionFactory _sqlConnectionFactory;
    private readonly ILogger<TenantGoDutchManagedIntegrationRepository> _logger;

    public TenantGoDutchManagedIntegrationRepository(
        ISqlConnectionFactory sqlConnectionFactory,
        ILogger<TenantGoDutchManagedIntegrationRepository> logger)
    {
        _sqlConnectionFactory = sqlConnectionFactory;
        _logger = logger;
    }

    public async Task<TenantGoDutchManagedIntegration?> GetByTenantIdAsync(
        Guid tenantId,
        CancellationToken cancellationToken = default)
    {
        await using var connection = _sqlConnectionFactory.CreateConnection();
        await connection.OpenAsync(cancellationToken);

        await using var command = new SqlCommand("dbo.TenantGoDutchManagedIntegrations_GetByTenantId", connection)
        {
            CommandType = CommandType.StoredProcedure
        };
        command.Parameters.Add(new SqlParameter("@TenantId", SqlDbType.UniqueIdentifier) { Value = tenantId });

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken) ? Map(reader) : null;
    }

    public async Task<IReadOnlyList<TenantGoDutchManagedIntegration>> GetWithActiveManagerKeyAsync(
        CancellationToken cancellationToken = default)
    {
        await using var connection = _sqlConnectionFactory.CreateConnection();
        await connection.OpenAsync(cancellationToken);

        await using var command = new SqlCommand("dbo.TenantGoDutchManagedIntegrations_GetWithActiveManagerKey", connection)
        {
            CommandType = CommandType.StoredProcedure
        };

        var result = new List<TenantGoDutchManagedIntegration>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            result.Add(Map(reader));
        }

        return result;
    }

    public async Task UpsertAsync(
        TenantGoDutchManagedIntegration integration,
        CancellationToken cancellationToken = default)
    {
        await using var connection = _sqlConnectionFactory.CreateConnection();
        await connection.OpenAsync(cancellationToken);

        await using var command = new SqlCommand("dbo.TenantGoDutchManagedIntegrations_Upsert", connection)
        {
            CommandType = CommandType.StoredProcedure
        };

        var p = command.Parameters;
        p.Add(new SqlParameter("@Id", SqlDbType.UniqueIdentifier) { Value = integration.Id });
        p.Add(new SqlParameter("@TenantId", SqlDbType.UniqueIdentifier) { Value = integration.TenantId });
        p.Add(new SqlParameter("@ManagerKeyEncrypted", SqlDbType.NVarChar, -1) { Value = Db(integration.ManagerKeyEncrypted) });
        p.Add(new SqlParameter("@ManagerKeyStatus", SqlDbType.NVarChar, 20) { Value = Db(integration.ManagerKeyStatus?.ToString()) });
        p.Add(new SqlParameter("@ManagerExternalId", SqlDbType.NVarChar, 255) { Value = Db(integration.ManagerExternalId) });
        p.Add(new SqlParameter("@ManagerCreatedUtc", SqlDbType.DateTime2) { Value = Db(integration.ManagerCreatedUtc) });
        p.Add(new SqlParameter("@ManagerKeyRefreshedUtc", SqlDbType.DateTime2) { Value = Db(integration.ManagerKeyRefreshedUtc) });
        p.Add(new SqlParameter("@ManagerSignupUrl", SqlDbType.NVarChar, 2000) { Value = Db(integration.ManagerSignupUrl) });
        p.Add(new SqlParameter("@OnboardingId", SqlDbType.NVarChar, 100) { Value = Db(integration.OnboardingId) });
        p.Add(new SqlParameter("@OnboardingStatus", SqlDbType.NVarChar, 100) { Value = Db(integration.OnboardingStatus) });
        p.Add(new SqlParameter("@OnboardingUrl", SqlDbType.NVarChar, 2000) { Value = Db(integration.OnboardingUrl) });
        p.Add(new SqlParameter("@OnboardingEmail", SqlDbType.NVarChar, 255) { Value = Db(integration.OnboardingEmail) });
        p.Add(new SqlParameter("@OnboardingStartedUtc", SqlDbType.DateTime2) { Value = Db(integration.OnboardingStartedUtc) });
        p.Add(new SqlParameter("@OnboardingStatusCheckedUtc", SqlDbType.DateTime2) { Value = Db(integration.OnboardingStatusCheckedUtc) });
        p.Add(new SqlParameter("@UseV2ForSync", SqlDbType.Bit) { Value = integration.UseV2ForSync });
        p.Add(new SqlParameter("@CreatedUtc", SqlDbType.DateTime2) { Value = integration.CreatedUtc });
        p.Add(new SqlParameter("@ModifiedUtc", SqlDbType.DateTime2) { Value = Db(integration.ModifiedUtc) });

        await command.ExecuteNonQueryAsync(cancellationToken);

        _logger.LogDebug(
            "GoDutch managed integration opgeslagen voor tenant {TenantId}.",
            integration.TenantId);
    }

    private static object Db(object? value) => value ?? DBNull.Value;

    private static TenantGoDutchManagedIntegration Map(SqlDataReader r)
    {
        string? S(string name) => r.IsDBNull(r.GetOrdinal(name)) ? null : r.GetString(r.GetOrdinal(name));
        DateTime? D(string name) => r.IsDBNull(r.GetOrdinal(name)) ? null : r.GetDateTime(r.GetOrdinal(name));

        var statusText = S("ManagerKeyStatus");
        GoDutchManagerKeyStatus? status = string.IsNullOrWhiteSpace(statusText)
            ? null
            : Enum.Parse<GoDutchManagerKeyStatus>(statusText, ignoreCase: true);

        return TenantGoDutchManagedIntegration.Reconstitute(
            id: r.GetGuid(r.GetOrdinal("Id")),
            tenantId: r.GetGuid(r.GetOrdinal("TenantId")),
            managerKeyEncrypted: S("ManagerKeyEncrypted"),
            managerKeyStatus: status,
            managerExternalId: S("ManagerExternalId"),
            managerCreatedUtc: D("ManagerCreatedUtc"),
            managerKeyRefreshedUtc: D("ManagerKeyRefreshedUtc"),
            managerSignupUrl: S("ManagerSignupUrl"),
            onboardingId: S("OnboardingId"),
            onboardingStatus: S("OnboardingStatus"),
            onboardingUrl: S("OnboardingUrl"),
            onboardingEmail: S("OnboardingEmail"),
            onboardingStartedUtc: D("OnboardingStartedUtc"),
            onboardingStatusCheckedUtc: D("OnboardingStatusCheckedUtc"),
            useV2ForSync: r.GetBoolean(r.GetOrdinal("UseV2ForSync")),
            createdUtc: r.GetDateTime(r.GetOrdinal("CreatedUtc")),
            modifiedUtc: D("ModifiedUtc"));
    }
}
