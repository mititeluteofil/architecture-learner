using System.Text.Json.Nodes;
using FluentAssertions;
using LoanServicing.Payments.Application.Port.In;
using LoanServicing.Payments.Application.Port.Out;
using LoanServicing.Payments.Domain.Model;
using Microsoft.Extensions.Logging.Abstractions;

namespace LoanServicing.Payments.Adapter.Messaging.Tests;

/// <summary>Real Kafka: the relay's records arrive keyed by loan id, and a poison reply lands on the dead-letter topic.</summary>
[Collection(KafkaCollection.Name)]
public sealed class KafkaRoundTripTest(KafkaFixture kafka)
{
    private static readonly Currency Eur = Currency.GetInstance("EUR");

    [Fact]
    public void TheRelayPublishesTheCommandKeyedByLoanIdToLoanCommands()
    {
        var loan = new LoanId(Guid.NewGuid());
        var command = new ISagaMessages.ApplyPaymentToLoan(SagaId.NewId(), CommandId.NewId(), PaymentId.NewId(), loan,
            new Money(12.50m, Eur), new DateOnly(2030, 1, 15));
        var outbox = new InMemoryOutbox();
        outbox.Add(new PaymentsEnvelopes().ApplyPaymentToLoan(command, DateTimeOffset.UtcNow), DateTimeOffset.UtcNow);

        using var producer = kafka.Producer();
        new OutboxRelay(outbox, producer, TimeSpan.FromSeconds(10), NullLogger<OutboxRelay>.Instance).Poll();

        var records = kafka.Read("loan.commands.v1", loan.ToString(), 1, TimeSpan.FromSeconds(30));
        records.Should().HaveCount(1);
        JsonNode.Parse(records[0].Message.Value)!["id"]!.GetValue<string>().Should().Be(command.CommandId.ToString());
        records[0].Message.Headers.TryGetLastBytes("ce_type", out _).Should().BeTrue();
    }

    private sealed class CollectingReplies(List<IHandleLoanReply.Reply> handled) : IHandleLoanReply
    {
        public void Handle(IHandleLoanReply.Reply reply)
        {
            lock (handled)
            {
                handled.Add(reply);
            }
        }
    }

    private sealed class SetInbox : IPaymentsInbox
    {
        private readonly HashSet<Guid> _ids = [];

        public bool FirstDelivery(Guid messageId)
        {
            lock (_ids)
            {
                return _ids.Add(messageId);
            }
        }
    }

    private sealed class DirectTransaction : ITransactionRunner
    {
        public void Execute(Action work) => work();
    }

    [Fact]
    public async Task APoisonReplyGoesToTheDeadLetterTopicWithoutRetryAndTheNextReplyIsStillHandled()
    {
        var handled = new List<IHandleLoanReply.Reply>();
        var listener = new LoanReplyListener(new CollectingReplies(handled), new SetInbox(), new DirectTransaction(),
            TimeProvider.System, NullLogger<LoanReplyListener>.Instance);
        using var cancel = new CancellationTokenSource();
        var loop = new KafkaConsumerLoop(kafka.BootstrapServers, "payments-test-" + Guid.NewGuid(),
            KafkaTopics.LoanReplies, listener.OnReply, NullLogger.Instance);
        var thread = new Thread(() => loop.Run(cancel.Token)) { IsBackground = true };
        thread.Start();
        try
        {
            using var producer = kafka.Producer();
            var poisonKey = "poison-" + Guid.NewGuid();
            await producer.ProduceAsync(KafkaTopics.LoanReplies,
                new Confluent.Kafka.Message<string, string> { Key = poisonKey, Value = "this is not json" });
            var saga = Guid.NewGuid();
            var reply = $$$"""
                {"id":"{{{Guid.NewGuid()}}}","type":"loan.PaymentRejectedByLoan.v1","time":"2030-01-15T10:00:00Z","data":
                 {"sagaId":"{{{saga}}}","commandId":"{{{Guid.NewGuid()}}}","paymentId":"{{{Guid.NewGuid()}}}","loanId":"{{{Guid.NewGuid()}}}","reason":"LOAN_CLOSED"}}
                """;
            await producer.ProduceAsync(KafkaTopics.LoanReplies,
                new Confluent.Kafka.Message<string, string> { Key = "ok-" + saga, Value = reply });

            var dead = kafka.Read("loan.replies.v1.dlt", poisonKey, 1, TimeSpan.FromSeconds(30));

            dead.Should().HaveCount(1);
            dead[0].Message.Value.Should().Be("this is not json");
            var deadline = DateTime.UtcNow.AddSeconds(30);
            while (DateTime.UtcNow < deadline)
            {
                lock (handled)
                {
                    if (handled.Count > 0)
                    {
                        break;
                    }
                }

                Thread.Sleep(100);
            }

            lock (handled)
            {
                handled.Should().ContainSingle().Which.SagaId.Should().Be(new SagaId(saga));
            }
        }
        finally
        {
            cancel.Cancel();
            thread.Join(TimeSpan.FromSeconds(10));
        }
    }
}
