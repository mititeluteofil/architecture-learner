using LoanServicing.Payments.Application.View;
using LoanServicing.Payments.Domain.Model;
using LoanServicing.Payments.Domain.Saga;

namespace LoanServicing.Payments.Adapter.Web.Tests;

/// <summary>Fixed ids and views shared by the controller tests and the pact provider test.</summary>
internal static class PaymentFixtures
{
    public static readonly Guid Loan = Guid.Parse("0192f3a0-0000-7000-8000-000000000001");
    public static readonly Guid Payment = Guid.Parse("33333333-3333-4333-8333-333333333333");
    public static readonly Guid Refund = Guid.Parse("44444444-4444-4444-8444-444444444444");
    public static readonly Currency Eur = Currency.GetInstance("EUR");
    public static readonly DateTimeOffset Now = DateTimeOffset.Parse("2030-01-15T10:00:00Z");

    public static Money EurAmount(string amount) =>
        new(decimal.Parse(amount, System.Globalization.CultureInfo.InvariantCulture), Eur);

    public static Payment NewPayment() =>
        new(new PaymentId(Payment), new LoanId(Loan), EurAmount("150.00"), new DateOnly(2030, 1, 15),
            "pay-key-1", "hash", Now);

    /// <summary>Just received: the command is out and the saga waits for loan-service.</summary>
    public static PaymentView AwaitingLoan()
    {
        var payment = NewPayment();
        var saga = PaymentAllocationSaga.Begin(payment.Id, payment.LoanId, payment.Amount)
            .Handle(new SagaInput.Start(Now)).Saga;
        return new PaymentView(payment, saga, []);
    }

    /// <summary>Overpaid by 50: the loan took 100 and the excess was refunded.</summary>
    public static PaymentView CompletedWithRefund()
    {
        var payment = NewPayment();
        var begun = PaymentAllocationSaga.Begin(payment.Id, payment.LoanId, payment.Amount);
        var command = begun.CommandId;
        var saga = begun.Handle(new SagaInput.Start(Now)).Saga
            .Handle(new SagaInput.LoanApplied(command, EurAmount("100"), EurAmount("50"))).Saga
            .Handle(new SagaInput.RefundDone()).Saga;
        var refund = new Refund(new RefundId(Refund), payment.Id, new SagaId(Guid.NewGuid()), EurAmount("50"),
            RefundCause.EXCESS, RefundStatus.ISSUED, 1, null, Now, Now);
        return new PaymentView(payment, saga, [refund]);
    }
}
