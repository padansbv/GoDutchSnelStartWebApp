using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using GoDutchSnelStartWebApp.Application.Abstractions.Repositories;
using GoDutchSnelStartWebApp.Application.Abstractions.Security;
using GoDutchSnelStartWebApp.Application.Configuration;
using GoDutchSnelStartWebApp.Application.GoDutchAccounts.Dtos;
using GoDutchSnelStartWebApp.Application.GoDutchAccounts.Interfaces;
using GoDutchSnelStartWebApp.Domain.Entities;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GoDutchSnelStartWebApp.Infrastructure.ExternalServices.GoDutch;

public sealed class GoDutchAccountLookupService : IGoDutchAccountLookupService
{
    private static readonly Regex MaskedAccountSuffix = new(@"\**\d+\s*$", RegexOptions.Compiled);

    private readonly HttpClient _httpClient;
    private readonly ITenantGoDutchConnectionRepository _connectionRepository;
    private readonly IBankAccountRepository _bankAccountRepository;
    private readonly ITenantRepository _tenantRepository;
    private readonly ISecretEncryptionService _encryptionService;
    private readonly ILogger<GoDutchAccountLookupService> _logger;
    private readonly GoDutchApiRetryOptions _retryOptions;
    private readonly Random _random = new();

    public GoDutchAccountLookupService(
        HttpClient httpClient,
        ITenantGoDutchConnectionRepository connectionRepository,
        IBankAccountRepository bankAccountRepository,
        ITenantRepository tenantRepository,
        ISecretEncryptionService encryptionService,
        ILogger<GoDutchAccountLookupService> logger,
        IOptions<GoDutchApiRetryOptions> retryOptions)
    {
        _httpClient = httpClient;
        _connectionRepository = connectionRepository;
        _bankAccountRepository = bankAccountRepository;
        _tenantRepository = tenantRepository;
        _encryptionService = encryptionService;
        _logger = logger;
        _retryOptions = retryOptions.Value;
    }

    public async Task<IReadOnlyList<GoDutchAccountLookupDto>> GetAccountsAsync(
        Guid tenantId,
        CancellationToken cancellationToken = default)
    {
        var connection = await _connectionRepository.GetByTenantIdAsync(tenantId, cancellationToken);
        var requestContext = CreateRequestContext(connection, tenantId);

        var tenant = await _tenantRepository.GetByIdAsync(tenantId, cancellationToken);
        var tenantNameTokens = new[] { NormalizeCompanyName(tenant?.Name), NormalizeCompanyName(tenant?.CompanyName) }
            .Where(x => !string.IsNullOrEmpty(x))
            .Distinct()
            .ToList();

        var existingBankAccounts = (await _bankAccountRepository.GetByTenantIdAsync(
            tenantId,
            cancellationToken)).ToList();

        var existingBankAccountsByIban = existingBankAccounts
            .Where(x => !string.IsNullOrWhiteSpace(x.Iban))
            .GroupBy(x => NormalizeIban(x.Iban), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(x => x.Key, x => x.First(), StringComparer.OrdinalIgnoreCase);

        _logger.LogInformation(
            "GoDutch bankrekening lookup gestart. TenantId: {TenantId}, bestaande bankaccounts: {ExistingCount}.",
            tenantId,
            existingBankAccounts.Count);

        var accountsJson = await SendGetWithRetryAsync(
            context: requestContext,
            relativeUrl: "api/accounts",
            operationName: "GoDutch accounts lookup",
            tenantId: tenantId,
            cancellationToken: cancellationToken);

        using var accountsDoc = JsonDocument.Parse(accountsJson);

        if (!accountsDoc.RootElement.TryGetProperty("results", out var results) ||
            results.ValueKind != JsonValueKind.Array)
        {
            _logger.LogWarning(
                "GoDutch accounts lookup response bevat geen geldige results-array. TenantId: {TenantId}.",
                tenantId);

            return Array.Empty<GoDutchAccountLookupDto>();
        }

        var accounts = new List<GoDutchAccountLookupDto>();
        var hiddenCrossTenantCount = 0;
        var hiddenNameMismatchCount = 0;

        foreach (var account in results.EnumerateArray())
        {
            var accountId = GetString(account, "id") ?? string.Empty;
            var iban = NormalizeIban(GetString(account, "iban"));

            if (string.IsNullOrWhiteSpace(accountId) && string.IsNullOrWhiteSpace(iban))
            {
                continue;
            }

            existingBankAccountsByIban.TryGetValue(iban, out var existingBankAccount);

            if (!string.IsNullOrWhiteSpace(iban))
            {
                var claimedByOtherTenant = (await _bankAccountRepository.GetByIbanAsync(iban, cancellationToken))
                    .FirstOrDefault(x => x.TenantId != tenantId);

                if (claimedByOtherTenant is not null)
                {
                    hiddenCrossTenantCount++;

                    _logger.LogWarning(
                        "GoDutch account lookup: IBAN {Iban} die GoDutch teruggaf voor tenant {TenantId} staat al geregistreerd bij een andere tenant ({ExistingTenantId}). Dit account wordt niet getoond (mogelijke GoDutch-API-scoping-fout).",
                        iban,
                        tenantId,
                        claimedByOtherTenant.TenantId);

                    continue;
                }
            }

            var accountName = GetFirstString(
                account,
                "accountName",
                "name",
                "label",
                "description");

            var accountHolderName = GetFirstString(
                account,
                "accountHolderName",
                "holderName",
                "ownerName");

            // GoDutch v1 geeft via de (gedeelde) tenant-credentials soms ook rekeningen van een
            // andere klant terug (bevestigde API-scoping-fout). Een account dat nog nergens
            // lokaal gekoppeld is EN waarvan de naam duidelijk niet bij deze tenant hoort, wordt
            // niet getoond, ook al is er nog geen eigen BankAccount-rij om tegen te matchen.
            if (existingBankAccount is null
                && tenantNameTokens.Count > 0
                && !AccountNameLikelyBelongsToTenant(accountName, accountHolderName, tenantNameTokens))
            {
                hiddenNameMismatchCount++;

                _logger.LogWarning(
                    "GoDutch account lookup: account {AccountId} (IBAN {Iban}, naam '{AccountName}') voor tenant {TenantId} komt naamsmatig niet overeen met de tenant. Dit account wordt niet getoond (mogelijke GoDutch-API-scoping-fout).",
                    accountId,
                    iban,
                    accountName ?? accountHolderName,
                    tenantId);

                continue;
            }

            var dto = new GoDutchAccountLookupDto
            {
                GoDutchAccountId = accountId,
                Iban = iban,
                AccountName = accountName,
                AccountHolderName = accountHolderName,
                AlreadyExists = existingBankAccount is not null,
                ExistingBankAccountId = existingBankAccount?.Id
            };

            accounts.Add(dto);

            _logger.LogDebug(
                "GoDutch account lookup gelezen. TenantId: {TenantId}, AccountId: {AccountId}, IBAN: {Iban}, AlreadyExists: {AlreadyExists}, ExistingBankAccountId: {ExistingBankAccountId}.",
                tenantId,
                dto.GoDutchAccountId,
                dto.Iban,
                dto.AlreadyExists,
                dto.ExistingBankAccountId);
        }

        var orderedAccounts = accounts
            .OrderBy(x => x.AlreadyExists)
            .ThenBy(x => x.Iban)
            .ThenBy(x => x.GoDutchAccountId)
            .ToList();

        _logger.LogInformation(
            "GoDutch bankrekening lookup afgerond. TenantId: {TenantId}, ontvangen: {ReceivedCount}, bestaande matches: {ExistingMatches}, verborgen wegens cross-tenant IBAN-match: {HiddenCrossTenantCount}, verborgen wegens naamsmismatch: {HiddenNameMismatchCount}.",
            tenantId,
            orderedAccounts.Count,
            orderedAccounts.Count(x => x.AlreadyExists),
            hiddenCrossTenantCount,
            hiddenNameMismatchCount);

        return orderedAccounts;
    }

    private static bool AccountNameLikelyBelongsToTenant(
        string? accountName,
        string? accountHolderName,
        IReadOnlyList<string> tenantNameTokens)
    {
        var candidates = new[] { NormalizeCompanyName(accountName), NormalizeCompanyName(accountHolderName) }
            .Where(x => !string.IsNullOrEmpty(x))
            .ToList();

        if (candidates.Count == 0)
        {
            // GoDutch gaf geen bruikbare naam terug om op te vergelijken; dan kunnen we dit niet
            // beoordelen en vallen we terug op de IBAN-based cross-tenant check verderop.
            return true;
        }

        return candidates.Any(candidate => tenantNameTokens.Any(tenantToken =>
            candidate.Contains(tenantToken, StringComparison.Ordinal)
            || tenantToken.Contains(candidate, StringComparison.Ordinal)));
    }

    private static string NormalizeCompanyName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return string.Empty;
        }

        // Verwijdert een gemaskeerde rekeningsuffix zoals " **6080" voordat op bedrijfsnaam
        // vergeleken wordt.
        var withoutMaskedSuffix = MaskedAccountSuffix.Replace(name.Trim(), string.Empty);

        return new string(withoutMaskedSuffix.Where(char.IsLetter).ToArray()).ToUpperInvariant();
    }

    public async Task<GoDutchConnectionTestResultDto> TestConnectionAsync(
        Guid tenantId,
        CancellationToken cancellationToken = default)
    {
        var connection = await _connectionRepository.GetByTenantIdAsync(tenantId, cancellationToken);
        if (connection is null)
        {
            return Failed(null, "Er zijn nog geen GoDutch-gegevens opgeslagen voor deze tenant.");
        }

        RequestContext context;
        try
        {
            context = CreateRequestContext(connection, tenantId, requireActive: false);
        }
        catch (InvalidOperationException ex)
        {
            return Failed(connection.ApiBaseUrl, $"Opgeslagen gegevens onvolledig: {ex.Message}");
        }

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(context.BaseUri, "api/accounts"));
            request.Headers.Authorization = context.AuthorizationHeader;

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(30));

            using var response = await _httpClient.SendAsync(request, timeout.Token);
            var statusCode = (int)response.StatusCode;

            _logger.LogInformation(
                "GoDutch v1-verbindingstest uitgevoerd. TenantId: {TenantId}, StatusCode: {StatusCode}.",
                tenantId,
                statusCode);

            if (response.IsSuccessStatusCode)
            {
                return new GoDutchConnectionTestResultDto
                {
                    Success = true,
                    StatusCode = statusCode,
                    ApiBaseUrl = context.BaseUri.ToString(),
                    Message = connection.IsActive
                        ? "Verbinding geslaagd: GoDutch accepteert de opgeslagen gegevens."
                        : "Verbinding geslaagd, maar de koppeling staat op inactief: de sync gebruikt hem pas als u hem activeert."
                };
            }

            var body = await response.Content.ReadAsStringAsync(timeout.Token);
            var message = response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden
                ? "GoDutch weigert de gebruikersnaam of het wachtwoord."
                : "GoDutch gaf een foutmelding terug.";

            return new GoDutchConnectionTestResultDto
            {
                Success = false,
                StatusCode = statusCode,
                ApiBaseUrl = context.BaseUri.ToString(),
                Message = $"{message} (HTTP {statusCode}){FormatDetail(body)}"
            };
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning(ex, "GoDutch v1-verbindingstest: GoDutch niet bereikbaar. TenantId: {TenantId}.", tenantId);
            return Failed(context.BaseUri.ToString(), $"GoDutch is niet bereikbaar op {context.BaseUri}: {ex.Message}");
        }

        static GoDutchConnectionTestResultDto Failed(string? apiBaseUrl, string message) =>
            new() { Success = false, ApiBaseUrl = apiBaseUrl, Message = message };

        static string FormatDetail(string? body)
        {
            if (string.IsNullOrWhiteSpace(body))
            {
                return string.Empty;
            }

            var trimmed = body.Trim();
            return " — " + (trimmed.Length > 200 ? trimmed[..200] + "…" : trimmed);
        }
    }

    private RequestContext CreateRequestContext(TenantGoDutchConnection? connection, Guid tenantId, bool requireActive = true)
    {
        if (connection is null)
        {
            throw new InvalidOperationException("TenantGoDutchConnection not found.");
        }

        if (requireActive && !connection.IsActive)
        {
            throw new InvalidOperationException("TenantGoDutchConnection is not active.");
        }

        if (string.IsNullOrWhiteSpace(connection.ApiBaseUrl))
        {
            throw new InvalidOperationException("GoDutch ApiBaseUrl missing for tenant connection.");
        }

        if (string.IsNullOrWhiteSpace(connection.Username))
        {
            throw new InvalidOperationException("GoDutch Username missing for tenant connection.");
        }

        if (string.IsNullOrWhiteSpace(connection.PasswordEncrypted))
        {
            throw new InvalidOperationException("GoDutch Password missing for tenant connection.");
        }

        var password = _encryptionService.Decrypt(connection.PasswordEncrypted);

        if (string.IsNullOrWhiteSpace(password))
        {
            throw new InvalidOperationException("GoDutch password could not be decrypted for tenant connection.");
        }

        var normalizedBaseUrl = connection.ApiBaseUrl.Trim().TrimEnd('/') + "/";
        var baseUri = new Uri(normalizedBaseUrl, UriKind.Absolute);

        var authValue = Convert.ToBase64String(
            Encoding.UTF8.GetBytes($"{connection.Username}:{password}"));

        var authorizationHeader = new AuthenticationHeaderValue("Basic", authValue);

        _logger.LogDebug(
            "GoDutch request context aangemaakt vanuit tenant connection. TenantId: {TenantId}, ApiBaseUrl: {ApiBaseUrl}.",
            tenantId,
            normalizedBaseUrl);

        return new RequestContext(baseUri, authorizationHeader);
    }

    // Headers per request i.p.v. op de (gedeelde, door IHttpClientFactory gepoolde) HttpClient.
    private sealed record RequestContext(Uri BaseUri, AuthenticationHeaderValue AuthorizationHeader);

    private async Task<string> SendGetWithRetryAsync(
        RequestContext context,
        string relativeUrl,
        string operationName,
        Guid tenantId,
        CancellationToken cancellationToken)
    {
        var maxAttempts = NormalizeMaxAttempts(_retryOptions.MaxAttempts);

        for (var attempt = 1; attempt <= maxAttempts; attempt++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(context.BaseUri, relativeUrl));
            request.Headers.Authorization = context.AuthorizationHeader;

            using var response = await _httpClient.SendAsync(request, cancellationToken);
            var body = await response.Content.ReadAsStringAsync(cancellationToken);

            _logger.LogDebug(
                "{OperationName} endpoint aangeroepen. TenantId: {TenantId}, Attempt: {Attempt}/{MaxAttempts}, StatusCode: {StatusCode}, ResponseLength: {ResponseLength}, Url: {Url}.",
                operationName,
                tenantId,
                attempt,
                maxAttempts,
                (int)response.StatusCode,
                body?.Length ?? 0,
                relativeUrl);

            if (response.IsSuccessStatusCode)
            {
                if (string.IsNullOrWhiteSpace(body))
                {
                    throw new InvalidOperationException($"{operationName} response was leeg.");
                }

                return body;
            }

            if (!ShouldRetry(response.StatusCode, attempt, maxAttempts))
            {
                throw new InvalidOperationException(
                    $"{operationName} call failed: {(int)response.StatusCode} - {body}");
            }

            var delay = CalculateDelay(response, attempt);

            _logger.LogWarning(
                "{OperationName} tijdelijk mislukt. Retry volgt. TenantId: {TenantId}, Attempt: {Attempt}/{MaxAttempts}, StatusCode: {StatusCode}, DelayMs: {DelayMs}.",
                operationName,
                tenantId,
                attempt,
                maxAttempts,
                (int)response.StatusCode,
                (int)delay.TotalMilliseconds);

            await Task.Delay(delay, cancellationToken);
        }

        throw new InvalidOperationException(
            $"{operationName} call failed after {maxAttempts} attempts.");
    }

    private bool ShouldRetry(HttpStatusCode statusCode, int attempt, int maxAttempts)
    {
        if (!_retryOptions.Enabled)
        {
            return false;
        }

        if (attempt >= maxAttempts)
        {
            return false;
        }

        return statusCode == HttpStatusCode.TooManyRequests
               || statusCode == HttpStatusCode.RequestTimeout
               || (int)statusCode >= 500;
    }

    private TimeSpan CalculateDelay(HttpResponseMessage response, int attempt)
    {
        var retryAfter = response.Headers.RetryAfter;

        if (retryAfter?.Delta is TimeSpan delta && delta > TimeSpan.Zero)
        {
            return delta;
        }

        if (retryAfter?.Date is DateTimeOffset retryDate)
        {
            var retryDelay = retryDate - DateTimeOffset.UtcNow;
            if (retryDelay > TimeSpan.Zero)
            {
                return retryDelay;
            }
        }

        var initialDelayMs = _retryOptions.InitialDelayMilliseconds <= 0
            ? 1500
            : _retryOptions.InitialDelayMilliseconds;

        var maxDelayMs = _retryOptions.MaxDelayMilliseconds <= 0
            ? 15000
            : _retryOptions.MaxDelayMilliseconds;

        var jitterMs = _retryOptions.JitterMilliseconds <= 0
            ? 0
            : _random.Next(0, _retryOptions.JitterMilliseconds + 1);

        var multiplier = Math.Pow(2, attempt - 1);
        var calculatedDelayMs = (int)Math.Min(initialDelayMs * multiplier, maxDelayMs);

        return TimeSpan.FromMilliseconds(calculatedDelayMs + jitterMs);
    }

    private static int NormalizeMaxAttempts(int maxAttempts)
    {
        return maxAttempts < 1 ? 1 : maxAttempts;
    }

    private static string NormalizeIban(string? iban)
    {
        return (iban ?? string.Empty)
            .Replace(" ", string.Empty)
            .Trim()
            .ToUpperInvariant();
    }

    private static string? GetString(JsonElement element, string propertyName)
    {
        if (!element.TryGetProperty(propertyName, out var property))
        {
            return null;
        }

        return property.ValueKind == JsonValueKind.String
            ? property.GetString()
            : property.ToString();
    }

    private static string? GetFirstString(JsonElement element, params string[] propertyNames)
    {
        foreach (var propertyName in propertyNames)
        {
            var value = GetString(element, propertyName);
            if (!string.IsNullOrWhiteSpace(value))
            {
                return value.Trim();
            }
        }

        return null;
    }
}
