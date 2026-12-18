using FluentAssertions;
using LoanServicing.PaymentsService.Application.Port.In;
using LoanServicing.PaymentsService.Domain.Model;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace LoanServicing.PaymentsService.Adapter.Messaging.Tests;

/// <summary>ADR-0023 / ADR-0024: replies from loan-service become saga input; anything unreadable goes to the DLT.</summary>
public class LoanRepliesListenerTest
{
    private static readonly Guid Message = Guid.Parse("0190a1b2-0000-7000-8000-0000000000d2");
    private static readonly Guid Command = Guid.Parse("0190a1b2-0000-7000-8000-0000000000e1");
    private static readonly Guid Saga = Guid.Parse("0190a1b2-0000-7000-8000-0000000000e2");
    private static readonly Guid Payment = Guid.Parse("0190a1b2-0000-7000-8000-0000000000b1");
    private static readonly Currency Eur = Currency.Of("EUR");

    private readonly IHandleLoanReply _handler = Substitute.For<IHandleLoanReply>();
    private readonly LoanRepliesListener _listener;

    public LoanRepliesListenerTest() =>
        _listener = new LoanRepliesListener(_handler, NullLogger<LoanRepliesListener>.Instance);

    private static string Envelope(string type, string data) =>
        $$"""
        {"id":"{{Message}}","type":"{{type}}","source":"/loan-service","subject":"x","time":"2026-03-01T10:00:00Z",
         "data":{{data}}}
        """;

    private static string Ids() =>
        $"\"commandId\":\"{Command}\",\"sagaId\":\"{Saga}\",\"paymentId\":\"{Payment}\",\"loanId\":\"{Guid.NewGuid()}\"";

    private IHandleLoanReply.Reply Handled()
    {
        var call = _handler.ReceivedCalls().Single();
        call.GetArguments()[0].Should().Be(Message);
        return (IHandleLoanReply.Reply)call.GetArguments()[1]!;
    }

    [Fact]
    public void an_applied_reply_keeps_the_envelope_id_for_the_inbox_and_the_amounts_as_money()
    {
        _listener.OnMessage(Envelope("loan.PaymentAppliedToLoan.v1", "{" + Ids()
            + ",\"applied\":{\"amount\":\"80.00\",\"currency\":\"EUR\"},"
            + "\"excess\":{\"amount\":\"20.00\",\"currency\":\"EUR\"}}"));

        Handled().Should().Be(new IHandleLoanReply.Reply.Applied(
            Command, Saga, Payment, new Money(80.00m, Eur), new Money(20.00m, Eur)));
    }

    [Fact]
    public void a_rejected_reply_carries_its_reason()
    {
        _listener.OnMessage(Envelope("loan.PaymentRejectedByLoan.v1", "{" + Ids() + ",\"reason\":\"LOAN_CLOSED\"}"));

        Handled().Should().Be(new IHandleLoanReply.Reply.Rejected(Command, Saga, Payment, RejectionReason.LOAN_CLOSED));
    }

    [Fact]
    public void a_reply_of_an_unknown_type_is_ignored()
    {
        _listener.OnMessage(Envelope("loan.SomethingNew.v1", "{}"));

        _handler.DidNotReceiveWithAnyArgs().Handle(default, default!);
    }

    public static TheoryData<string> Bad => new()
    {
        "not json",
        "[]",
        "{}",
        $"{{\"id\":\"{Message}\",\"type\":\"loan.PaymentAppliedToLoan.v1\"}}",
        Envelope("loan.PaymentAppliedToLoan.v1", "{" + Ids() + "}"),
        Envelope("loan.PaymentRejectedByLoan.v1", "{" + Ids() + ",\"reason\":\"BECAUSE\"}"),
        Envelope("loan.PaymentRejectedByLoan.v1", "{" + Ids() + ",\"reason\":\"1\"}"),
        Envelope("loan.PaymentAppliedToLoan.v1", "{" + Ids()
            + ",\"applied\":{\"amount\":\"x\",\"currency\":\"EUR\"},\"excess\":{\"amount\":\"0\",\"currency\":\"EUR\"}}"),
        Envelope("loan.PaymentAppliedToLoan.v1", "{" + Ids()
            + ",\"applied\":{\"amount\":\"1.001\",\"currency\":\"EUR\"},\"excess\":{\"amount\":\"0\",\"currency\":\"EUR\"}}"),
    };

    [Theory]
    [MemberData(nameof(Bad))]
    public void what_is_not_a_reply_is_malformed_so_it_is_not_retried(string bad)
    {
        var act = () => _listener.OnMessage(bad);

        act.Should().Throw<MalformedMessageException>();
        _handler.DidNotReceiveWithAnyArgs().Handle(default, default!);
    }
}
