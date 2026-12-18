using System.ComponentModel.DataAnnotations;
using System.Text.RegularExpressions;

namespace LoanServicing.PaymentsAdapterWeb;

/// <summary>
/// The <c>pattern</c> of the OpenAPI schema, with the meaning of Java's <c>@Pattern</c>: the whole value must match,
/// and an empty string is checked like any other value. (<c>RegularExpression</c> accepts the empty string and, with
/// <c>$</c>, a value that ends in a line feed.) Only a null value is left to <c>[Required]</c>.
/// </summary>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Parameter)]
public sealed class ContractPatternAttribute : ValidationAttribute
{
    private readonly Regex _pattern;

    public ContractPatternAttribute(string pattern) : base("{0} does not match the pattern of the contract")
    {
        _pattern = new Regex(pattern, RegexOptions.CultureInvariant);
    }

    public override bool IsValid(object? value)
    {
        if (value is null)
        {
            return true;
        }

        string text = (string)value;
        Match match = _pattern.Match(text);
        return match.Success && match.Index == 0 && match.Length == text.Length;
    }
}
