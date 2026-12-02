using System.Data;
using GoDutchSnelStartWebApp.Application.Abstractions.Repositories.Billing;
using GoDutchSnelStartWebApp.Domain.Entities.Billing;
using GoDutchSnelStartWebApp.Domain.Enums;
using GoDutchSnelStartWebApp.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;

namespace GoDutchSnelStartWebApp.Infrastructure.Repositories.Billing;

public sealed class SubscriptionInvoiceRunRepository : ISubscriptionInvoiceRunRepository
{
    private readonly ISqlConnectionFactory _sqlConnectionFactory;
    private readonly ILogger<SubscriptionInvoiceRunRepository> _logger;

    public SubscriptionInvoiceRunRepository(
        ISqlConnectionFactory sqlConnectionFactory,
        ILogger<SubscriptionInvoiceRunRepository> logger)
    {
        _sqlConnectionFactory = sqlConnectionFactory;
        _logger = logger;
    }

    public async Task<IReadOnlyList<SubscriptionInvoiceRun>> GetByTenantIdAsync(Guid tenantId, CancellationToken cancellationToken = default)
    {
        _logger.LogDebug("Executing dbo.SubscriptionInvoiceRuns_GetByTenantId for tenant {TenantId}", tenantId);

        var result = new List<SubscriptionInvoiceRun>();

        await using var connection = _sqlConnectionFactory.CreateConnection();
        await connection.OpenAsync(cancellationToken);

        await using var command = new SqlCommand("dbo.SubscriptionInvoiceRuns_GetByTenantId", connection)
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

    public async Task CreateAsync(SubscriptionInvoiceRun run, CancellationToken cancellationToken = default)
    {
        _logger.LogDebug("Executing dbo.SubscriptionInvoiceRuns_Insert for run {RunId}", run.Id);

        await using var connection = _sqlConnectionFactory.CreateConnection();
        await connection.OpenAsync(cancellationToken);

        await using var command = new SqlCommand("dbo.SubscriptionInvoiceRuns_Insert", connection)
        {
            CommandType = CommandType.StoredProcedure
        };

        command.Parameters.Add(new SqlParameter("@Id", SqlDbType.UniqueIdentifier) { Value = run.Id });
        command.Parameters.Add(new SqlParameter("@TenantId", SqlDbType.UniqueIdentifier) { Value = run.TenantId });
        command.Parameters.Add(new SqlParameter("@SubscriptionPlanId", SqlDbType.UniqueIdentifier) { Value = run.SubscriptionPlanId });
        command.Parameters.Add(new SqlParameter("@Description", SqlDbType.NVarChar, 500) { Value = run.Description });
        command.Parameters.Add(new SqlParameter("@Amount", SqlDbType.Decimal) { Value = run.Amount, Precision = 18, Scale = 2 });
        command.Parameters.Add(new SqlParameter("@SnelStartVerkoopOrderId", SqlDbType.UniqueIdentifier) { Value = (object?)run.SnelStartVerkoopOrderId ?? DBNull.Value });
        command.Parameters.Add(new SqlParameter("@SnelStartVerkoopFactuurId", SqlDbType.UniqueIdentifier) { Value = (object?)run.SnelStartVerkoopFactuurId ?? DBNull.Value });
        command.Parameters.Add(new SqlParameter("@SnelStartVerkoopOrderSjabloonId", SqlDbType.UniqueIdentifier) { Value = (object?)run.SnelStartVerkoopOrderSjabloonId ?? DBNull.Value });
        command.Parameters.Add(new SqlParameter("@Status", SqlDbType.NVarChar, 20) { Value = run.Status.ToString() });
        command.Parameters.Add(new SqlParameter("@ErrorMessage", SqlDbType.NVarChar) { Value = (object?)run.ErrorMessage ?? DBNull.Value });
        command.Parameters.Add(new SqlParameter("@StartedUtc", SqlDbType.DateTime2) { Value = run.StartedUtc });
        command.Parameters.Add(new SqlParameter("@CompletedUtc", SqlDbType.DateTime2) { Value = (object?)run.CompletedUtc ?? DBNull.Value });

        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static SubscriptionInvoiceRun Map(SqlDataReader reader)
    {
        return SubscriptionInvoiceRun.Reconstitute(
            id: reader.GetGuid(reader.GetOrdinal("Id")),
            tenantId: reader.GetGuid(reader.GetOrdinal("TenantId")),
            subscriptionPlanId: reader.GetGuid(reader.GetOrdinal("SubscriptionPlanId")),
            description: reader.GetString(reader.GetOrdinal("Description")),
            amount: reader.GetDecimal(reader.GetOrdinal("Amount")),
            verkoopOrderId: reader.IsDBNull(reader.GetOrdinal("SnelStartVerkoopOrderId"))
                ? null
                : reader.GetGuid(reader.GetOrdinal("SnelStartVerkoopOrderId")),
            verkoopFactuurId: reader.IsDBNull(reader.GetOrdinal("SnelStartVerkoopFactuurId"))
                ? null
                : reader.GetGuid(reader.GetOrdinal("SnelStartVerkoopFactuurId")),
            verkoopOrderSjabloonId: reader.IsDBNull(reader.GetOrdinal("SnelStartVerkoopOrderSjabloonId"))
                ? null
                : reader.GetGuid(reader.GetOrdinal("SnelStartVerkoopOrderSjabloonId")),
            status: Enum.Parse<SubscriptionInvoiceRunStatus>(
                reader.GetString(reader.GetOrdinal("Status")), ignoreCase: true),
            errorMessage: reader.IsDBNull(reader.GetOrdinal("ErrorMessage"))
                ? null
                : reader.GetString(reader.GetOrdinal("ErrorMessage")),
            startedUtc: reader.GetDateTime(reader.GetOrdinal("StartedUtc")),
            completedUtc: reader.IsDBNull(reader.GetOrdinal("CompletedUtc"))
                ? null
                : reader.GetDateTime(reader.GetOrdinal("CompletedUtc")));
    }
}
