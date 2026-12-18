using System.Globalization;
using LoanServicing.Payments.Application.Port.In;
using LoanServicing.Payments.Application.View;
using LoanServicing.Payments.Domain.Model;

namespace LoanServicing.Payments.Adapter.Web;

/// <summary>DTO to command and domain to DTO. Generated DTOs never leave this adapter.</summary>
public sealed class PaymentWebMapper
{
    public IReceivePayment.Command ToCommand(string idempotencyKey, Api.ReceivePaymentRequest dto) =>
        new(new LoanId(dto.LoanId), ToMoney(dto.Amount), dto.ReceivedOn, idempotencyKey);

    public Money ToMoney(Api.Money dto)
    {
        if (!decimal.TryParse(dto.Amount, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture, out var amount))
        {
            throw new ArgumentException($"Not a valid amount: {dto.Amount}");
        }

        return new Money(amount, Currency.GetInstance(dto.Currency));
    }

    /// <summary>Amounts are re-scaled to the currency's fraction digits: "150.00", not "150".</summary>
    public Api.Money ToDto(Money money)
    {
        var digits = money.Currency.DefaultFractionDigits;
        var amount = digits < 0
            ? money.Amount.ToString(CultureInfo.InvariantCulture)
            : money.Amount.ToString("F" + digits, CultureInfo.InvariantCulture);
        return new Api.Money { Amount = amount, Currency = money.Currency.Code };
    }

    public Api.Payment ToDto(PaymentView view)
    {
        var saga = view.Saga;
        return new Api.Payment
        {
            Id = view.Payment.Id.Value,
            LoanId = view.Payment.LoanId.Value,
            Amount = ToDto(view.Payment.Amount),
            ReceivedOn = view.Payment.ReceivedOn,
            Status = Enum.Parse<Api.PaymentStatus>(saga.State.Code),
            Applied = saga.Applied is null ? null : ToDto(saga.Applied),
            Excess = saga.Excess is null ? null : ToDto(saga.Excess),
            RejectionReason = saga.Rejection is { } reason ? Enum.Parse<Api.PaymentRejectionReason>(reason.ToString()) : null,
            FailureReason = saga.Failure,
            Refunds = view.Refunds.Select(ToDto).ToList(),
        };
    }

    private Api.Refund ToDto(Refund refund) => new()
    {
        Id = refund.Id.Value,
        Amount = ToDto(refund.Amount),
        Cause = Enum.Parse<Api.RefundCause>(refund.Cause.ToString()),
        Status = Enum.Parse<Api.RefundStatus>(refund.Status.ToString()),
    };
}
