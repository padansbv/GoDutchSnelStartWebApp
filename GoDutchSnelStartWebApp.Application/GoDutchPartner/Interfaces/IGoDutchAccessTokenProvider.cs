namespace GoDutchSnelStartWebApp.Application.GoDutchPartner.Interfaces;

/// <summary>
/// Levert OAuth2-toegangstokens voor de GoDutch Partner-API v2 (client_credentials).
/// Zonder <c>managerKey</c> is het een token op partnerniveau (onboardings, webhooks, managers);
/// met <c>managerKey</c> een manager-scoped token (nodig voor bank-endpoints van een tenant).
/// Tokens worden gecachet tot kort voor ze verlopen.
/// </summary>
public interface IGoDutchAccessTokenProvider
{
    Task<GoDutchAccessToken> GetTokenAsync(string? managerKey, CancellationToken cancellationToken = default);

    /// <summary>Gooit een gecachet token weg, bv. na een 401 van de API.</summary>
    void Invalidate(string? managerKey);
}

public sealed record GoDutchAccessToken(string AccessToken, DateTimeOffset ExpiresAtUtc, string? Scope);
