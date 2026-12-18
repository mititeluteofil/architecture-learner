using System.Text.Json.Nodes;
using FluentAssertions;

namespace LoanServicing.LoanService.Adapter.Messaging.Tests;

public class EventEnvelopeSerializerTest
{
    private readonly EventEnvelopeSerializer _serializer = new();

    [Fact]
    public void builds_a_cloudevents_style_envelope_around_the_stored_payload()
    {
        var loan = Guid.NewGuid();
        var message = FakeOutbox.Message(loan, "loan.PaymentApplied.v1");

        var envelope = JsonNode.Parse(_serializer.Serialize(message))!.AsObject();

        envelope.Select(p => p.Key).Should().BeEquivalentTo(["id", "type", "source", "subject", "time", "dataschema", "data"]);
        envelope["id"]!.GetValue<string>().Should().Be(message.Id.ToString());
        envelope["type"]!.GetValue<string>().Should().Be("loan.PaymentApplied.v1");
        envelope["source"]!.GetValue<string>().Should().Be("/loan-service");
        envelope["subject"]!.GetValue<string>().Should().Be(loan.ToString());
        envelope["time"]!.GetValue<string>().Should().Be("2026-03-01T10:00:00.123456Z");
        envelope["dataschema"]!.GetValue<string>().Should().EndWith("/contracts/events/loan/PaymentApplied.v1.json");
        envelope["data"]!["loanId"]!.GetValue<string>().Should().Be(loan.ToString());
    }

    [Theory]
    [InlineData("2026-03-01T10:00:00Z", "2026-03-01T10:00:00Z")]
    [InlineData("2026-03-01T10:00:00.120Z", "2026-03-01T10:00:00.120Z")]
    [InlineData("2026-03-01T10:00:00.1234567Z", "2026-03-01T10:00:00.123456700Z")]
    [InlineData("2026-03-01T12:00:00+02:00", "2026-03-01T10:00:00Z")]
    public void the_time_is_an_iso_instant_in_utc(string input, string expected) =>
        EventEnvelopeSerializer.IsoInstant(DateTimeOffset.Parse(input, System.Globalization.CultureInfo.InvariantCulture))
            .Should().Be(expected);

    [Fact]
    public void the_id_is_the_outbox_row_id_so_a_duplicate_send_carries_the_same_id()
    {
        var message = FakeOutbox.Message(Guid.NewGuid(), "loan.LoanActivated.v1");

        var first = _serializer.Serialize(message);
        var second = _serializer.Serialize(message);

        second.Should().Be(first);
        JsonNode.Parse(first)!["id"]!.GetValue<string>().Should().Be(message.Id.ToString());
    }

    [Fact]
    public void a_payload_that_is_not_json_is_rejected()
    {
        var broken = new IOutbox.Message(
            Guid.NewGuid(), "Loan", Guid.NewGuid(), "loan.LoanActivated.v1", "{not json", DateTimeOffset.UtcNow);

        var act = () => _serializer.Serialize(broken);

        act.Should().Throw<InvalidOperationException>();
    }
}
