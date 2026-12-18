using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using FluentAssertions;
using Json.Schema;
using static LoanServicing.LoanApplication.Port.Out.IOutboxStore;

namespace LoanServicing.LoanAdapterMessaging.Tests;

public class EventEnvelopeSerializerTests
{
    private readonly EventEnvelopeSerializer _serializer = new();
    private readonly Guid _rowId = Guid.NewGuid();
    private readonly Guid _loanId = Guid.NewGuid();
    private readonly OutboxMessage _message;

    public EventEnvelopeSerializerTests()
    {
        _message = new OutboxMessage(
            _rowId, "loan", _loanId, "loan.LoanActivated.v1",
            "{\"loanId\":\"" + _loanId + "\",\"on\":\"2024-01-01\"}",
            DateTimeOffset.Parse("2024-05-01T10:00:00.000123Z", CultureInfo.InvariantCulture), 0);
    }

    [Fact]
    public void the_envelope_has_exactly_the_cloud_events_attributes()
    {
        JsonElement envelope = JsonDocument.Parse(_serializer.Serialize(_message)).RootElement;

        envelope.EnumerateObject().Select(p => p.Name).Should().BeEquivalentTo("id", "type", "source", "subject", "time", "dataschema", "data");
        envelope.GetProperty("id").GetString().Should().Be(_rowId.ToString());
        envelope.GetProperty("type").GetString().Should().Be("loan.LoanActivated.v1");
        envelope.GetProperty("source").GetString().Should().Be("/loan-service");
        envelope.GetProperty("subject").GetString().Should().Be(_loanId.ToString());
        DateTimeOffset.Parse(envelope.GetProperty("time").GetString()!, CultureInfo.InvariantCulture).Should().Be(_message.OccurredAt);
        envelope.GetProperty("time").GetString().Should().Be("2024-05-01T10:00:00.000123Z");
        envelope.GetProperty("dataschema").GetString().Should().EndWith("/LoanActivated.v1.json");
        envelope.GetProperty("data").GetProperty("on").GetString().Should().Be("2024-01-01");
    }

    [Fact]
    public void the_data_schema_names_the_schema_file_of_the_type()
    {
        EventEnvelopeSerializer.SchemaFile("loan.PaymentApplied.v1").Should().Be("PaymentApplied.v1.json");
    }

    [Fact]
    public void the_envelope_identifies_a_redelivery_by_the_same_id()
    {
        _serializer.Serialize(_message).Should().Be(_serializer.Serialize(_message));
    }

    [Fact]
    public void the_data_schema_file_exists_and_accepts_the_data()
    {
        string file = Path.Combine(AppContext.BaseDirectory, "contracts", "events", "loan", EventEnvelopeSerializer.SchemaFile(_message.EventType));
        JsonNode envelope = JsonNode.Parse(_serializer.Serialize(_message))!;
        JsonSchema schema = JsonSchema.FromText(File.ReadAllText(file));

        schema.Evaluate(envelope["data"], new EvaluationOptions { OutputFormat = OutputFormat.List, RequireFormatValidation = true }).IsValid.Should().BeTrue();
    }

    [Theory]
    [InlineData("2024-05-01T10:00:00Z", "2024-05-01T10:00:00Z")]
    [InlineData("2024-05-01T10:00:00.5Z", "2024-05-01T10:00:00.500Z")]
    [InlineData("2024-05-01T10:00:00.123400Z", "2024-05-01T10:00:00.123400Z")]
    [InlineData("2024-05-01T10:00:00.1234567Z", "2024-05-01T10:00:00.123456700Z")]
    public void time_is_written_like_java_instant_to_string(string input, string expected)
    {
        InstantText.Format(DateTimeOffset.Parse(input, CultureInfo.InvariantCulture)).Should().Be(expected);
    }
}
