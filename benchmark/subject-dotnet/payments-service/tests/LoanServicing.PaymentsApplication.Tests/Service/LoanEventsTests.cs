using FluentAssertions;
using LoanServicing.PaymentsApplication.Port.In;

namespace LoanServicing.PaymentsApplication.Tests.Service;

/// <summary>loan_view is a cache (ADR-0022): filled from events, deduped by the inbox, never a gate for a payment.</summary>
public class LoanEventsTests : UseCaseTestBase
{
    [Fact]
    public void an_originated_loan_is_cached_with_its_currency_then_follows_its_state()
    {
        LoanEvents.Handle(new IHandleLoanEvent.Command(Guid.NewGuid(), Loan, "DRAFT", Eur));
        LoanEvents.Handle(new IHandleLoanEvent.Command(Guid.NewGuid(), Loan, "ACTIVE", null));

        LoanViews.Rows[Loan].Currency.Should().Be(Eur);
        LoanViews.Rows[Loan].State.Should().Be("ACTIVE");
    }

    [Fact]
    public void a_redelivered_event_is_applied_once()
    {
        Guid id = Guid.NewGuid();
        LoanEvents.Handle(new IHandleLoanEvent.Command(id, Loan, "DRAFT", Eur));
        LoanEvents.Handle(new IHandleLoanEvent.Command(Guid.NewGuid(), Loan, "ACTIVE", null));

        LoanEvents.Handle(new IHandleLoanEvent.Command(id, Loan, "DRAFT", Eur));

        LoanViews.Rows[Loan].State.Should().Be("ACTIVE");
    }

    [Fact]
    public void a_loan_never_seen_originated_is_not_cached()
    {
        LoanEvents.Handle(new IHandleLoanEvent.Command(Guid.NewGuid(), Loan, "ACTIVE", null));

        LoanViews.Rows.Should().BeEmpty();
    }

    [Fact]
    public void a_payment_is_accepted_whatever_the_cache_says()
    {
        LoanEvents.Handle(new IHandleLoanEvent.Command(Guid.NewGuid(), Loan, "CLOSED",
            LoanServicing.PaymentsDomain.Model.Currency.GetInstance("USD")));

        IGetPayment.View view = Receive("10.00");

        view.Status.Should().Be(IGetPayment.Status.AWAITING_LOAN);
        Publisher.Messages.Should().HaveCount(1);
    }
}
