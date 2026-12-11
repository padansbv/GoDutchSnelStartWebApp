namespace GoDutchSnelStartWebApp.Application.GoDutchAccounts.Dtos;

/// <summary>Resultaat van een read-only verbindingstest met de opgeslagen GoDutch v1-gegevens van een tenant.</summary>
public sealed class GoDutchConnectionTestResultDto
{
    public bool Success { get; init; }

    public int? StatusCode { get; init; }

    public string Message { get; init; } = string.Empty;

    public string? ApiBaseUrl { get; init; }

    public DateTime TestedUtc { get; init; } = DateTime.UtcNow;
}
