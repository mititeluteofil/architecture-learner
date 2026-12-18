using LoanServicing.LoanApplication.Port.In;
using LoanServicing.LoanApplication.Port.Out;
using LoanServicing.LoanDomain.Error;
using LoanServicing.LoanDomain.Model;

namespace LoanServicing.LoanApplication.Service;

public sealed class ApplyPaymentService : IApplyPayment
{
    /// <summary>Rounding for converted payments (ADR-0004: the application layer chooses it).</summary>
    private const RoundingMode ConversionRounding = RoundingMode.HalfEven;

    private readonly ILoanRepository _repository;
    private readonly ILoanEventPublisher _publisher;
    private readonly IExchangeRates _rates;
    private readonly TimeProvider _clock;

    public ApplyPaymentService(ILoanRepository repository, ILoanEventPublisher publisher, IExchangeRates rates, TimeProvider clock)
    {
        _repository = repository;
        _publisher = publisher;
        _rates = rates;
        _clock = clock;
    }

    public PaymentApplication Execute(IApplyPayment.Command command)
    {
        Loan loan = LoanLookup.Load(_repository, command.LoanId);
        DateOnly today = _clock.Today();
        PaymentApplication result;
        try
        {
            result = loan.ApplyPayment(command.PaymentId, command.Amount, today);
        }
        catch (CurrencyMismatch)
        {
            // ADR-0001: the domain refuses, the application fetches a rate, converts and retries once.
            Money? converted = ConvertToLoanCurrency(command.Amount, loan);
            if (converted is null)
            {
                throw;
            }

            result = loan.ApplyPayment(command.PaymentId, converted, today);
        }

        _repository.Save(loan);
        _publisher.Publish(loan.PullEvents());
        return result;
    }

    private Money? ConvertToLoanCurrency(Money amount, Loan loan)
    {
        decimal? rate = _rates.Rate(amount.Currency, loan.Principal.Currency);
        return rate is null ? null : amount.ConvertTo(loan.Principal.Currency, rate.Value, ConversionRounding);
    }
}
