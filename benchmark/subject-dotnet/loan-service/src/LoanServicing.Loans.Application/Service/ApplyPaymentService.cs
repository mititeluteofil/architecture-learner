using LoanServicing.Loans.Application.Port.In;
using LoanServicing.Loans.Application.Port.Out;
using LoanServicing.Loans.Domain.Error;
using LoanServicing.Loans.Domain.Model;

namespace LoanServicing.Loans.Application.Service;

/// <summary>On a currency mismatch: fetch the rate, convert the payment and retry once (ADR-0001).</summary>
public sealed class ApplyPaymentService(
    ILoanRepository loans, ILoanEventPublisher publisher, IExchangeRates rates, TimeProvider clock)
    : IApplyPayment
{
    public PaymentApplication Apply(IApplyPayment.Command command)
    {
        var loan = loans.FindById(command.LoanId) ?? throw new LoanNotFound(command.LoanId.ToString());
        var today = clock.Today();
        PaymentApplication result;
        try
        {
            result = loan.ApplyPayment(command.PaymentId, command.Amount, today);
        }
        catch (CurrencyMismatch)
        {
            var converted = Convert(command.Amount, loan.Principal.Currency);
            result = loan.ApplyPayment(command.PaymentId, converted, today);
        }

        loans.Save(loan);
        publisher.Publish(loan.PullEvents());
        return result;
    }

    private Money Convert(Money amount, Currency target)
    {
        var scaled = amount.Times(rates.Rate(amount.Currency, target), MidpointRounding.ToEven);
        var digits = Math.Max(target.DefaultFractionDigits, 0);
        return new Money(decimal.Round(scaled.Amount, digits, MidpointRounding.ToEven), target);
    }
}
