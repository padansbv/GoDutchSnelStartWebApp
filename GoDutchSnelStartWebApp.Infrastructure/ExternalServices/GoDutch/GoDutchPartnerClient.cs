using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using GoDutchSnelStartWebApp.Application.Configuration;
using GoDutchSnelStartWebApp.Application.GoDutchPartner;
using GoDutchSnelStartWebApp.Application.GoDutchPartner.Dtos;
using GoDutchSnelStartWebApp.Application.GoDutchPartner.Interfaces;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GoDutchSnelStartWebApp.Infrastructure.ExternalServices.GoDutch;

public sealed class GoDutchPartnerClient : IGoDutchPartnerClient
{
    private const string PartnersPrefix = "api/v2/partners/";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IGoDutchAccessTokenProvider _tokenProvider;
    private readonly IOptionsMonitor<GoDutchGlobalOptions> _options;
    private readonly ILogger<GoDutchPartnerClient> _logger;

    public GoDutchPartnerClient(
        IHttpClientFactory httpClientFactory,
        IGoDutchAccessTokenProvider tokenProvider,
        IOptionsMonitor<GoDutchGlobalOptions> options,
        ILogger<GoDutchPartnerClient> logger)
    {
        _httpClientFactory = httpClientFactory;
        _tokenProvider = tokenProvider;
        _options = options;
        _logger = logger;
    }

    public async Task<GoDutchPartnerConnectionTestDto> TestConnectionAsync(CancellationToken cancellationToken = default)
    {
        var options = _options.CurrentValue;
        var baseUrl = options.GetApiBaseUri().ToString();

        if (!options.HasClientCredentials)
        {
            return new GoDutchPartnerConnectionTestDto
            {
                Success = false,
                Stage = "config",
                ApiBaseUrl = baseUrl,
                Message = "GoDutchGlobal:ClientId / ClientSecret ontbreken in de configuratie."
            };
        }

        GoDutchAccessToken token;
        try
        {
            // Altijd vers token voor een expliciete test.
            _tokenProvider.Invalidate(managerKey: null);
            token = await _tokenProvider.GetTokenAsync(managerKey: null, cancellationToken);
        }
        catch (Exception ex) when (ex is GoDutchAuthenticationException or HttpRequestException or TaskCanceledException)
        {
            _logger.LogWarning(ex, "GoDutch v2 verbindingstest: token-aanvraag mislukt.");
            return new GoDutchPartnerConnectionTestDto
            {
                Success = false,
                Stage = "token",
                ApiBaseUrl = baseUrl,
                StatusCode = (ex as GoDutchAuthenticationException)?.StatusCode,
                Message = ex.Message
            };
        }

        try
        {
            var me = await SendAsync<PartnerMeResponse>(HttpMethod.Get, "me", managerKey: null, body: null, cancellationToken);

            return new GoDutchPartnerConnectionTestDto
            {
                Success = true,
                Stage = "partners/me",
                ApiBaseUrl = baseUrl,
                StatusCode = 200,
                Message = "Verbinding met GoDutch Partner-API v2 werkt.",
                TokenScope = token.Scope,
                TokenExpiresAtUtc = token.ExpiresAtUtc,
                PartnerName = me.Name,
                PartnerType = me.Type,
                Capabilities = me.Capabilities ?? new List<string>()
            };
        }
        catch (Exception ex) when (ex is GoDutchApiException or HttpRequestException or TaskCanceledException or JsonException)
        {
            _logger.LogWarning(ex, "GoDutch v2 verbindingstest: partners/me mislukt.");
            return new GoDutchPartnerConnectionTestDto
            {
                Success = false,
                Stage = "partners/me",
                ApiBaseUrl = baseUrl,
                StatusCode = (ex as GoDutchApiException)?.StatusCode,
                Message = ex.Message,
                TokenScope = token.Scope,
                TokenExpiresAtUtc = token.ExpiresAtUtc
            };
        }
    }

    public async Task<GoDutchManagerDto> CreateManagerAsync(
        CreateGoDutchManagerRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (string.IsNullOrWhiteSpace(request.Name))
        {
            throw new ArgumentException("Naam van de manager is verplicht.", nameof(request));
        }

        var body = new
        {
            name = request.Name.Trim(),
            email = string.IsNullOrWhiteSpace(request.Email) ? null : request.Email.Trim(),
            external_id = string.IsNullOrWhiteSpace(request.ExternalId) ? null : request.ExternalId.Trim()
        };

        var manager = await SendAsync<GoDutchManagerDto>(HttpMethod.Post, "managers", managerKey: null, body, cancellationToken);

        _logger.LogInformation(
            "GoDutch manager aangemaakt. ExternalId: {ExternalId}, actief: {IsActive}.",
            manager.ExternalId,
            manager.IsActive);

        return manager;
    }

    public async Task<GoDutchManagerKeyRefreshResult> RefreshManagerKeyAsync(
        string managerKey,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(managerKey))
        {
            throw new ArgumentException("managerKey is verplicht.", nameof(managerKey));
        }

        try
        {
            var manager = await SendAsync<GoDutchManagerDto>(
                HttpMethod.Post,
                "managers/refresh",
                managerKey: null,
                body: null,
                cancellationToken,
                configure: r => r.Headers.Add("X-Manager-Key", managerKey.Trim()));

            // Oude key is na refresh niet meer bruikbaar voor tokens.
            _tokenProvider.Invalidate(managerKey);

            return new GoDutchManagerKeyRefreshResult(GoDutchManagerKeyRefreshOutcome.Refreshed, manager);
        }
        catch (GoDutchApiException ex) when (ex.StatusCode == (int)HttpStatusCode.BadRequest)
        {
            return new GoDutchManagerKeyRefreshResult(GoDutchManagerKeyRefreshOutcome.NotYetDue, null);
        }
        catch (GoDutchApiException ex) when (ex.StatusCode == (int)HttpStatusCode.NotFound)
        {
            _tokenProvider.Invalidate(managerKey);
            return new GoDutchManagerKeyRefreshResult(GoDutchManagerKeyRefreshOutcome.InvalidOrExpired, null);
        }
    }

    public async Task<GoDutchOnboardingDto> CreateOnboardingAsync(
        CreateGoDutchOnboardingRequest request,
        string? managerKey,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (string.IsNullOrWhiteSpace(request.Email))
        {
            throw new ArgumentException("E-mailadres is verplicht voor een GoDutch-onboarding.", nameof(request));
        }

        if (request.Type is not ("company" or "individual"))
        {
            throw new ArgumentException("Type moet 'company' of 'individual' zijn.", nameof(request));
        }

        if (request.ExternalReference is { Length: > 255 })
        {
            throw new ArgumentException("ExternalReference mag maximaal 255 tekens zijn.", nameof(request));
        }

        var body = new
        {
            type = request.Type,
            external_reference = request.ExternalReference,
            send_invitation = request.SendInvitation,
            data = new { email = request.Email.Trim() }
        };

        var onboarding = await SendAsync<GoDutchOnboardingDto>(HttpMethod.Post, "onboardings", managerKey, body, cancellationToken);

        _logger.LogInformation(
            "GoDutch onboarding aangemaakt. Id: {OnboardingId}, ExternalReference: {ExternalReference}, status: {Status}, managed: {Managed}.",
            onboarding.Id,
            onboarding.ExternalReference,
            onboarding.Status,
            managerKey is not null);

        return onboarding;
    }

    public Task<GoDutchOnboardingDto> GetOnboardingAsync(
        string publicId,
        string? managerKey,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(publicId))
        {
            throw new ArgumentException("publicId is verplicht.", nameof(publicId));
        }

        return SendAsync<GoDutchOnboardingDto>(
            HttpMethod.Get,
            "onboardings/" + Uri.EscapeDataString(publicId.Trim()),
            managerKey,
            body: null,
            cancellationToken);
    }

    public async Task<IReadOnlyList<GoDutchPartnerAccountDto>> GetAccountsAsync(
        string managerKey,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(managerKey))
        {
            throw new ArgumentException("managerKey is verplicht.", nameof(managerKey));
        }

        var accounts = await SendAsync<List<GoDutchPartnerAccountDto>>(
            HttpMethod.Get, "accounts", managerKey, body: null, cancellationToken);

        return accounts;
    }

    public async Task<IReadOnlyList<GoDutchPartnerTransactionDto>> GetAccountTransactionsAsync(
        string accountId,
        string managerKey,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(accountId))
        {
            throw new ArgumentException("accountId is verplicht.", nameof(accountId));
        }

        if (string.IsNullOrWhiteSpace(managerKey))
        {
            throw new ArgumentException("managerKey is verplicht.", nameof(managerKey));
        }

        var relativePath = "accounts/" + Uri.EscapeDataString(accountId.Trim()) + "/transactions";
        var responseBody = await SendRawAsync(HttpMethod.Get, relativePath, managerKey, body: null, cancellationToken);

        // De v2-documentatie is hier niet eenduidig: "zelfde velden als v1" (dat een {"results":[...]}
        // envelope gebruikt), maar accounts zelf komen in v2 als kale array terug. Beide vormen
        // afvangen i.p.v. gokken op één vorm en crashen op de andere.
        using var document = JsonDocument.Parse(responseBody);
        var root = document.RootElement;

        if (root.ValueKind == JsonValueKind.Array)
        {
            return root.Deserialize<List<GoDutchPartnerTransactionDto>>(JsonOptions) ?? [];
        }

        if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty("results", out var results) &&
            results.ValueKind == JsonValueKind.Array)
        {
            return results.Deserialize<List<GoDutchPartnerTransactionDto>>(JsonOptions) ?? [];
        }

        _logger.LogWarning(
            "GoDutch v2 accounts/{AccountId}/transactions: onverwachte responsvorm, geen array of results-property.",
            accountId);

        return [];
    }

    /// <summary>
    /// Verstuurt een request met Bearer-token. Bij 401 wordt het token één keer vernieuwd en opnieuw geprobeerd.
    /// </summary>
    private async Task<T> SendAsync<T>(
        HttpMethod method,
        string relativePath,
        string? managerKey,
        object? body,
        CancellationToken cancellationToken,
        Action<HttpRequestMessage>? configure = null)
    {
        var responseBody = await SendRawAsync(method, relativePath, managerKey, body, cancellationToken, configure);

        var result = JsonSerializer.Deserialize<T>(responseBody, JsonOptions);
        return result ?? throw new JsonException($"GoDutch {method} {relativePath}: lege respons.");
    }

    private async Task<string> SendRawAsync(
        HttpMethod method,
        string relativePath,
        string? managerKey,
        object? body,
        CancellationToken cancellationToken,
        Action<HttpRequestMessage>? configure = null)
    {
        var uri = new Uri(_options.CurrentValue.GetApiBaseUri(), PartnersPrefix + relativePath);
        var client = _httpClientFactory.CreateClient(GoDutchAccessTokenProvider.HttpClientName);

        for (var attempt = 1; ; attempt++)
        {
            var token = await _tokenProvider.GetTokenAsync(managerKey, cancellationToken);

            using var request = new HttpRequestMessage(method, uri);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.AccessToken);
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

            if (body is not null)
            {
                request.Content = new StringContent(
                    JsonSerializer.Serialize(body, JsonOptions), Encoding.UTF8, "application/json");
            }

            configure?.Invoke(request);

            using var response = await client.SendAsync(request, cancellationToken);
            var responseBody = await response.Content.ReadAsStringAsync(cancellationToken);

            _logger.LogDebug(
                "GoDutch v2 {Method} {Path} → {StatusCode} (poging {Attempt}).",
                method,
                relativePath,
                (int)response.StatusCode,
                attempt);

            if (response.StatusCode == HttpStatusCode.Unauthorized && attempt == 1)
            {
                _tokenProvider.Invalidate(managerKey);
                continue;
            }

            if (!response.IsSuccessStatusCode)
            {
                throw new GoDutchApiException(
                    (int)response.StatusCode,
                    $"GoDutch {method} {relativePath} mislukt: {(int)response.StatusCode} - {Truncate(responseBody)}",
                    responseBody);
            }

            return responseBody;
        }
    }

    private static string Truncate(string? value) =>
        string.IsNullOrEmpty(value) ? string.Empty : value.Length <= 500 ? value : value[..500] + "…";

    private sealed class PartnerMeResponse
    {
        public string? Name { get; set; }
        public string? Type { get; set; }
        public List<string>? Capabilities { get; set; }
    }
}
