using System.Diagnostics;
using System.Globalization;
using LoanServicing.LoanService.Adapter.Web.Generated;
using LoanServicing.LoanService.Application.Port.In;
using LoanServicing.LoanService.Domain.Error;
using LoanServicing.LoanService.Domain.Model;

namespace LoanServicing.LoanService.Adapter.Web;

/// <summary>
/// Turns generated DTOs into commands and domain objects into DTOs. Generated types never go past this class.
/// Domain constructors reject bad input: <see cref="ArgumentException"/> (400) or <see cref="InvalidAmount"/> (422).
/// </summary>
public sealed class LoanDtoMapper
{
    // A decimal holds 28 digits for sure; more would be rounded silently while parsing.
    private const int MaxSignificantDigits = 28;

    public IOriginateLoan.Command ToCommand(OriginateLoanRequest request) =>
        new(new BorrowerId(request.BorrowerId),
            ToMoney(request.Principal),
            new InterestRate(request.AnnualRatePercent),
            new Term(request.TermMonths),
            request.FirstDueDate);

    /// <summary>The server generates the payment id.</summary>
    public IApplyPayment.Command ToCommand(Guid loanId, PaymentRequest request) =>
        new(ToLoanId(loanId), new PaymentId(Guid.NewGuid()), ToMoney(request.Amount), request.ReceivedOn);

    public IEvaluateDelinquency.Command ToCommand(DelinquencyRunRequest request) => new(ToLoanId(request.LoanId));

    /// <summary>Throws <see cref="ArgumentException"/> unless the id is a UUID v7 (ADR-0002).</summary>
    public LoanId ToLoanId(Guid id) => new(id);

    public Domain.Model.Money ToMoney(Generated.Money dto) => new(ParseAmount(dto.Amount), Currency.Of(dto.Currency));

    public Generated.Money ToDto(Domain.Model.Money money) =>
        new() { Amount = money.Amount.ToString(CultureInfo.InvariantCulture), Currency = money.Currency.Code };

    public LoanResponse ToResponse(Loan loan) => new()
    {
        Id = loan.Id.Value,
        BorrowerId = loan.Borrower.Value,
        Principal = ToDto(loan.Principal),
        AnnualRatePercent = loan.Rate.AnnualPercent,
        TermMonths = loan.Term.Months,
        State = ToState(loan),
        Outstanding = ToDto(loan.Outstanding),
    };

    public ScheduleResponse ToScheduleResponse(Loan loan) => new()
    {
        LoanId = loan.Id.Value,
        Installments = loan.Schedule.Installments.Select(ToResponse).ToList(),
    };

    public PaymentResponse ToResponse(PaymentApplication payment) => new()
    {
        PaymentId = payment.PaymentId.Value,
        Applied = ToDto(payment.Applied),
        Excess = ToDto(payment.Excess),
        Allocations = payment.Lines.Select(ToResponse).ToList(),
    };

    private InstallmentResponse ToResponse(Installment i) => new()
    {
        Number = i.Number,
        DueDate = i.DueDate,
        PrincipalDue = ToDto(i.PrincipalDue),
        InterestDue = ToDto(i.InterestDue),
        PrincipalPaid = ToDto(i.PrincipalPaid),
        InterestPaid = ToDto(i.InterestPaid),
        Settled = i.IsSettled,
    };

    private AllocationResponse ToResponse(InstallmentAllocation line) => new()
    {
        InstallmentNumber = line.InstallmentNumber,
        Interest = ToDto(line.Interest),
        Principal = ToDto(line.Principal),
    };

    private static LoanResponseState ToState(Loan loan) => loan.State switch
    {
        Draft => LoanResponseState.DRAFT,
        Active => LoanResponseState.ACTIVE,
        Delinquent => LoanResponseState.DELINQUENT,
        PaidInFull => LoanResponseState.PAID_IN_FULL,
        Closed => LoanResponseState.CLOSED,
        _ => throw new UnreachableException($"Unmapped loan state {loan.State}"),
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
            throw new InvalidAmount($"Amount has too many digits to be represented: {text}");
        }

        try
        {
            return decimal.Parse(text, style, CultureInfo.InvariantCulture);
        }
        catch (OverflowException)
        {
            throw new InvalidAmount($"Amount is out of range: {text}");
        }
        catch (FormatException e)
        {
            throw new ArgumentException($"Amount is not a decimal number: {text}", nameof(text), e);
        }
    }
}
