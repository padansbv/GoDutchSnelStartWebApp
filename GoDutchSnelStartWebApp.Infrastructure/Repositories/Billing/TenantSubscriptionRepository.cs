using System.Data;
using GoDutchSnelStartWebApp.Application.Abstractions.Repositories.Billing;
using GoDutchSnelStartWebApp.Domain.Entities.Billing;
using GoDutchSnelStartWebApp.Domain.Enums;
using GoDutchSnelStartWebApp.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;

namespace GoDutchSnelStartWebApp.Infrastructure.Repositories.Billing;

public sealed class TenantSubscriptionRepository : ITenantSubscriptionRepository
{
    private readonly ISqlConnectionFactory _sqlConnectionFactory;
    private readonly ILogger<TenantSubscriptionRepository> _logger;

    public TenantSubscriptionRepository(
        ISqlConnectionFactory sqlConnectionFactory,
        ILogger<TenantSubscriptionRepository> logger)
    {
        _sqlConnectionFactory = sqlConnectionFactory;
        _logger = logger;
    }

    public async Task<IReadOnlyList<TenantSubscription>> GetByTenantIdAsync(Guid tenantId, CancellationToken cancellationToken = default)
    {
        _logger.LogDebug("Executing dbo.TenantSubscriptions_GetByTenantId for tenant {TenantId}", tenantId);

        var result = new List<TenantSubscription>();

        await using var connection = _sqlConnectionFactory.CreateConnection();
        await connection.OpenAsync(cancellationToken);

        await using var command = new SqlCommand("dbo.TenantSubscriptions_GetByTenantId", connection)
        {
            CommandType = CommandType.StoredProcedure
        };

        command.Parameters.Add(new SqlParameter("@TenantId", SqlDbType.UniqueIdentifier) { Value = tenantId });

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);

        while (await reader.ReadAsync(cancellationToken))
        {
            result.Add(Map(reader));
        }

        return result;
    }

    public async Task<TenantSubscription?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        _logger.LogDebug("Executing dbo.TenantSubscriptions_GetById for subscription {SubscriptionId}", id);

        await using var connection = _sqlConnectionFactory.CreateConnection();
        await connection.OpenAsync(cancellationToken);

        await using var command = new SqlCommand("dbo.TenantSubscriptions_GetById", connection)
        {
            CommandType = CommandType.StoredProcedure
        };

        command.Parameters.Add(new SqlParameter("@Id", SqlDbType.UniqueIdentifier) { Value = id });

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);

        return await reader.ReadAsync(cancellationToken) ? Map(reader) : null;
    }

    public async Task CreateAsync(TenantSubscription subscription, CancellationToken cancellationToken = default)
    {
        _logger.LogDebug("Executing dbo.TenantSubscriptions_Insert for subscription {SubscriptionId}", subscription.Id);

        await using var connection = _sqlConnectionFactory.CreateConnection();
        await connection.OpenAsync(cancellationToken);

        await using var command = new SqlCommand("dbo.TenantSubscriptions_Insert", connection)
        {
            CommandType = CommandType.StoredProcedure
        };

        command.Parameters.Add(new SqlParameter("@Id", SqlDbType.UniqueIdentifier) { Value = subscription.Id });
        command.Parameters.Add(new SqlParameter("@TenantId", SqlDbType.UniqueIdentifier) { Value = subscription.TenantId });
        command.Parameters.Add(new SqlParameter("@SubscriptionPlanId", SqlDbType.UniqueIdentifier) { Value = subscription.SubscriptionPlanId });
        command.Parameters.Add(new SqlParameter("@Status", SqlDbType.NVarChar, 20) { Value = subscription.Status.ToString() });
        command.Parameters.Add(new SqlParameter("@StartDateUtc", SqlDbType.DateTime2) { Value = subscription.StartDateUtc });
        command.Parameters.Add(new SqlParameter("@NextInvoiceDateUtc", SqlDbType.DateTime2) { Value = (object?)subscription.NextInvoiceDateUtc ?? DBNull.Value });

        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task UpdateAsync(TenantSubscription subscription, CancellationToken cancellationToken = default)
    {
        _logger.LogDebug("Executing dbo.TenantSubscriptions_Update for subscription {SubscriptionId}", subscription.Id);

        await using var connection = _sqlConnectionFactory.CreateConnection();
        await connection.OpenAsync(cancellationToken);

        await using var command = new SqlCommand("dbo.TenantSubscriptions_Update", connection)
        {
            CommandType = CommandType.StoredProcedure
        };

        command.Parameters.Add(new SqlParameter("@Id", SqlDbType.UniqueIdentifier) { Value = subscription.Id });
        command.Parameters.Add(new SqlParameter("@SubscriptionPlanId", SqlDbType.UniqueIdentifier) { Value = subscription.SubscriptionPlanId });
        command.Parameters.Add(new SqlParameter("@Status", SqlDbType.NVarChar, 20) { Value = subscription.Status.ToString() });
        command.Parameters.Add(new SqlParameter("@NextInvoiceDateUtc", SqlDbType.DateTime2) { Value = (object?)subscription.NextInvoiceDateUtc ?? DBNull.Value });

        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static TenantSubscription Map(SqlDataReader reader)
    {
        return new TenantSubscription
        {
            Id = reader.GetGuid(reader.GetOrdinal("Id")),
            TenantId = reader.GetGuid(reader.GetOrdinal("TenantId")),
            SubscriptionPlanId = reader.GetGuid(reader.GetOrdinal("SubscriptionPlanId")),
            Status = Enum.Parse<TenantSubscriptionStatus>(
                reader.GetString(reader.GetOrdinal("Status")), ignoreCase: true),
            StartDateUtc = reader.GetDateTime(reader.GetOrdinal("StartDateUtc")),
            NextInvoiceDateUtc = reader.IsDBNull(reader.GetOrdinal("NextInvoiceDateUtc"))
                ? null
                : reader.GetDateTime(reader.GetOrdinal("NextInvoiceDateUtc")),
            CreatedUtc = reader.GetDateTime(reader.GetOrdinal("CreatedUtc")),
            ModifiedUtc = reader.IsDBNull(reader.GetOrdinal("ModifiedUtc"))
                ? null
                : reader.GetDateTime(reader.GetOrdinal("ModifiedUtc"))
        };
    }
}
