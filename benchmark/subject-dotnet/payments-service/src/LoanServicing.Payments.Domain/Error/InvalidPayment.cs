namespace LoanServicing.Payments.Domain.Error;

/// <summary>The payment cannot be accepted: non-positive amount, too many decimals, a blank key.</summary>
public sealed class InvalidPayment(string message) : DomainException("invalid-payment", message);
