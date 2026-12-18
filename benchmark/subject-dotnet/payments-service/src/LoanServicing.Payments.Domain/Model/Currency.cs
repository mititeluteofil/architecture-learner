using System.Collections.Frozen;

namespace LoanServicing.Payments.Domain.Model;

/// <summary>ISO 4217 currency; the .NET BCL has no equivalent of java.util.Currency. Fraction digits follow JDK 21.</summary>
public sealed record Currency
{
    private static readonly FrozenDictionary<string, int> FractionDigitsByCode = Build();

    private Currency(string code, int defaultFractionDigits)
    {
        Code = code;
        DefaultFractionDigits = defaultFractionDigits;
    }

    public string Code { get; }

    /// <summary>Number of decimals, or -1 for pseudo-currencies (metals, funds codes).</summary>
    public int DefaultFractionDigits { get; }

    public static Currency GetInstance(string code)
    {
        ArgumentNullException.ThrowIfNull(code);
        if (!FractionDigitsByCode.TryGetValue(code, out var digits))
        {
            throw new ArgumentException($"Unknown ISO 4217 currency code: {code}", nameof(code));
        }

        return new Currency(code, digits);
    }

    public override string ToString() => Code;

    private static FrozenDictionary<string, int> Build()
    {
        var table = new Dictionary<string, int>();
        Add(table, 2,
            "AED AFN ALL AMD ANG AOA ARS AUD AWG AZN BAM BBD BDT BGN BMD BND BOB BRL BSD BTN BWP BYN BZD CAD CDF CHF CNY COP CRC "
            + "CUP CVE CZK DKK DOP DZD EGP ERN ETB EUR FJD FKP GBP GEL GHS GIP GMD GTQ GYD HKD HNL HTG HUF IDR ILS INR IRR JMD KES "
            + "KGS KHR KPW KYD KZT LAK LBP LKR LRD LSL MAD MDL MGA MKD MMK MNT MOP MRU MUR MVR MWK MXN MXV MYR MZN NAD NGN NIO NOK "
            + "NPR NZD PAB PEN PGK PHP PKR PLN QAR RON RSD RUB SAR SBD SCR SDG SEK SGD SHP SLE SLL SOS SRD SSP STN SVC SYP SZL THB "
            + "TJS TMT TOP TRY TTD TWD TZS UAH USD USN UZS VED VES WST XCD YER ZAR ZMW ZWL CHE CHW COU BOV");
        Add(table, 0, "BIF CLP DJF GNF ISK JPY KMF KRW PYG RWF UGX UYI VND VUV XAF XOF XPF");
        Add(table, 3, "BHD IQD JOD KWD LYD OMR TND");
        Add(table, 4, "CLF UYW");
        Add(table, -1, "XAG XAU XBA XBB XBC XBD XDR XPD XPT XSU XTS XUA XXX");
        return table.ToFrozenDictionary();
    }

    private static void Add(Dictionary<string, int> table, int digits, string codes)
    {
        foreach (var code in codes.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            table[code] = digits;
        }
    }
}
