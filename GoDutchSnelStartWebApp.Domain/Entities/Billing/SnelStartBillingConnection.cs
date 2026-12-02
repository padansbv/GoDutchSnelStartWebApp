namespace GoDutchSnelStartWebApp.Domain.Entities.Billing;

/// <summary>
/// Eenmalige, systeembrede koppeling naar Padans' eigen SnelStart-administratie, gebruikt voor
/// abonnementsfacturatie. Singleton: er bestaat precies 1 rij (of geen, als nog niet ingesteld).
/// Losstaand van TenantSnelStartConnection (die gaat over de boekhouding vàn een tenant).
/// </summary>
public sealed class SnelStartBillingConnection
{
    public Guid Id { get; init; }

    public string AuthUrl { get; set; } = "https://auth.snelstart.nl/b2b/token";
    public string ApiBaseUrl { get; set; } = "https://b2bapi.snelstart.nl/v2";

    /// <summary>
    /// Vrije tekst ter herkenning; de SnelStart B2B API geeft de administratienaam niet terug.
    /// </summary>
    public string? AdministrationName { get; set; }

    public string? ClientKeyEncrypted { get; set; }

    public bool IsActive { get; set; }

    public DateTime CreatedUtc { get; init; }
    public DateTime? ModifiedUtc { get; set; }
}
