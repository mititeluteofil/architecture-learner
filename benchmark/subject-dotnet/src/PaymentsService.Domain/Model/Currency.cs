namespace LoanServicing.PaymentsService.Domain.Model;

/// <summary>
/// ISO-4217 currency with its default fraction digits (the .NET BCL has no such type).
/// Minor units follow JDK 21's <c>java.util.Currency</c>; pseudo currencies report -1.
/// Codes are case-sensitive.
/// </summary>
public sealed class Currency
{
    private static readonly Dictionary<string, Currency> Cache = Build();

    public string Code { get; }

    public int DefaultFractionDigits { get; }

    private Currency(string code, int digits)
    {
        Code = code;
        DefaultFractionDigits = digits;
    }

    public static Currency Of(string code)
    {
        ArgumentNullException.ThrowIfNull(code);
        return Cache.TryGetValue(code, out var currency)
            ? currency
            : throw new ArgumentException($"Unknown ISO-4217 currency code: {code}", nameof(code));
    }

    public override string ToString() => Code;

    private static Dictionary<string, Currency> Build()
    {
        var map = new Dictionary<string, Currency>(StringComparer.Ordinal);
        void Add(string codes, int digits)
        {
            foreach (var code in codes.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                map[code] = new Currency(code, digits);
            }
        }

        Add("BIF CLP DJF GNF ISK JPY KMF KRW PYG RWF UGX UYI VND VUV XAF XOF XPF", 0);
        Add("BHD IQD JOD KWD LYD OMR TND", 3);
        Add("CLF UYW", 4);
        Add("XAG XAU XBA XBB XBC XBD XDR XPD XPT XSU XTS XUA XXX", -1);
        Add("AED AFN ALL AMD ANG AOA ARS AUD AWG AZN BAM BBD BDT BGN BMD BND BOB BOV BRL BSD BTN BWP BYN BZD "
            + "CAD CDF CHE CHF CHW CNY COP COU CRC CUC CUP CVE CZK DKK DOP DZD EGP ERN ETB EUR FJD FKP GBP GEL "
            + "GHS GIP GMD GTQ GYD HKD HNL HRK HTG HUF IDR ILS INR IRR JMD KES KGS KHR KPW KYD KZT LAK LBP LKR "
            + "LRD LSL MAD MDL MGA MKD MMK MNT MOP MRU MUR MVR MWK MXN MXV MYR MZN NAD NGN NIO NOK NPR NZD PAB "
            + "PEN PGK PHP PKR PLN QAR RON RSD RUB SAR SBD SCR SDG SEK SGD SHP SLE SLL SOS SRD SSP STN SVC SYP "
            + "SZL THB TJS TMT TOP TRY TTD TWD TZS UAH USD USN UYU UZS VED VES WST XCD YER ZAR ZMW ZWL", 2);
        return map;
    }
}
