using System.Text.Json.Nodes;
using Confluent.Kafka;
using FluentAssertions;
using LoanServicing.Loans.Application.Port.In;
using LoanServicing.Loans.Domain.Error;
using LoanServicing.Loans.Domain.Model;
using Microsoft.Extensions.Logging.Abstractions;

namespace LoanServicing.Loans.Adapter.Messaging.Tests;

/// <summary>The command consumer without Kafka or a database: a fake transaction restores the inbox and outbox on rollback.</summary>
public sealed class LoanCommandListenerTest
{
    private static readonly Currency Eur = Currency.GetInstance("EUR");
    private static readonly DateTimeOffset Now = new(2030, 1, 15, 10, 0, 0, TimeSpan.Zero);

    private sealed record Reply(Guid AggregateId, string Type, JsonNode Data);

    private readonly HashSet<Guid> _inbox = [];
    private readonly List<Reply> _replies = [];
    private readonly List<IApplyPayment.Command> _applied = [];
    private DomainException? _failure;
    private int _transactions;
    private readonly LoanCommandListener _listener;
    private readonly Guid _messageId = Guid.NewGuid();
    private readonly LoanId _loan = LoanId.NewId();

    public LoanCommandListenerTest() =>
        _listener = new LoanCommandListener(new FakeApplyPayment(this), new FakeInbox(this), new FakeOutbox(this),
            new FakeTransaction(this), new FixedTimeProvider(Now), NullLogger<LoanCommandListener>.Instance);

    private sealed class FakeApplyPayment(LoanCommandListenerTest test) : IApplyPayment
    {
        public PaymentApplication Apply(IApplyPayment.Command command)
        {
            test._applied.Add(command);
            if (test._failure is not null)
            {
                throw test._failure;
            }

            return new PaymentApplication(command.PaymentId, command.Amount, Money.Zero(Eur), []);
        }
    }

    private sealed class FakeInbox(LoanCommandListenerTest test) : ICommandInbox
    {
        public bool FirstDelivery(Guid messageId) => test._inbox.Add(messageId);
    }

    private sealed class FakeOutbox(LoanCommandListenerTest test) : IReplyOutbox
    {
        public void Append(Guid aggregateId, string eventType, string payloadJson, string headersJson) =>
            test._replies.Add(new Reply(aggregateId, eventType, JsonNode.Parse(payloadJson)!));
    }

    private sealed class FakeTransaction(LoanCommandListenerTest test) : ITransactionRunner
    {
        public void Execute(Action work)
        {
            test._transactions++;
            var inboxBefore = test._inbox.ToHashSet();
            var repliesBefore = test._replies.ToList();
            try
            {
                work();
            }
            catch
            {
                test._inbox.Clear();
                test._inbox.UnionWith(inboxBefore);
                test._replies.Clear();
                test._replies.AddRange(repliesBefore);
                throw;
            }
        }
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;

        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }

    private ApplyPaymentToLoanMessage Command(string loanId, string amount, string currency) =>
        new(_messageId, Guid.NewGuid(), _messageId, Guid.NewGuid(), loanId, amount, currency, new DateOnly(2030, 1, 15));

    private ApplyPaymentToLoanMessage Command() => Command(_loan.ToString(), "100.00", "EUR");

    private static ConsumeResult<string, string> Record(string value) => new()
    {
        Topic = "loan.commands.v1",
        Message = new Message<string, string> { Key = "k", Value = value },
    };

    [Fact]
    public void AppliedPaymentIsRepliedToThroughTheOutboxInTheSameTransaction()
    {
        _listener.Handle(Command());

        _applied.Should().ContainSingle().Which.Amount.Should().Be(new Money(100m, Eur));
        _inbox.Should().ContainSingle().Which.Should().Be(_messageId);
        var reply = _replies.Should().ContainSingle().Subject;
        reply.Type.Should().Be("loan.PaymentAppliedToLoan.v1");
        reply.AggregateId.Should().Be(_loan.Value);
        reply.Data["applied"]!["amount"]!.GetValue<string>().Should().Be("100");
        reply.Data["excess"]!["amount"]!.GetValue<string>().Should().Be("0");
        reply.Data["commandId"]!.GetValue<string>().Should().Be(_messageId.ToString());
        reply.Data["on"]!.GetValue<string>().Should().Be("2030-01-15");
        _transactions.Should().Be(1);
    }

    [Fact]
    public void ADuplicateCommandIsASilentNoOp()
    {
        _listener.Handle(Command());
        _listener.Handle(Command());

        _applied.Should().HaveCount(1);
        _replies.Should().HaveCount(1);
    }

    [Fact]
    public void ADomainErrorRollsBackAndRecordsInboxRowAndRejectionInASecondTransaction()
    {
        _failure = new IllegalTransition("Closed", "Closed");

        _listener.Handle(Command());

        _transactions.Should().Be(2);
        _inbox.Should().ContainSingle().Which.Should().Be(_messageId);
        var reply = _replies.Should().ContainSingle().Subject;
        reply.Type.Should().Be("loan.PaymentRejectedByLoan.v1");
        reply.Data["reason"]!.GetValue<string>().Should().Be("LOAN_CLOSED");

        _listener.Handle(Command());
        _replies.Should().HaveCount(1, "the redelivered command is a duplicate now");
        _applied.Should().HaveCount(1);
    }

    [Fact]
    public void EveryDomainErrorMapsToItsReason()
    {
        (DomainException Error, string Reason)[] cases =
        [
            (new LoanNotFound("x"), "NOT_FOUND"),
            (new IllegalTransition("Closed", "Closed"), "LOAN_CLOSED"),
            (new CurrencyMismatch("EUR", "USD"), "CURRENCY_MISMATCH"),
            (new InvalidAmount("no exchange rate"), "CURRENCY_MISMATCH"),
        ];
        foreach (var (error, reason) in cases)
        {
            _inbox.Clear();
            _replies.Clear();
            _failure = error;

            _listener.Handle(Command());

            _replies.Should().ContainSingle().Which.Data["reason"]!.GetValue<string>().Should().Be(reason);
        }
    }

    [Fact]
    public void ConcurrentModificationIsRethrownSoKafkaRetries()
    {
        _failure = new ConcurrentModification("x", 3);

        var handle = () => _listener.Handle(Command());

        handle.Should().Throw<ConcurrentModification>();
        _inbox.Should().BeEmpty("rolled back, so the retry is not a duplicate");
        _replies.Should().BeEmpty();
    }

    [Fact]
    public void ALoanIdThatCannotExistIsNotFound()
    {
        _listener.Handle(Command("not-a-uuid", "10", "EUR"));

        _applied.Should().BeEmpty();
        var reply = _replies.Should().ContainSingle().Subject;
        reply.Data["reason"]!.GetValue<string>().Should().Be("NOT_FOUND");
        reply.AggregateId.Should().NotBeEmpty("keyed by the saga when the loan id is no uuid");
    }

    [Fact]
    public void AnUnusableAmountOrCurrencyIsRejected()
    {
        _listener.Handle(Command(_loan.ToString(), "10.123", "EUR"));
        _replies[0].Data["reason"]!.GetValue<string>().Should().Be("CURRENCY_MISMATCH");

        _inbox.Clear();
        _replies.Clear();
        _listener.Handle(Command(_loan.ToString(), "10", "ZZZ-nope"));
        _replies[0].Data["reason"]!.GetValue<string>().Should().Be("CURRENCY_MISMATCH");
        _applied.Should().BeEmpty();
    }

    [Fact]
    public void AMessageThatIsNotAnEnvelopeIsMalformedAndAnUnknownTypeIsIgnored()
    {
        var notJson = () => _listener.OnCommand(Record("{nope"));
        notJson.Should().Throw<MalformedMessageException>();
        var noData = () => _listener.OnCommand(Record(
            $"{{\"id\":\"{Guid.NewGuid()}\",\"type\":\"payment.ApplyPaymentToLoan.v1\",\"data\":{{}}}}"));
        noData.Should().Throw<MalformedMessageException>();

        _listener.OnCommand(Record($"{{\"id\":\"{Guid.NewGuid()}\",\"type\":\"something.Else.v1\",\"data\":{{}}}}"));
        _replies.Should().BeEmpty();
        _inbox.Should().BeEmpty();
    }

    [Fact]
    public void TheCommandEnvelopeIsParsedFromTheWire()
    {
        var saga = Guid.NewGuid();
        var payment = Guid.NewGuid();
        var json = $$$"""
            {"id":"{{{_messageId}}}","type":"payment.ApplyPaymentToLoan.v1","source":"/payments-service","subject":"{{{_loan}}}",
             "time":"2030-01-15T10:00:00Z","dataschema":"contracts/messages/ApplyPaymentToLoan.v1.json",
             "data":{"sagaId":"{{{saga}}}","commandId":"{{{_messageId}}}","paymentId":"{{{payment}}}","loanId":"{{{_loan}}}",
                     "amount":{"amount":"25.50","currency":"EUR"},"receivedOn":"2030-01-15"}}
            """;

        _listener.OnCommand(Record(json));

        var applied = _applied.Should().ContainSingle().Subject;
        applied.LoanId.Should().Be(_loan);
        applied.PaymentId.Should().Be(new PaymentId(payment));
        applied.Amount.Should().Be(new Money(25.50m, Eur));
        _replies[0].Data["sagaId"]!.GetValue<string>().Should().Be(saga.ToString());
    }
}
