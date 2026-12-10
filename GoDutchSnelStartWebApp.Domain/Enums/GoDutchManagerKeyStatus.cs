namespace GoDutchSnelStartWebApp.Domain.Enums;

public enum GoDutchManagerKeyStatus
{
    /// <summary>Key bruikbaar; wordt dagelijks vernieuwd zodra GoDutch dat toestaat.</summary>
    Active,

    /// <summary>GoDutch gaf 404 bij vernieuwen: key ongeldig of verlopen — opnieuw koppelen nodig.</summary>
    Expired
}
