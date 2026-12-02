using GoDutchSnelStartWebApp.Application.Abstractions.Repositories.Billing;
using GoDutchSnelStartWebApp.Application.Abstractions.Security;
using GoDutchSnelStartWebApp.Application.Billing.Dtos;
using GoDutchSnelStartWebApp.Application.Billing.Interfaces;
using GoDutchSnelStartWebApp.Domain.Entities.Billing;
using Microsoft.Extensions.Logging;

namespace GoDutchSnelStartWebApp.Application.Billing.Services;

public sealed class SnelStartBillingConnectionService : ISnelStartBillingConnectionService
{
    private readonly ISnelStartBillingConnectionRepository _repository;
    private readonly ISecretEncryptionService _encryptionService;
    private readonly ILogger<SnelStartBillingConnectionService> _logger;

    public SnelStartBillingConnectionService(
        ISnelStartBillingConnectionRepository repository,
        ISecretEncryptionService encryptionService,
        ILogger<SnelStartBillingConnectionService> logger)
    {
        _repository = repository;
        _encryptionService = encryptionService;
        _logger = logger;
    }

    public async Task<SnelStartBillingConnectionDto?> GetAsync(CancellationToken cancellationToken = default)
    {
        var connection = await _repository.GetAsync(cancellationToken);

        if (connection is null)
        {
            return null;
        }

        return new SnelStartBillingConnectionDto
        {
            AuthUrl = connection.AuthUrl,
            ApiBaseUrl = connection.ApiBaseUrl,
            AdministrationName = connection.AdministrationName,
            HasClientKey = !string.IsNullOrWhiteSpace(connection.ClientKeyEncrypted),
            IsActive = connection.IsActive,
            ModifiedUtc = connection.ModifiedUtc
        };
    }

    public async Task UpdateAsync(UpdateSnelStartBillingConnectionRequest request, CancellationToken cancellationToken = default)
    {
        if (request is null)
        {
            throw new ArgumentNullException(nameof(request));
        }

        if (string.IsNullOrWhiteSpace(request.AuthUrl))
        {
            throw new InvalidOperationException("AuthUrl is required.");
        }

        if (string.IsNullOrWhiteSpace(request.ApiBaseUrl))
        {
            throw new InvalidOperationException("ApiBaseUrl is required.");
        }

        var existing = await _repository.GetAsync(cancellationToken);

        var connection = new SnelStartBillingConnection
        {
            Id = existing?.Id ?? Guid.NewGuid(),
            AuthUrl = request.AuthUrl.Trim(),
            ApiBaseUrl = request.ApiBaseUrl.Trim(),
            AdministrationName = string.IsNullOrWhiteSpace(request.AdministrationName)
                ? null
                : request.AdministrationName.Trim(),
            ClientKeyEncrypted = existing?.ClientKeyEncrypted,
            IsActive = request.IsActive
        };

        if (!string.IsNullOrWhiteSpace(request.ClientKey))
        {
            var encrypted = _encryptionService.Encrypt(request.ClientKey);

            if (string.IsNullOrWhiteSpace(encrypted))
            {
                throw new InvalidOperationException("ClientKey could not be encrypted.");
            }

            connection.ClientKeyEncrypted = encrypted;
        }
        else if (existing is null)
        {
            throw new InvalidOperationException("ClientKey is required for a new connection.");
        }

        await _repository.UpsertAsync(connection, cancellationToken);

        _logger.LogInformation("SnelStart billing-koppeling bijgewerkt. IsActive: {IsActive}.", connection.IsActive);
    }
}
