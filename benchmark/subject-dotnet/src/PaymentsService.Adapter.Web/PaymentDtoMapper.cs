using System.Diagnostics;
using System.Globalization;
using LoanServicing.PaymentsService.Adapter.Web.Generated;
using LoanServicing.PaymentsService.Application.Port.In;
using LoanServicing.PaymentsService.Domain.Error;
using LoanServicing.PaymentsService.Domain.Model;
using LoanServicing.PaymentsService.Domain.Saga;

namespace LoanServicing.PaymentsService.Adapter.Web;

/// <summary>
/// Turns generated DTOs into commands and views into DTOs; generated types never go past this class. Domain
/// constructors reject bad input: <see cref="ArgumentException"/> (400) or <see cref="InvalidPayment"/> (422).
/// </summary>
public sealed class PaymentDtoMapper
{
    // A decimal holds 28 digits for sure; more would be rounded silently while parsing.
    private const int MaxSignificantDigits = 28;

    public IReceivePayment.Command ToCommand(PaymentRequest request) =>
        new(request.LoanId, ToMoney(request.Amount), request.ReceivedOn);

    public Domain.Model.Money ToMoney(Generated.Money dto) => new(ParseAmount(dto.Amount), Currency.Of(dto.Currency));

    public Generated.Money ToDto(Domain.Model.Money money) =>
        new() { Amount = money.Amount.ToString(CultureInfo.InvariantCulture), Currency = money.Currency.Code };

    public PaymentResponse ToResponse(IGetPayment.PaymentView view)
    {
        var response = new PaymentResponse
        {
            PaymentId = view.PaymentId,
            LoanId = view.LoanId,
            Amount = ToDto(view.Amount),
            ReceivedOn = view.ReceivedOn,
            Status = StatusOf(view.State),
        };
        switch (view.State)
        {
            case SagaState.Received or SagaState.AwaitingLoan:
                break;
            case SagaState.Applied applied:
                response.Applied = ToDto(applied.AppliedAmount);
                break;
            case SagaState.RefundPending pending:
                response.Applied = ToDto(pending.AppliedAmount);
                if (pending.Reason is { } pendingReason)
                {
                    response.Reason = pendingReason.ToString();
                }

                break;
            case SagaState.Completed completed:
                response.Applied = ToDto(completed.AppliedAmount);
                response.Refunded = ToDto(completed.RefundedAmount);
                break;
            case SagaState.Refunded refunded:
                response.Refunded = ToDto(refunded.RefundedAmount);
                response.Reason = refunded.Reason.ToString();
                break;
            case SagaState.Failed failed:
                response.Reason = failed.Cause;
                break;
            default:
                throw new UnreachableException($"Unmapped saga state {view.State}");
        }

        return response;
    }

    private static PaymentResponseStatus StatusOf(SagaState state) => state switch
    {
        SagaState.Received => PaymentResponseStatus.RECEIVED,
        SagaState.AwaitingLoan => PaymentResponseStatus.AWAITING_LOAN,
        SagaState.Applied => PaymentResponseStatus.APPLIED,
        SagaState.RefundPending => PaymentResponseStatus.REFUND_PENDING,
        SagaState.Completed => PaymentResponseStatus.COMPLETED,
        SagaState.Refunded => PaymentResponseStatus.REFUNDED,
        SagaState.Failed => PaymentResponseStatus.FAILED,
        _ => throw new UnreachableException($"Unmapped saga state {state}"),
    };

    /// <summary>
    /// Amounts a <c>decimal</c> cannot hold exactly (overflow, or more than 28 significant digits) are
    /// answered like any invalid amount (422); Java's BigDecimal has no such limit.
    /// </summary>
    private static decimal ParseAmount(string text)
    {
        const NumberStyles style = NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint;
        var digits = text.TrimStart('-').Replace(".", "", StringComparison.Ordinal).TrimStart('0');
        if (digits.Length > MaxSignificantDigits)
        {
            throw new InvalidPayment($"Amount has too many digits to be represented: {text}");
        }

        try
        {
            return decimal.Parse(text, style, CultureInfo.InvariantCulture);
        }
        catch (OverflowException)
        {
            throw new InvalidPayment($"Amount is out of range: {text}");
        }
        catch (FormatException e)
        {
            throw new ArgumentException($"Amount is not a decimal number: {text}", nameof(text), e);
        }
    }
}
