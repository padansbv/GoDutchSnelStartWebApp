using System.Data;
using GoDutchSnelStartWebApp.Application.Abstractions.Repositories.Billing;
using GoDutchSnelStartWebApp.Domain.Entities.Billing;
using GoDutchSnelStartWebApp.Domain.Enums;
using GoDutchSnelStartWebApp.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;

namespace GoDutchSnelStartWebApp.Infrastructure.Repositories.Billing;

public sealed class SubscriptionPlanRepository : ISubscriptionPlanRepository
{
    private readonly ISqlConnectionFactory _sqlConnectionFactory;
    private readonly ILogger<SubscriptionPlanRepository> _logger;

    public SubscriptionPlanRepository(
        ISqlConnectionFactory sqlConnectionFactory,
        ILogger<SubscriptionPlanRepository> logger)
    {
        _sqlConnectionFactory = sqlConnectionFactory;
        _logger = logger;
    }

    public async Task<IReadOnlyList<SubscriptionPlan>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        _logger.LogDebug("Executing dbo.SubscriptionPlans_GetAll");

        var result = new List<SubscriptionPlan>();

        await using var connection = _sqlConnectionFactory.CreateConnection();
        await connection.OpenAsync(cancellationToken);

        await using var command = new SqlCommand("dbo.SubscriptionPlans_GetAll", connection)
        {
            CommandType = CommandType.StoredProcedure
        };

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);

        while (await reader.ReadAsync(cancellationToken))
        {
            result.Add(Map(reader));
        }

        return result;
    }

    public async Task<SubscriptionPlan?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        _logger.LogDebug("Executing dbo.SubscriptionPlans_GetById for plan {PlanId}", id);

        await using var connection = _sqlConnectionFactory.CreateConnection();
        await connection.OpenAsync(cancellationToken);

        await using var command = new SqlCommand("dbo.SubscriptionPlans_GetById", connection)
        {
            CommandType = CommandType.StoredProcedure
        };

        command.Parameters.Add(new SqlParameter("@Id", SqlDbType.UniqueIdentifier) { Value = id });

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);

        return await reader.ReadAsync(cancellationToken) ? Map(reader) : null;
    }

    public async Task CreateAsync(SubscriptionPlan plan, CancellationToken cancellationToken = default)
    {
        _logger.LogDebug("Executing dbo.SubscriptionPlans_Insert for plan {PlanId}", plan.Id);

        await using var connection = _sqlConnectionFactory.CreateConnection();
        await connection.OpenAsync(cancellationToken);

        await using var command = new SqlCommand("dbo.SubscriptionPlans_Insert", connection)
        {
            CommandType = CommandType.StoredProcedure
        };

        command.Parameters.Add(new SqlParameter("@Id", SqlDbType.UniqueIdentifier) { Value = plan.Id });
        command.Parameters.Add(new SqlParameter("@Name", SqlDbType.NVarChar, 200) { Value = plan.Name });
        command.Parameters.Add(new SqlParameter("@Price", SqlDbType.Decimal) { Value = plan.Price, Precision = 18, Scale = 2 });
        command.Parameters.Add(new SqlParameter("@BillingInterval", SqlDbType.NVarChar, 20) { Value = plan.BillingInterval.ToString() });
        command.Parameters.Add(new SqlParameter("@SnelStartArtikelOmzetgroepId", SqlDbType.UniqueIdentifier) { Value = (object?)plan.SnelStartArtikelOmzetgroepId ?? DBNull.Value });
        command.Parameters.Add(new SqlParameter("@IsActive", SqlDbType.Bit) { Value = plan.IsActive });

        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task UpdateAsync(SubscriptionPlan plan, CancellationToken cancellationToken = default)
    {
        _logger.LogDebug("Executing dbo.SubscriptionPlans_Update for plan {PlanId}", plan.Id);

        await using var connection = _sqlConnectionFactory.CreateConnection();
        await connection.OpenAsync(cancellationToken);

        await using var command = new SqlCommand("dbo.SubscriptionPlans_Update", connection)
        {
            CommandType = CommandType.StoredProcedure
        };

        command.Parameters.Add(new SqlParameter("@Id", SqlDbType.UniqueIdentifier) { Value = plan.Id });
        command.Parameters.Add(new SqlParameter("@Name", SqlDbType.NVarChar, 200) { Value = plan.Name });
        command.Parameters.Add(new SqlParameter("@Price", SqlDbType.Decimal) { Value = plan.Price, Precision = 18, Scale = 2 });
        command.Parameters.Add(new SqlParameter("@BillingInterval", SqlDbType.NVarChar, 20) { Value = plan.BillingInterval.ToString() });
        command.Parameters.Add(new SqlParameter("@SnelStartArtikelOmzetgroepId", SqlDbType.UniqueIdentifier) { Value = (object?)plan.SnelStartArtikelOmzetgroepId ?? DBNull.Value });
        command.Parameters.Add(new SqlParameter("@IsActive", SqlDbType.Bit) { Value = plan.IsActive });

        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task SetSnelStartArtikelIdAsync(Guid id, Guid snelStartArtikelId, CancellationToken cancellationToken = default)
    {
        _logger.LogDebug("Executing dbo.SubscriptionPlans_SetSnelStartArtikelId for plan {PlanId}", id);

        await using var connection = _sqlConnectionFactory.CreateConnection();
        await connection.OpenAsync(cancellationToken);

        await using var command = new SqlCommand("dbo.SubscriptionPlans_SetSnelStartArtikelId", connection)
        {
            CommandType = CommandType.StoredProcedure
        };

        command.Parameters.Add(new SqlParameter("@Id", SqlDbType.UniqueIdentifier) { Value = id });
        command.Parameters.Add(new SqlParameter("@SnelStartArtikelId", SqlDbType.UniqueIdentifier) { Value = snelStartArtikelId });

        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        _logger.LogDebug("Executing dbo.SubscriptionPlans_Delete for plan {PlanId}", id);

        await using var connection = _sqlConnectionFactory.CreateConnection();
        await connection.OpenAsync(cancellationToken);

        await using var command = new SqlCommand("dbo.SubscriptionPlans_Delete", connection)
        {
            CommandType = CommandType.StoredProcedure
        };

        command.Parameters.Add(new SqlParameter("@Id", SqlDbType.UniqueIdentifier) { Value = id });

        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static SubscriptionPlan Map(SqlDataReader reader)
    {
        return new SubscriptionPlan
        {
            Id = reader.GetGuid(reader.GetOrdinal("Id")),
            Name = reader.GetString(reader.GetOrdinal("Name")),
            Price = reader.GetDecimal(reader.GetOrdinal("Price")),
            BillingInterval = Enum.Parse<SubscriptionBillingInterval>(
                reader.GetString(reader.GetOrdinal("BillingInterval")), ignoreCase: true),
            SnelStartArtikelId = reader.IsDBNull(reader.GetOrdinal("SnelStartArtikelId"))
                ? null
                : reader.GetGuid(reader.GetOrdinal("SnelStartArtikelId")),
            SnelStartArtikelOmzetgroepId = reader.IsDBNull(reader.GetOrdinal("SnelStartArtikelOmzetgroepId"))
                ? null
                : reader.GetGuid(reader.GetOrdinal("SnelStartArtikelOmzetgroepId")),
            IsActive = reader.GetBoolean(reader.GetOrdinal("IsActive")),
            CreatedUtc = reader.GetDateTime(reader.GetOrdinal("CreatedUtc")),
            ModifiedUtc = reader.IsDBNull(reader.GetOrdinal("ModifiedUtc"))
                ? null
                : reader.GetDateTime(reader.GetOrdinal("ModifiedUtc"))
        };
    }
}
