namespace GoDutchSnelStartWebApp.Application.Configuration;

/// <summary>
/// App-brede instellingen voor de GoDutch Partner-API v2 (OAuth2 client credentials).
/// Eén Padans-partneraccount voor alle tenants; per tenant wordt later een manager_key gebruikt
/// (managed integration). ClientId/ClientSecret staan alleen in appsettings.Production.json op de
/// server — nooit in source control en nooit in de database.
/// </summary>
public sealed class GoDutchGlobalOptions
{
    public const string SectionName = "GoDutchGlobal";

    public const string DefaultApiBaseUrl = "https://backend.godutch.com";

    /// <summary>Basis-URL van de Partner-API (zonder pad), bv. https://backend.godutch.com.</summary>
    public string ApiBaseUrl { get; set; } = DefaultApiBaseUrl;

    public string ClientId { get; set; } = string.Empty;

    public string ClientSecret { get; set; } = string.Empty;

    public bool HasClientCredentials =>
        !string.IsNullOrWhiteSpace(ClientId) && !string.IsNullOrWhiteSpace(ClientSecret);

    /// <summary>
    /// Geeft (ClientId, ClientSecret) getrimd terug, of gooit wanneer ze niet geconfigureerd zijn.
    /// </summary>
    public (string ClientId, string ClientSecret) RequireClientCredentials()
    {
        if (!HasClientCredentials)
        {
            throw new InvalidOperationException(
                "GoDutch v2 client credentials zijn niet geconfigureerd. Zet 'GoDutchGlobal:ClientId' en " +
                "'GoDutchGlobal:ClientSecret' in appsettings.Production.json op de server.");
        }

        return (ClientId.Trim(), ClientSecret.Trim());
    }

    /// <summary>Genormaliseerde basis-URI met afsluitende slash.</summary>
    public Uri GetApiBaseUri()
    {
        var raw = string.IsNullOrWhiteSpace(ApiBaseUrl) ? DefaultApiBaseUrl : ApiBaseUrl.Trim();
        return new Uri(raw.TrimEnd('/') + "/", UriKind.Absolute);
    }
}
