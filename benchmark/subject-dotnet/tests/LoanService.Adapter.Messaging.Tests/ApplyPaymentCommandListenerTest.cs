using System.Text.Json.Nodes;
using FluentAssertions;
using LoanServicing.LoanService.Application.Port.In;
using LoanServicing.LoanService.Domain.Error;
using LoanServicing.LoanService.Domain.Model;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace LoanServicing.LoanService.Adapter.Messaging.Tests;

/// <summary>ADR-0023 / ADR-0024: a command is applied once, answered through the outbox, and a bad one never loops.</summary>
public class ApplyPaymentCommandListenerTest
{
    private static readonly Currency Eur = Currency.Of("EUR");
    private static readonly Guid Loan = Guid.Parse("0190a1b2-0000-7000-8000-0000000000c1");
    private static readonly Guid Command = Guid.Parse("0190a1b2-0000-7000-8000-0000000000e1");

    private sealed record Reply(Guid LoanId, string Type, JsonNode Data);

    private readonly IApplyPayment _applyPayment = Substitute.For<IApplyPayment>();
    private readonly HashSet<Guid> _inbox = [];
    private readonly List<Reply> _replies = [];
    private readonly ApplyPaymentCommandListener _listener;

    public ApplyPaymentCommandListenerTest()
    {
        var inbox = Substitute.For<IInbox>();
        inbox.FirstDelivery(Arg.Any<Guid>()).Returns(call => _inbox.Add(call.Arg<Guid>()));
        var replies = Substitute.For<IReplyOutbox>();
        replies.When(r => r.Append(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<string>()))
            .Do(call => _replies.Add(new Reply(call.ArgAt<Guid>(0), call.ArgAt<string>(1), JsonNode.Parse(call.ArgAt<string>(2))!)));
        _listener = new ApplyPaymentCommandListener(
            _applyPayment, inbox, replies, new RollbackingTransaction(this), NullLogger<ApplyPaymentCommandListener>.Instance);
    }

    /// <summary>What a database transaction does to the inbox and the outbox when the work fails: it takes both back.</summary>
    private sealed class RollbackingTransaction(ApplyPaymentCommandListenerTest test) : ITransactionOperations
    {
        public T Execute<T>(Func<T> action)
        {
            var inboxBefore = new HashSet<Guid>(test._inbox);
            var repliesBefore = test._replies.Count;
            try
            {
                return action();
            }
            catch
            {
                test._inbox.IntersectWith(inboxBefore);
                test._replies.RemoveRange(repliesBefore, test._replies.Count - repliesBefore);
                throw;
            }
        }
    }

    private static Money EurOf(string amount) => new(decimal.Parse(amount, System.Globalization.CultureInfo.InvariantCulture), Eur);

    private static string Envelope(Guid commandId, Guid loan, string amount) =>
        $$$"""
        {"id":"{{{Guid.NewGuid()}}}","type":"loan.ApplyPaymentToLoan.v1","source":"/payments-service","subject":"{{{loan}}}",
         "time":"2026-03-01T10:00:00Z","data":{"commandId":"{{{commandId}}}","sagaId":"{{{Guid.NewGuid()}}}","paymentId":"{{{Guid.NewGuid()}}}","loanId":"{{{loan}}}",
         "amount":{"amount":"{{{amount}}}","currency":"EUR"},"receivedOn":"2026-03-01"}}
        """;

    private void Applies(string applied, string excess) =>
        _applyPayment.Handle(Arg.Any<IApplyPayment.Command>()).Returns(call =>
            new PaymentApplication(call.Arg<IApplyPayment.Command>().PaymentId, EurOf(applied), EurOf(excess), []));

    [Fact]
    public void an_applied_payment_is_answered_with_the_applied_and_excess_amounts()
    {
        Applies("80.00", "20.00");

        _listener.OnMessage(Envelope(Command, Loan, "100.00"));

        var command = (IApplyPayment.Command)_applyPayment.ReceivedCalls().Single().GetArguments()[0]!;
        command.LoanId.Value.Should().Be(Loan);
        command.Amount.Should().Be(EurOf("100.00"));
        var reply = _replies.Should().ContainSingle().Subject;
        reply.LoanId.Should().Be(Loan);
        reply.Type.Should().Be("loan.PaymentAppliedToLoan.v1");
        reply.Data["commandId"]!.GetValue<string>().Should().Be(Command.ToString());
        reply.Data["applied"]!["amount"]!.GetValue<string>().Should().Be("80.00");
        reply.Data["excess"]!["amount"]!.GetValue<string>().Should().Be("20.00");
        reply.Data.AsObject().Select(p => p.Key)
            .Should().Equal("commandId", "sagaId", "paymentId", "loanId", "applied", "excess");
    }

    [Fact]
    public void a_redelivered_command_is_applied_and_answered_only_once()
    {
        Applies("100.00", "0.00");
        var message = Envelope(Command, Loan, "100.00");

        _listener.OnMessage(message);
        _listener.OnMessage(message);

        _applyPayment.ReceivedCalls().Should().HaveCount(1);
        _replies.Should().HaveCount(1);
    }

    [Fact]
    public void a_resend_is_the_same_command_id_in_a_new_envelope_and_still_only_once()
    {
        Applies("100.00", "0.00");

        _listener.OnMessage(Envelope(Command, Loan, "100.00"));
        _listener.OnMessage(Envelope(Command, Loan, "100.00"));

        _applyPayment.ReceivedCalls().Should().HaveCount(1);
    }

    public static TheoryData<DomainException, string> Refusals => new()
    {
        { new LoanNotFound(Loan), "NOT_FOUND" },
        { new CurrencyMismatch(Eur, Currency.Of("USD")), "CURRENCY_MISMATCH" },
        { new IllegalTransition("CLOSED", "PAYMENT"), "LOAN_CLOSED" },
    };

    [Theory]
    [MemberData(nameof(Refusals))]
    public void each_domain_refusal_becomes_a_rejection_with_its_reason(DomainException failure, string reason)
    {
        _applyPayment.Handle(Arg.Any<IApplyPayment.Command>()).Returns(_ => throw failure);

        _listener.OnMessage(Envelope(Command, Loan, "100.00"));

        var reply = _replies.Should().ContainSingle(reason).Subject;
        reply.Type.Should().Be("loan.PaymentRejectedByLoan.v1");
        reply.Data["reason"]!.GetValue<string>().Should().Be(reason);
        reply.Data["commandId"]!.GetValue<string>().Should().Be(Command.ToString());
    }

    [Fact]
    public void a_loan_id_that_is_not_a_v7_uuid_is_not_found_without_asking_the_loan()
    {
        _listener.OnMessage(Envelope(Command, Guid.Parse("00000000-0000-4000-8000-000000000001"), "100.00"));

        _applyPayment.ReceivedCalls().Should().BeEmpty();
        _replies.Should().ContainSingle().Which.Data["reason"]!.GetValue<string>().Should().Be("NOT_FOUND");
    }

    [Fact]
    public void an_amount_the_reply_cannot_describe_goes_to_the_dead_letter_topic()
    {
        _applyPayment.Handle(Arg.Any<IApplyPayment.Command>()).Returns(_ => throw new InvalidAmount("zero"));

        var act = () => _listener.OnMessage(Envelope(Command, Loan, "100.00"));

        act.Should().Throw<MalformedMessageException>();
        _replies.Should().BeEmpty();
    }

    [Fact]
    public void messages_that_are_not_commands_are_malformed()
    {
        foreach (var bad in new[]
                 {
                     "not json", "{}", "{\"data\":[]}", "{\"data\":{\"commandId\":\"nope\"}}",
                     Envelope(Command, Loan, "abc"),
                 })
        {
            var act = () => _listener.OnMessage(bad);
            act.Should().Throw<MalformedMessageException>(bad);
        }

        _applyPayment.ReceivedCalls().Should().BeEmpty();
        _replies.Should().BeEmpty();
        _inbox.Should().BeEmpty();
    }
}
