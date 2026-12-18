using System.Text.Json.Nodes;
using FluentAssertions;

namespace LoanServicing.LoanService.Adapter.Messaging.Tests;

/// <summary>ADR-0021 and ADR-0023: the <c>dataschema</c> points at the folder of the kind of message the topic carries.</summary>
public class DataSchemaPerTopicTest
{
    private readonly EventEnvelopeSerializer _serializer = new();

    private string DataSchemaOf(string type, string topic)
    {
        var message = new IOutbox.Message(
            Guid.NewGuid(), "Loan", Guid.NewGuid(), type, "{}", DateTimeOffset.Parse("2026-03-01T10:00:00Z"), topic);
        return JsonNode.Parse(_serializer.Serialize(message))!["dataschema"]!.GetValue<string>();
    }

    [Fact]
    public void events_replies_and_commands_each_have_their_own_folder()
    {
        DataSchemaOf("loan.PaymentApplied.v1", KafkaTopics.LoanEvents)
            .Should().Be("https://architecturelearner.dev/contracts/events/loan/PaymentApplied.v1.json");
        DataSchemaOf("loan.PaymentAppliedToLoan.v1", KafkaTopics.LoanReplies)
            .Should().Be("https://architecturelearner.dev/contracts/replies/loan/PaymentAppliedToLoan.v1.json");
        DataSchemaOf("loan.ApplyPaymentToLoan.v1", KafkaTopics.LoanCommands)
            .Should().Be("https://architecturelearner.dev/contracts/commands/loan/ApplyPaymentToLoan.v1.json");
    }

    [Fact]
    public void a_message_without_a_topic_is_an_event_on_the_loan_events_topic()
    {
        var legacy = FakeOutbox.Message(Guid.NewGuid(), "loan.LoanActivated.v1");

        legacy.Topic.Should().Be(KafkaTopics.LoanEvents);
    }
}
