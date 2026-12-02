namespace GoDutchSnelStartWebApp.Application.Billing;

public sealed class SnelStartBillingException : Exception
{
    public int? ExternalStatusCode { get; }

    public SnelStartBillingException(string message, int? externalStatusCode = null)
        : base(message)
    {
        ExternalStatusCode = externalStatusCode;
    }
}
