using System.Runtime.ExceptionServices;
using LoanServicing.LoanService.Application.Port.In;
using LoanServicing.LoanService.Application.Port.Out;
using LoanServicing.LoanService.Domain.Error;
using LoanServicing.LoanService.Domain.Model;

namespace LoanServicing.LoanService.Application.Service;

/// <summary>
/// Applies a payment. On a currency mismatch it fetches a rate, converts and retries once (ADR-0001);
/// with no rate it rethrows the original error and saves nothing. The payment's date comes from the command.
/// </summary>
public sealed class ApplyPaymentService : IApplyPayment
{
    private readonly ILoanRepository _repository;
    private readonly ILoanEventPublisher _publisher;
    private readonly IExchangeRates _exchangeRates;

    public ApplyPaymentService(ILoanRepository repository, ILoanEventPublisher publisher, IExchangeRates exchangeRates)
    {
        ArgumentNullException.ThrowIfNull(repository);
        ArgumentNullException.ThrowIfNull(publisher);
        ArgumentNullException.ThrowIfNull(exchangeRates);
        _repository = repository;
        _publisher = publisher;
        _exchangeRates = exchangeRates;
    }

    public PaymentApplication Handle(IApplyPayment.Command command)
    {
        var loan = _repository.FindById(command.LoanId) ?? throw new LoanNotFound(command.LoanId.Value);
        PaymentApplication result;
        try
        {
            result = loan.ApplyPayment(command.PaymentId, command.Amount, command.On);
        }
        catch (CurrencyMismatch mismatch)
        {
            var converted = Convert(command.Amount, mismatch);
            result = loan.ApplyPayment(command.PaymentId, converted, command.On);
        }

        _repository.Save(loan);
        _publisher.Publish(loan.PullEvents());
        return result;
    }

    private Money Convert(Money amount, CurrencyMismatch mismatch)
    {
        var target = mismatch.Expected;
        var rate = _exchangeRates.Rate(amount.Currency, target);
        if (rate is null)
        {
            ExceptionDispatchInfo.Throw(mismatch);
        }

        var converted = decimal.Round(amount.Amount * rate.Value, target.DefaultFractionDigits, MidpointRounding.ToEven);
        return new Money(converted, target);
    }
}
