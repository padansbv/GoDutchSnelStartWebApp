using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using GoDutchSnelStartWebApp.Application.Abstractions.Repositories;
using GoDutchSnelStartWebApp.Application.Abstractions.Repositories.Billing;
using GoDutchSnelStartWebApp.Application.Abstractions.Security;
using GoDutchSnelStartWebApp.Application.Billing;
using GoDutchSnelStartWebApp.Application.Billing.Dtos;
using GoDutchSnelStartWebApp.Application.Billing.Interfaces;
using GoDutchSnelStartWebApp.Application.Configuration;
using GoDutchSnelStartWebApp.Domain.Entities;
using GoDutchSnelStartWebApp.Domain.Entities.Billing;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GoDutchSnelStartWebApp.Infrastructure.ExternalServices.SnelStart;

public sealed class SnelStartBillingClient : ISnelStartBillingClient
{
    private readonly HttpClient _httpClient;
    private readonly ISnelStartBillingConnectionRepository _connectionRepository;
    private readonly ISubscriptionPlanRepository _subscriptionPlanRepository;
    private readonly ITenantRepository _tenantRepository;
    private readonly ISecretEncryptionService _secretEncryptionService;
    private readonly SnelStartGlobalOptions _snelStartGlobal;
    private readonly ILogger<SnelStartBillingClient> _logger;

    public SnelStartBillingClient(
        HttpClient httpClient,
        ISnelStartBillingConnectionRepository connectionRepository,
        ISubscriptionPlanRepository subscriptionPlanRepository,
        ITenantRepository tenantRepository,
        ISecretEncryptionService secretEncryptionService,
        IOptions<SnelStartGlobalOptions> snelStartGlobalOptions,
        ILogger<SnelStartBillingClient> logger)
    {
        _httpClient = httpClient;
        _connectionRepository = connectionRepository;
        _subscriptionPlanRepository = subscriptionPlanRepository;
        _tenantRepository = tenantRepository;
        _secretEncryptionService = secretEncryptionService;
        _snelStartGlobal = snelStartGlobalOptions.Value;
        _logger = logger;
    }

    public async Task<IReadOnlyList<SnelStartOmzetgroepLookupDto>> GetArtikelOmzetgroepenAsync(
        CancellationToken cancellationToken = default)
    {
        var (baseUrl, accessToken, subscriptionKey) = await PrepareCallAsync(cancellationToken);

        var items = await GetItemsAsync($"{baseUrl}/artikelomzetgroepen", accessToken, subscriptionKey, cancellationToken);

        return items
            .Select(item => new SnelStartOmzetgroepLookupDto
            {
                Id = TryGetGuid(item, "id") ?? Guid.Empty,
                Omschrijving = TryGetString(item, "omschrijving")
            })
            .Where(x => x.Id != Guid.Empty)
            .OrderBy(x => x.Omschrijving)
            .ToList();
    }

    public async Task<IReadOnlyList<SnelStartVerkoopOrderSjabloonLookupDto>> GetVerkoopOrderSjablonenAsync(
        CancellationToken cancellationToken = default)
    {
        var (baseUrl, accessToken, subscriptionKey) = await PrepareCallAsync(cancellationToken);

        var items = await GetItemsAsync($"{baseUrl}/verkoopordersjablonen", accessToken, subscriptionKey, cancellationToken);

        return items
            .Select(item => new SnelStartVerkoopOrderSjabloonLookupDto
            {
                Id = TryGetGuid(item, "id") ?? Guid.Empty,
                Omschrijving = TryGetString(item, "omschrijving")
            })
            .Where(x => x.Id != Guid.Empty)
            .OrderBy(x => x.Omschrijving)
            .ToList();
    }

    public async Task<Guid> EnsureArtikelAsync(SubscriptionPlan plan, CancellationToken cancellationToken = default)
    {
        if (plan.SnelStartArtikelId.HasValue)
        {
            return plan.SnelStartArtikelId.Value;
        }

        if (plan.SnelStartArtikelOmzetgroepId is null)
        {
            throw new InvalidOperationException("Kies eerst een artikelomzetgroep voor dit abonnement.");
        }

        var (baseUrl, accessToken, subscriptionKey) = await PrepareCallAsync(cancellationToken);

        // SnelStart staat alleen een numerieke artikelcode toe (ART-0003 "Artikelcode is geen
        // nummer" bij een tekstwaarde zoals de abonnementsnaam), dus die kan niet de plan-naam zijn.
        var artikelcode = await GetNextArtikelcodeAsync(baseUrl, accessToken, subscriptionKey, cancellationToken);

        var payload = new
        {
            artikelcode,
            omschrijving = plan.Name,
            artikelOmzetgroep = new { id = plan.SnelStartArtikelOmzetgroepId.Value },
            verkoopprijs = plan.Price
        };

        var created = await PostAsync($"{baseUrl}/artikelen", accessToken, subscriptionKey, payload, cancellationToken);
        var artikelId = TryGetGuid(created, "id") ?? throw new SnelStartBillingException("SnelStart gaf geen artikel-id terug na aanmaken.");

        await _subscriptionPlanRepository.SetSnelStartArtikelIdAsync(plan.Id, artikelId, cancellationToken);

        _logger.LogInformation("SnelStart artikel aangemaakt voor abonnement {PlanId}: {ArtikelId}.", plan.Id, artikelId);

        return artikelId;
    }

    public async Task<Guid> EnsureRelatieAsync(Tenant tenant, CancellationToken cancellationToken = default)
    {
        if (tenant.SnelStartRelatieId.HasValue)
        {
            return tenant.SnelStartRelatieId.Value;
        }

        var (baseUrl, accessToken, subscriptionKey) = await PrepareCallAsync(cancellationToken);

        var payload = new
        {
            relatiesoort = new[] { "Klant" },
            naam = string.IsNullOrWhiteSpace(tenant.CompanyName) ? tenant.Name : tenant.CompanyName,
            vestigingsAdres = new
            {
                straat = tenant.Address,
                postcode = tenant.PostalCode,
                plaats = tenant.City
            },
            email = tenant.Email,
            telefoon = tenant.Phone,
            kvkNummer = tenant.KvkNumber
        };

        var created = await PostAsync($"{baseUrl}/relaties", accessToken, subscriptionKey, payload, cancellationToken);
        var relatieId = TryGetGuid(created, "id") ?? throw new SnelStartBillingException("SnelStart gaf geen relatie-id terug na aanmaken.");

        await _tenantRepository.SetSnelStartRelatieIdAsync(tenant.Id, relatieId, cancellationToken);

        _logger.LogInformation("SnelStart relatie aangemaakt voor tenant {TenantId}: {RelatieId}.", tenant.Id, relatieId);

        return relatieId;
    }

    public async Task<SnelStartInvoiceResult> CreateInvoiceAsync(
        Guid relatieId,
        Guid artikelId,
        decimal prijs,
        string omschrijving,
        Guid verkoopOrderSjabloonId,
        CancellationToken cancellationToken = default)
    {
        var (baseUrl, accessToken, subscriptionKey) = await PrepareCallAsync(cancellationToken);

        var orderPayload = new
        {
            relatie = new { id = relatieId },
            verkoopordersjabloon = new { id = verkoopOrderSjabloonId },
            omschrijving,
            regels = new[]
            {
                new
                {
                    artikel = new { id = artikelId },
                    omschrijving,
                    stuksprijs = prijs,
                    aantal = 1
                }
            }
        };

        var createdOrder = await PostAsync($"{baseUrl}/verkooporders", accessToken, subscriptionKey, orderPayload, cancellationToken);
        var verkoopOrderId = TryGetGuid(createdOrder, "id")
            ?? throw new SnelStartBillingException("SnelStart gaf geen verkooporder-id terug na aanmaken.");

        _logger.LogInformation("SnelStart verkooporder aangemaakt: {VerkoopOrderId}.", verkoopOrderId);

        var statusPayload = new { id = verkoopOrderId, procesStatus = "Factuur" };

        using var statusRequest = new HttpRequestMessage(
            HttpMethod.Put,
            $"{baseUrl}/verkooporders/{verkoopOrderId}/ProcesStatus")
        {
            Content = new StringContent(JsonSerializer.Serialize(statusPayload), Encoding.UTF8, "application/json")
        };
        statusRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        statusRequest.Headers.Add("Ocp-Apim-Subscription-Key", subscriptionKey);

        using var statusResponse = await _httpClient.SendAsync(statusRequest, cancellationToken);
        var statusBody = await statusResponse.Content.ReadAsStringAsync(cancellationToken);

        if (!statusResponse.IsSuccessStatusCode)
        {
            _logger.LogWarning(
                "SnelStart verkooporder omzetten naar factuur mislukt. VerkoopOrderId: {VerkoopOrderId}, StatusCode: {StatusCode}, Response: {Response}.",
                verkoopOrderId,
                (int)statusResponse.StatusCode,
                Truncate(statusBody));

            throw new SnelStartBillingException(
                $"SnelStart verkooporder omzetten naar factuur mislukt met HTTP {(int)statusResponse.StatusCode}. Response: {Truncate(statusBody)}",
                (int)statusResponse.StatusCode);
        }

        Guid? verkoopFactuurId = null;

        if (!string.IsNullOrWhiteSpace(statusBody))
        {
            using var statusDoc = JsonDocument.Parse(statusBody);
            if (statusDoc.RootElement.TryGetProperty("verkoopfactuur", out var factuurElement))
            {
                verkoopFactuurId = TryGetGuid(factuurElement, "id");
            }
        }

        if (verkoopFactuurId is null)
        {
            // De PUT-response bevat niet altijd de gekoppelde factuur; de order opnieuw ophalen.
            using var orderRequest = new HttpRequestMessage(HttpMethod.Get, $"{baseUrl}/verkooporders/{verkoopOrderId}");
            orderRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
            orderRequest.Headers.Add("Ocp-Apim-Subscription-Key", subscriptionKey);

            using var orderResponse = await _httpClient.SendAsync(orderRequest, cancellationToken);

            if (orderResponse.IsSuccessStatusCode)
            {
                var orderBody = await orderResponse.Content.ReadAsStringAsync(cancellationToken);
                using var orderDoc = JsonDocument.Parse(orderBody);

                if (orderDoc.RootElement.TryGetProperty("verkoopfactuur", out var factuurElement))
                {
                    verkoopFactuurId = TryGetGuid(factuurElement, "id");
                }
            }
        }

        _logger.LogInformation(
            "SnelStart verkooporder {VerkoopOrderId} omgezet naar factuur {VerkoopFactuurId}.",
            verkoopOrderId,
            verkoopFactuurId);

        return new SnelStartInvoiceResult
        {
            VerkoopOrderId = verkoopOrderId,
            VerkoopFactuurId = verkoopFactuurId
        };
    }

    private async Task<(string BaseUrl, string AccessToken, string SubscriptionKey)> PrepareCallAsync(
        CancellationToken cancellationToken)
    {
        var connection = await _connectionRepository.GetAsync(cancellationToken);

        if (connection is null || !connection.IsActive)
        {
            throw new InvalidOperationException("SnelStart billing-koppeling is niet ingesteld of niet actief.");
        }

        if (string.IsNullOrWhiteSpace(connection.ClientKeyEncrypted))
        {
            throw new InvalidOperationException("SnelStart billing client key ontbreekt.");
        }

        var clientKey = _secretEncryptionService.Decrypt(connection.ClientKeyEncrypted);

        if (string.IsNullOrWhiteSpace(clientKey))
        {
            throw new InvalidOperationException("SnelStart billing client key kon niet worden ontsleuteld.");
        }

        var subscriptionKey = _snelStartGlobal.RequireSubscriptionKey();
        var accessToken = await GetAccessTokenAsync(connection.AuthUrl, clientKey, cancellationToken);
        var baseUrl = NormalizeApiBaseUrl(connection.ApiBaseUrl);

        return (baseUrl, accessToken, subscriptionKey);
    }

    private async Task<List<JsonElement>> GetItemsAsync(
        string endpoint,
        string accessToken,
        string subscriptionKey,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, endpoint);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        request.Headers.Add("Ocp-Apim-Subscription-Key", subscriptionKey);

        using var response = await _httpClient.SendAsync(request, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            _logger.LogWarning(
                "SnelStart billing-lookup mislukt. Endpoint: {Endpoint}, StatusCode: {StatusCode}, Response: {Response}.",
                endpoint,
                (int)response.StatusCode,
                Truncate(body));

            throw new SnelStartBillingException(
                $"SnelStart lookup mislukt met HTTP {(int)response.StatusCode}.",
                (int)response.StatusCode);
        }

        using var doc = JsonDocument.Parse(body);
        var items = GetItemsArray(doc.RootElement);

        if (items is null)
        {
            return [];
        }

        // Kopiëren (Clone): de JsonDocument wordt na deze methode gedisposed.
        return items.Value.EnumerateArray().Select(x => x.Clone()).ToList();
    }

    private async Task<JsonElement> PostAsync(
        string endpoint,
        string accessToken,
        string subscriptionKey,
        object payload,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, endpoint)
        {
            Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        request.Headers.Add("Ocp-Apim-Subscription-Key", subscriptionKey);

        using var response = await _httpClient.SendAsync(request, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            _logger.LogWarning(
                "SnelStart billing-aanroep mislukt. Endpoint: {Endpoint}, StatusCode: {StatusCode}, Response: {Response}.",
                endpoint,
                (int)response.StatusCode,
                Truncate(body));

            throw new SnelStartBillingException(
                $"SnelStart aanroep mislukt met HTTP {(int)response.StatusCode}. Response: {Truncate(body)}",
                (int)response.StatusCode);
        }

        using var doc = JsonDocument.Parse(body);
        return doc.RootElement.Clone();
    }

    private async Task<string> GetAccessTokenAsync(string authUrl, string clientKey, CancellationToken cancellationToken)
    {
        using var tokenRequest = new HttpRequestMessage(HttpMethod.Post, authUrl)
        {
            Content = new StringContent(
                $"grant_type=clientkey&clientkey={Uri.EscapeDataString(clientKey.Trim())}",
                Encoding.UTF8,
                "application/x-www-form-urlencoded")
        };

        using var tokenResponse = await _httpClient.SendAsync(tokenRequest, cancellationToken);
        var tokenBody = await tokenResponse.Content.ReadAsStringAsync(cancellationToken);

        if (!tokenResponse.IsSuccessStatusCode)
        {
            throw new SnelStartBillingException(
                $"SnelStart token-aanvraag mislukt met HTTP {(int)tokenResponse.StatusCode}.",
                (int)tokenResponse.StatusCode);
        }

        using var tokenDoc = JsonDocument.Parse(tokenBody);

        if (!tokenDoc.RootElement.TryGetProperty("access_token", out var accessTokenElement))
        {
            throw new SnelStartBillingException("SnelStart token-response bevat geen access_token.");
        }

        var accessToken = accessTokenElement.GetString();

        if (string.IsNullOrWhiteSpace(accessToken))
        {
            throw new SnelStartBillingException("SnelStart gaf een lege access_token terug.");
        }

        return accessToken;
    }

    private async Task<string> GetNextArtikelcodeAsync(
        string baseUrl,
        string accessToken,
        string subscriptionKey,
        CancellationToken cancellationToken)
    {
        var items = await GetItemsAsync($"{baseUrl}/artikelen?$top=500", accessToken, subscriptionKey, cancellationToken);

        var highestExistingCode = items
            .Select(item => TryGetString(item, "artikelcode"))
            .Select(code => int.TryParse(code, out var number) ? number : (int?)null)
            .Where(number => number.HasValue)
            .Select(number => number!.Value)
            .DefaultIfEmpty(100)
            .Max();

        return (highestExistingCode + 1).ToString();
    }

    private static string NormalizeApiBaseUrl(string value)
    {
        var baseUrl = value.Trim().TrimEnd('/');

        return baseUrl.EndsWith("/v2", StringComparison.OrdinalIgnoreCase)
            ? baseUrl
            : baseUrl + "/v2";
    }

    private static JsonElement? GetItemsArray(JsonElement root)
    {
        if (root.ValueKind == JsonValueKind.Array)
        {
            return root;
        }

        if (root.ValueKind == JsonValueKind.Object &&
            root.TryGetProperty("value", out var value) &&
            value.ValueKind == JsonValueKind.Array)
        {
            return value;
        }

        return null;
    }

    private static string? TryGetString(JsonElement element, string propertyName)
    {
        if (!element.TryGetProperty(propertyName, out var property))
        {
            return null;
        }

        return property.ValueKind == JsonValueKind.String
            ? property.GetString()
            : property.ToString();
    }

    private static Guid? TryGetGuid(JsonElement element, string propertyName)
    {
        var raw = TryGetString(element, propertyName);

        return Guid.TryParse(raw, out var guid) ? guid : null;
    }

    private static string Truncate(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        return value.Length <= 500 ? value : value[..500] + "...";
    }
}
