namespace GoDutchSnelStartWebApp.Application.GoDutchPartner.Dtos;

/// <summary>Manager zoals GoDutch hem teruggeeft. <see cref="ManagerKey"/> is geheim: nooit loggen.</summary>
public sealed class GoDutchManagerDto
{
    public string ManagerKey { get; init; } = string.Empty;
    public string? Name { get; init; }
    public string? Email { get; init; }
    public string? ExternalId { get; init; }
    public bool IsActive { get; init; }
    public DateTimeOffset? CreatedAt { get; init; }
}

/// <summary>
/// Aanmaken van een manager. LET OP: de request-body van POST /managers is nog niet gezien in de docs;
/// deze velden zijn afgeleid van het manager-object (name/email/external_id).
/// </summary>
public sealed class CreateGoDutchManagerRequest
{
    public string Name { get; init; } = string.Empty;
    public string? Email { get; init; }

    /// <summary>Onze eigen referentie; wij gebruiken de TenantId.</summary>
    public string? ExternalId { get; init; }
}

public enum GoDutchManagerKeyRefreshOutcome
{
    /// <summary>Nieuwe key uitgegeven (zie <see cref="GoDutchManagerKeyRefreshResult.Manager"/>).</summary>
    Refreshed,

    /// <summary>400: key valt nog niet binnen het refresh-venster — niets te doen.</summary>
    NotYetDue,

    /// <summary>404: key ongeldig of al verlopen — opnieuw koppelen nodig.</summary>
    InvalidOrExpired
}

public sealed record GoDutchManagerKeyRefreshResult(GoDutchManagerKeyRefreshOutcome Outcome, GoDutchManagerDto? Manager);
