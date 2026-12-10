using System.Net;
using System.Net.Http.Headers;
using GoDutchSnelStartWebApp.Application.Configuration;
using GoDutchSnelStartWebApp.Application.GoDutchPartner;
using GoDutchSnelStartWebApp.Application.GoDutchPartner.Dtos;
using GoDutchSnelStartWebApp.Application.GoDutchPartner.Interfaces;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GoDutchSnelStartWebApp.Infrastructure.ExternalServices.GoDutch;

public sealed class GoDutchPartnerClient : IGoDutchPartnerClient
{
    private const string PartnerMePath = "api/v2/partners/me";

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

        if (!options.HasClientCredentials)
        {
            return new GoDutchPartnerConnectionTestDto
            {
                Success = false,
                Stage = "config",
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
        catch (GoDutchAuthenticationException ex)
        {
            _logger.LogWarning(ex, "GoDutch v2 verbindingstest: token-aanvraag mislukt.");
            return new GoDutchPartnerConnectionTestDto
            {
                Success = false,
                Stage = "token",
                StatusCode = ex.StatusCode,
                Message = ex.Message
            };
        }
        catch (HttpRequestException ex)
        {
            _logger.LogWarning(ex, "GoDutch v2 verbindingstest: token-endpoint onbereikbaar.");
            return new GoDutchPartnerConnectionTestDto
            {
                Success = false,
                Stage = "token",
                Message = "Token-endpoint onbereikbaar: " + ex.Message
            };
        }

        var client = _httpClientFactory.CreateClient(GoDutchAccessTokenProvider.HttpClientName);
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(options.GetApiBaseUri(), PartnerMePath));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.AccessToken);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

        using var response = await client.SendAsync(request, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);

        if (response.StatusCode == HttpStatusCode.Unauthorized)
        {
            _tokenProvider.Invalidate(managerKey: null);
        }

        var success = response.IsSuccessStatusCode;

        _logger.LogInformation(
            "GoDutch v2 verbindingstest: partners/me gaf {StatusCode}.",
            (int)response.StatusCode);

        return new GoDutchPartnerConnectionTestDto
        {
            Success = success,
            Stage = "partners/me",
            StatusCode = (int)response.StatusCode,
            Message = success ? "Verbinding met GoDutch Partner-API v2 werkt." : body,
            TokenScope = token.Scope,
            TokenExpiresAtUtc = token.ExpiresAtUtc,
            PartnerProfileJson = success ? body : null
        };
    }
}
