namespace LoanServicing.PaymentsDomain.Model;

/// <summary>ISO 4217 currency, with the default fraction digits of the JDK 21 currency table.</summary>
public sealed class Currency : IEquatable<Currency>
{
    private static readonly string[] ZeroDigits =
        "ADP BEF BIF BYB BYR CLP DJF ESP GNF GRD ISK ITL JPY KMF KRW LUF MGF PYG PTE ROL RWF TPE TRL UGX UYI VND VUV XAF XOF XPF".Split(' ');

    private static readonly string[] ThreeDigits = "BHD IQD JOD KWD LYD OMR TND".Split(' ');

    private static readonly string[] Undefined = "XAG XAU XBA XBB XBC XBD XDR XFO XFU XPD XPT XSU XTS XUA XXX".Split(' ');

    private static readonly string[] TwoDigits = (
        "AED AFA AFN ALL AMD ANG AOA ARS ATS AUD AWG AZM AZN BAM BBD BDT BGL BGN BMD BND BOB BOV BRL BSD BTN BWP BYN BZD "
        + "CAD CDF CHE CHF CHW CNY COP COU CRC CSD CUC CUP CVE CYP CZK DEM DKK DOP DZD EEK EGP ERN ETB EUR FIM FJD FKP FRF "
        + "GBP GEL GHC GHS GIP GMD GTQ GWP GYD HKD HNL HRK HTG HUF IDR IEP ILS INR IRR JMD KES KGS KHR KPW KYD KZT LAK LBP "
        + "LKR LRD LSL LTL LVL MAD MDL MGA MKD MMK MNT MOP MRO MRU MTL MUR MVR MWK MXN MXV MYR MZM MZN NAD NGN NIO NLG NOK "
        + "NPR NZD PAB PEN PGK PHP PKR PLN PLZ QAR RON RSD RUB SAR SBD SCR SDD SDG SEK SGD SHP SIT SKK SLE SLL SOS SRD SRG "
        + "SSP STD STN SVC SYP SZL THB TJS TMM TMT TOP TRY TTD TWD TZS UAH USD USN UYU UYW UZS VED VEF VES WST XCD YER YUM "
        + "ZAR ZMK ZMW ZWD ZWL ZWN ZWR").Split(' ');

    private static readonly Dictionary<string, Currency> Instances = Build();

    private Currency(string code, int defaultFractionDigits)
    {
        CurrencyCode = code;
        DefaultFractionDigits = defaultFractionDigits;
    }

    public string CurrencyCode { get; }

    /// <summary>Default number of fraction digits; -1 when the currency has none defined (like java.util.Currency).</summary>
    public int DefaultFractionDigits { get; }

    public static Currency GetInstance(string currencyCode)
    {
        ArgumentNullException.ThrowIfNull(currencyCode);
        return Instances.TryGetValue(currencyCode, out Currency? currency) ? currency : throw new ArgumentException();
    }

    public bool Equals(Currency? other) => other is not null && CurrencyCode == other.CurrencyCode;

    public override bool Equals(object? obj) => Equals(obj as Currency);

    public override int GetHashCode() => CurrencyCode.GetHashCode(StringComparison.Ordinal);

    public override string ToString() => CurrencyCode;

    private static Dictionary<string, Currency> Build()
    {
        var map = new Dictionary<string, Currency>(StringComparer.Ordinal);
        foreach (string code in TwoDigits)
        {
            map[code] = new Currency(code, 2);
        }

        foreach (string code in ZeroDigits)
        {
            map[code] = new Currency(code, 0);
        }

        foreach (string code in ThreeDigits)
        {
            map[code] = new Currency(code, 3);
        }

        foreach (string code in Undefined)
        {
            map[code] = new Currency(code, -1);
        }

        map["CLF"] = new Currency("CLF", 4);
        return map;
    }
}
