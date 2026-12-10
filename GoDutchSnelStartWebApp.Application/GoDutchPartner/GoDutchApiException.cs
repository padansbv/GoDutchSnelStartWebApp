namespace GoDutchSnelStartWebApp.Application.GoDutchPartner;

/// <summary>Een aanroep naar de GoDutch Partner-API v2 gaf een foutstatus terug.</summary>
public sealed class GoDutchApiException : Exception
{
    public int StatusCode { get; }

    public string? ResponseBody { get; }

    public GoDutchApiException(int statusCode, string message, string? responseBody = null)
        : base(message)
    {
        StatusCode = statusCode;
        ResponseBody = responseBody;
    }
}
