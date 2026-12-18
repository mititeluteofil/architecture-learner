using System.Text.Json.Nodes;
using FluentAssertions;

namespace LoanServicing.PaymentsService.Adapter.Messaging.Tests;

/// <summary>ADR-0021: the CloudEvents-style envelope, with the <c>dataschema</c> of the kind of message on the topic.</summary>
public class EnvelopeSerializerTest
{
    private readonly EnvelopeSerializer _serializer = new();

    private JsonObject EnvelopeOf(string type, string topic, Guid aggregate)
    {
        var message = new IOutbox.Message(
            Guid.NewGuid(), "Loan", aggregate, type, $"{{\"loanId\":\"{aggregate}\"}}",
            DateTimeOffset.Parse("2026-03-01T10:00:00.123456Z", System.Globalization.CultureInfo.InvariantCulture),
            topic, aggregate.ToString());
        return JsonNode.Parse(_serializer.Serialize(message))!.AsObject();
    }

    [Fact]
    public void the_envelope_carries_the_outbox_id_the_source_the_subject_and_the_stored_data()
    {
        var loan = Guid.NewGuid();

        var envelope = EnvelopeOf("loan.ApplyPaymentToLoan.v1", "loan.commands.v1", loan);

        envelope.Select(p => p.Key).Should()
            .BeEquivalentTo("id", "type", "source", "subject", "time", "dataschema", "data");
        envelope["source"]!.GetValue<string>().Should().Be("/payments-service");
        envelope["type"]!.GetValue<string>().Should().Be("loan.ApplyPaymentToLoan.v1");
        envelope["subject"]!.GetValue<string>().Should().Be(loan.ToString());
        envelope["time"]!.GetValue<string>().Should().Be("2026-03-01T10:00:00.123456Z");
        envelope["data"]!["loanId"]!.GetValue<string>().Should().Be(loan.ToString());
    }

    [Fact]
    public void the_data_schema_follows_the_kind_of_topic()
    {
        var id = Guid.NewGuid();

        EnvelopeOf("loan.ApplyPaymentToLoan.v1", "loan.commands.v1", id)["dataschema"]!.GetValue<string>()
            .Should().Be("https://architecturelearner.dev/contracts/commands/loan/ApplyPaymentToLoan.v1.json");
        EnvelopeOf("payment.PaymentCompleted.v1", "payment.events.v1", id)["dataschema"]!.GetValue<string>()
            .Should().Be("https://architecturelearner.dev/contracts/events/payment/PaymentCompleted.v1.json");
    }

    [Fact]
    public void the_same_message_serializes_to_the_same_envelope_id_so_a_duplicate_send_is_recognisable()
    {
        var message = new IOutbox.Message(
            Guid.NewGuid(), "Loan", Guid.NewGuid(), "loan.ApplyPaymentToLoan.v1", "{}",
            DateTimeOffset.Parse("2026-03-01T10:00:00Z", System.Globalization.CultureInfo.InvariantCulture),
            "loan.commands.v1", "k");

        _serializer.Serialize(message).Should().Be(_serializer.Serialize(message));
        JsonNode.Parse(_serializer.Serialize(message))!["id"]!.GetValue<string>().Should().Be(message.Id.ToString());
    }
}
