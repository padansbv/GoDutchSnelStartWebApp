using System.Data;
using GoDutchSnelStartWebApp.Application.Abstractions.Repositories.Billing;
using GoDutchSnelStartWebApp.Domain.Entities.Billing;
using GoDutchSnelStartWebApp.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;

namespace GoDutchSnelStartWebApp.Infrastructure.Repositories.Billing;

public sealed class SnelStartBillingConnectionRepository : ISnelStartBillingConnectionRepository
{
    private readonly ISqlConnectionFactory _sqlConnectionFactory;
    private readonly ILogger<SnelStartBillingConnectionRepository> _logger;

    public SnelStartBillingConnectionRepository(
        ISqlConnectionFactory sqlConnectionFactory,
        ILogger<SnelStartBillingConnectionRepository> logger)
    {
        _sqlConnectionFactory = sqlConnectionFactory;
        _logger = logger;
    }

    public async Task<SnelStartBillingConnection?> GetAsync(CancellationToken cancellationToken = default)
    {
        _logger.LogDebug("Executing dbo.SnelStartBillingConnection_Get");

        await using var connection = _sqlConnectionFactory.CreateConnection();
        await connection.OpenAsync(cancellationToken);

        await using var command = new SqlCommand("dbo.SnelStartBillingConnection_Get", connection)
        {
            CommandType = CommandType.StoredProcedure
        };

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);

        if (!await reader.ReadAsync(cancellationToken))
        {
            return null;
        }

        return new SnelStartBillingConnection
        {
            Id = reader.GetGuid(reader.GetOrdinal("Id")),
            AuthUrl = reader.GetString(reader.GetOrdinal("AuthUrl")),
            ApiBaseUrl = reader.GetString(reader.GetOrdinal("ApiBaseUrl")),
            AdministrationName = reader.IsDBNull(reader.GetOrdinal("AdministrationName"))
                ? null
                : reader.GetString(reader.GetOrdinal("AdministrationName")),
            ClientKeyEncrypted = reader.IsDBNull(reader.GetOrdinal("ClientKeyEncrypted"))
                ? null
                : reader.GetString(reader.GetOrdinal("ClientKeyEncrypted")),
            IsActive = reader.GetBoolean(reader.GetOrdinal("IsActive")),
            CreatedUtc = reader.GetDateTime(reader.GetOrdinal("CreatedUtc")),
            ModifiedUtc = reader.IsDBNull(reader.GetOrdinal("ModifiedUtc"))
                ? null
                : reader.GetDateTime(reader.GetOrdinal("ModifiedUtc"))
        };
    }

    public async Task UpsertAsync(SnelStartBillingConnection connection, CancellationToken cancellationToken = default)
    {
        _logger.LogDebug("Executing dbo.SnelStartBillingConnection_Upsert");

        await using var sqlConnection = _sqlConnectionFactory.CreateConnection();
        await sqlConnection.OpenAsync(cancellationToken);

        await using var command = new SqlCommand("dbo.SnelStartBillingConnection_Upsert", sqlConnection)
        {
            CommandType = CommandType.StoredProcedure
        };

        command.Parameters.Add(new SqlParameter("@AuthUrl", SqlDbType.NVarChar, 500) { Value = connection.AuthUrl });
        command.Parameters.Add(new SqlParameter("@ApiBaseUrl", SqlDbType.NVarChar, 500) { Value = connection.ApiBaseUrl });
        command.Parameters.Add(new SqlParameter("@AdministrationName", SqlDbType.NVarChar, 200) { Value = (object?)connection.AdministrationName ?? DBNull.Value });
        command.Parameters.Add(new SqlParameter("@ClientKeyEncrypted", SqlDbType.NVarChar) { Value = (object?)connection.ClientKeyEncrypted ?? DBNull.Value });
        command.Parameters.Add(new SqlParameter("@IsActive", SqlDbType.Bit) { Value = connection.IsActive });

        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
