using FluentAssertions;
using LoanServicing.PaymentsService.Application.Port.In;
using LoanServicing.PaymentsService.Domain.Model;
using NSubstitute;

namespace LoanServicing.PaymentsService.Adapter.Messaging.Tests;

/// <summary>ADR-0022: loan events only keep the local <c>loan_view</c> up to date.</summary>
public class LoanEventsListenerTest
{
    private static readonly Guid Message = Guid.Parse("0190a1b2-0000-7000-8000-0000000000d9");
    private static readonly Guid Loan = Guid.Parse("0190a1b2-0000-7000-8000-0000000000c1");

    private readonly ITrackLoan _trackLoan = Substitute.For<ITrackLoan>();
    private readonly LoanEventsListener _listener;

    public LoanEventsListenerTest() => _listener = new LoanEventsListener(_trackLoan);

    private static string Envelope(string type, string data) => $"{{\"id\":\"{Message}\",\"type\":\"{type}\",\"data\":{data}}}";

    [Fact]
    public void origination_gives_the_draft_state_and_the_currency()
    {
        _listener.OnMessage(Envelope("loan.LoanOriginated.v1",
            $"{{\"loanId\":\"{Loan}\",\"principal\":{{\"amount\":\"1200.00\",\"currency\":\"EUR\"}}}}"));

        _trackLoan.Received(1).Handle(Message, new ITrackLoan.LoanChange(Loan, "DRAFT", Currency.Of("EUR")));
    }

    [Fact]
    public void lifecycle_events_give_the_state_they_lead_to()
    {
        _listener.OnMessage(Envelope("loan.LoanActivated.v1", $"{{\"loanId\":\"{Loan}\"}}"));
        _listener.OnMessage(Envelope("loan.LoanCured.v1", $"{{\"loanId\":\"{Loan}\"}}"));

        _trackLoan.Received(2).Handle(Message, new ITrackLoan.LoanChange(Loan, "ACTIVE", null));
    }

    [Fact]
    public void events_that_do_not_change_the_view_are_skipped()
    {
        _listener.OnMessage(Envelope("loan.PaymentApplied.v1", $"{{\"loanId\":\"{Loan}\"}}"));

        _trackLoan.DidNotReceiveWithAnyArgs().Handle(default, default!);
    }

    [Fact]
    public void what_is_unreadable_is_malformed()
    {
        var nope = () => _listener.OnMessage("nope");
        var empty = () => _listener.OnMessage("{}");
        var badId = () => _listener.OnMessage(Envelope("loan.LoanActivated.v1", "{\"loanId\":\"zzz\"}"));

        nope.Should().Throw<MalformedMessageException>();
        empty.Should().Throw<MalformedMessageException>();
        badId.Should().Throw<MalformedMessageException>();
    }
}
