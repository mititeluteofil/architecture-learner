using System.Diagnostics;
using System.Globalization;
using LoanServicing.Loans.Application.Port.In;
using LoanServicing.Loans.Domain.Model;

namespace LoanServicing.Loans.Adapter.Web;

/// <summary>DTO to command and domain to DTO. Generated DTOs never leave this adapter (ADR-0013).</summary>
public sealed class LoanWebMapper
{
    public IOriginateLoan.Command ToCommand(Api.OriginateLoanRequest dto) =>
        new(new BorrowerId(dto.BorrowerId),
            ToMoney(dto.Principal),
            new InterestRate((decimal)dto.AnnualInterestRatePercent),
            new Term(dto.TermMonths),
            dto.FirstDueDate);

    public IApplyPayment.Command ToCommand(LoanId loanId, PaymentId paymentId, Api.ApplyPaymentRequest dto) =>
        new(loanId, paymentId, ToMoney(dto.Amount));

    public PaymentId NewPaymentId() => new(Guid.NewGuid());

    public Money ToMoney(Api.Money dto)
    {
        if (!decimal.TryParse(dto.Amount, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture, out var amount))
        {
            throw new ArgumentException($"Not a valid amount: {dto.Amount}");
        }

        return new Money(amount, Currency.GetInstance(dto.Currency));
    }

    /// <summary>Amounts are re-scaled to the currency's fraction digits: "1250.00", not "1250".</summary>
    public Api.Money ToDto(Money money)
    {
        var digits = money.Currency.DefaultFractionDigits;
        var amount = digits < 0
            ? money.Amount.ToString(CultureInfo.InvariantCulture)
            : money.Amount.ToString("F" + digits, CultureInfo.InvariantCulture);
        return new Api.Money { Amount = amount, Currency = money.Currency.Code };
    }

    public Api.Loan ToDto(Loan loan) => new()
    {
        Id = loan.Id.Value,
        BorrowerId = loan.Borrower.Value,
        Principal = ToDto(loan.Principal),
        AnnualInterestRatePercent = (double)loan.Rate.AnnualPercent,
        TermMonths = loan.Term.Months,
        State = ToDto(loan.State),
        OutstandingBalance = ToDto(loan.OutstandingBalance),
    };

    public Api.LoanSchedule ToScheduleDto(Loan loan) => new()
    {
        LoanId = loan.Id.Value,
        Installments = loan.Schedule.Installments.Select(ToDto).ToList(),
    };

    public Api.PaymentResult ToDto(PaymentApplication application) => new()
    {
        PaymentId = application.PaymentId.Value,
        Applied = ToDto(application.Applied),
        Excess = ToDto(application.Excess),
        Allocations = application.Lines.Select(ToDto).ToList(),
    };

    private Api.Installment ToDto(Installment i) => new()
    {
        Number = i.Number,
        DueDate = i.DueDate,
        PrincipalDue = ToDto(i.PrincipalDue),
        InterestDue = ToDto(i.InterestDue),
        PrincipalPaid = ToDto(i.PrincipalPaid),
        InterestPaid = ToDto(i.InterestPaid),
    };

    private Api.PaymentAllocation ToDto(InstallmentAllocation a) => new()
    {
        InstallmentNumber = a.InstallmentNumber,
        Interest = ToDto(a.Interest),
        Principal = ToDto(a.Principal),
    };

    internal static Api.LoanState ToDto(LoanState state) => state switch
    {
        LoanState.Draft => Api.LoanState.DRAFT,
        LoanState.Active => Api.LoanState.ACTIVE,
        LoanState.Delinquent => Api.LoanState.DELINQUENT,
        LoanState.PaidInFull => Api.LoanState.PAID_IN_FULL,
        LoanState.Closed => Api.LoanState.CLOSED,
        _ => throw new UnreachableException($"Unmapped loan state {state.GetType().Name}"),
    };
}
