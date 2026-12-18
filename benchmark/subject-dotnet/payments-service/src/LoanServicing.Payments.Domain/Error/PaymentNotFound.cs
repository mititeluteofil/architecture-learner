namespace LoanServicing.Payments.Domain.Error;

/// <summary>No payment with that id.</summary>
public sealed class PaymentNotFound(string paymentId) : DomainException("payment-not-found", $"Payment not found: {paymentId}");
