using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using GoDutchSnelStartWebApp.Application.Configuration;
using GoDutchSnelStartWebApp.Application.GoDutchPartner;
using GoDutchSnelStartWebApp.Application.GoDutchPartner.Interfaces;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GoDutchSnelStartWebApp.Infrastructure.ExternalServices.GoDutch;

/// <summary>
/// OAuth2 client_credentials tegen <c>POST /api/v2/oauth/token/</c>. Singleton: de cache leeft
/// over requests heen. Per sleutel (partner of manager) hoogstens één gelijktijdige token-aanvraag.
/// </summary>
public sealed class GoDutchAccessTokenProvider : IGoDutchAccessTokenProvider
{
    public const string HttpClientName = "GoDutchV2";
    internal const string TokenPath = "api/v2/oauth/token/";

    private static readonly TimeSpan RefreshMargin = TimeSpan.FromSeconds(60);

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IOptionsMonitor<GoDutchGlobalOptions> _options;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<GoDutchAccessTokenProvider> _logger;

    private readonly ConcurrentDictionary<string, CachedToken> _cache = new();
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _locks = new();

    public GoDutchAccessTokenProvider(
        IHttpClientFactory httpClientFactory,
        IOptionsMonitor<GoDutchGlobalOptions> options,
        TimeProvider timeProvider,
        ILogger<GoDutchAccessTokenProvider> logger)
    {
        _httpClientFactory = httpClientFactory;
        _options = options;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public async Task<GoDutchAccessToken> GetTokenAsync(
        string? managerKey,
        CancellationToken cancellationToken = default)
    {
        var cacheKey = BuildCacheKey(managerKey);

        if (TryGetValid(cacheKey, out var cached))
        {
            return cached;
        }

        var gate = _locks.GetOrAdd(cacheKey, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(cancellationToken);
        try
        {
            if (TryGetValid(cacheKey, out cached))
            {
                return cached;
            }

            var token = await RequestTokenAsync(managerKey, cancellationToken);
            var lifetime = token.ExpiresAtUtc - _timeProvider.GetUtcNow();

            // Bij heel korte levensduur niet de volle marge aftrekken, maar halverwege vernieuwen.
            var margin = lifetime > RefreshMargin * 2 ? RefreshMargin : lifetime / 2;
            _cache[cacheKey] = new CachedToken(token, token.ExpiresAtUtc - margin);

            _logger.LogInformation(
                "GoDutch v2 token opgehaald ({TokenKind}). Geldig tot {ExpiresAtUtc:u}, scope: {Scope}.",
                managerKey is null ? "partner" : "manager",
                token.ExpiresAtUtc,
                token.Scope);

            return token;
        }
        finally
        {
            gate.Release();
        }
    }

    public void Invalidate(string? managerKey)
    {
        _cache.TryRemove(BuildCacheKey(managerKey), out _);
    }

    private bool TryGetValid(string cacheKey, out GoDutchAccessToken token)
    {
        if (_cache.TryGetValue(cacheKey, out var entry) && _timeProvider.GetUtcNow() < entry.RefreshAfterUtc)
        {
            token = entry.Token;
            return true;
        }

        token = null!;
        return false;
    }

    private async Task<GoDutchAccessToken> RequestTokenAsync(string? managerKey, CancellationToken cancellationToken)
    {
        var options = _options.CurrentValue;
        var (clientId, clientSecret) = options.RequireClientCredentials();

        var form = new List<KeyValuePair<string, string>>
        {
            new("grant_type", "client_credentials"),
            new("client_id", clientId),
            new("client_secret", clientSecret)
        };

        if (!string.IsNullOrWhiteSpace(managerKey))
        {
            form.Add(new("manager_key", managerKey.Trim()));
        }

        var client = _httpClientFactory.CreateClient(HttpClientName);
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(options.GetApiBaseUri(), TokenPath))
        {
            Content = new FormUrlEncodedContent(form)
        };

        using var response = await client.SendAsync(request, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            throw new GoDutchAuthenticationException(
                (int)response.StatusCode,
                $"GoDutch token-aanvraag mislukt: {(int)response.StatusCode} - {Truncate(body)}");
        }

        TokenResponse? parsed;
        try
        {
            parsed = JsonSerializer.Deserialize<TokenResponse>(body);
        }
        catch (JsonException ex)
        {
            throw new GoDutchAuthenticationException(
                (int)response.StatusCode, "GoDutch token-respons is geen geldige JSON.", ex);
        }

        if (string.IsNullOrWhiteSpace(parsed?.AccessToken))
        {
            throw new GoDutchAuthenticationException(
                (int)response.StatusCode, "GoDutch token-respons bevat geen access_token.");
        }

        if (!string.IsNullOrWhiteSpace(parsed.TokenType) &&
            !string.Equals(parsed.TokenType, "Bearer", StringComparison.OrdinalIgnoreCase))
        {
            throw new GoDutchAuthenticationException(
                (int)response.StatusCode, $"Onverwacht GoDutch token_type '{parsed.TokenType}'.");
        }

        var expiresIn = parsed.ExpiresIn is > 0 ? parsed.ExpiresIn.Value : 3600;

        return new GoDutchAccessToken(
            parsed.AccessToken,
            _timeProvider.GetUtcNow().AddSeconds(expiresIn),
            parsed.Scope);
    }

    private static string BuildCacheKey(string? managerKey)
    {
        if (string.IsNullOrWhiteSpace(managerKey))
        {
            return "partner";
        }

        // Ruwe manager_key niet als dictionary-sleutel bewaren.
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(managerKey.Trim()));
        return "manager:" + Convert.ToHexString(hash);
    }

    private static string Truncate(string? value) =>
        string.IsNullOrEmpty(value) ? string.Empty : value.Length <= 500 ? value : value[..500] + "…";

    private sealed record CachedToken(GoDutchAccessToken Token, DateTimeOffset RefreshAfterUtc);

    private sealed class TokenResponse
    {
        [JsonPropertyName("access_token")] public string? AccessToken { get; set; }
        [JsonPropertyName("token_type")] public string? TokenType { get; set; }
        [JsonPropertyName("expires_in")] public int? ExpiresIn { get; set; }
        [JsonPropertyName("scope")] public string? Scope { get; set; }
    }
}
