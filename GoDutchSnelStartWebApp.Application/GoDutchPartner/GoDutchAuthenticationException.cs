namespace GoDutchSnelStartWebApp.Application.GoDutchPartner;

/// <summary>Het ophalen van een GoDutch v2 OAuth2-token is mislukt.</summary>
public sealed class GoDutchAuthenticationException : Exception
{
    public int? StatusCode { get; }

    public GoDutchAuthenticationException(int? statusCode, string message, Exception? inner = null)
        : base(message, inner)
    {
        StatusCode = statusCode;
    }
}
