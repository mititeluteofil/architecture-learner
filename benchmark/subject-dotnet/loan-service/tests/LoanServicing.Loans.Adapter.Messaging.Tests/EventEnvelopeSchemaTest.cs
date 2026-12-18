using System.Text.Json;
using System.Text.Json.Nodes;
using FluentAssertions;
using Json.Schema;
using LoanServicing.Loans.Domain.Event;
using LoanServicing.Loans.Domain.Model;

namespace LoanServicing.Loans.Adapter.Messaging.Tests;

/// <summary>Every event's envelope, as the relay builds it, validates against its schema in contracts/events/loan.</summary>
public sealed class EventEnvelopeSchemaTest
{
    private static readonly string Schemas = SchemaDirectory();
    private static readonly Currency Eur = Currency.GetInstance("EUR");
    private static readonly DateOnly Day = new(2030, 1, 15);

    private readonly EventEnvelopeSerializer _serializer = new();
    private readonly LoanId _loan = LoanId.NewId();

    private static string SchemaDirectory()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "LoanServicing.slnx")))
        {
            dir = dir.Parent;
        }

        return Path.Combine(dir?.FullName ?? throw new InvalidOperationException("LoanServicing.slnx not found"),
            "contracts", "events", "loan");
    }

    private List<LoanEvent> EveryEvent() =>
    [
        new LoanOriginated(_loan, new BorrowerId(Guid.NewGuid()), new Money(1000.50m, Eur), new InterestRate(6.5m),
            new Term(12), Day),
        new LoanActivated(_loan, Day),
        new PaymentApplied(_loan, new PaymentId(Guid.NewGuid()), new Money(100m, Eur), new Money(0m, Eur), Day),
        new LoanDelinquent(_loan, Day, 31),
        new LoanCured(_loan, Day),
        new LoanPaidInFull(_loan, Day),
        new LoanClosed(_loan, Day),
    ];

    private JsonObject EnvelopeOf(LoanEvent loanEvent)
    {
        var json = _serializer.Envelope(Guid.NewGuid(), _serializer.EventType(loanEvent), loanEvent.LoanId.Value,
            new DateTimeOffset(2030, 1, 15, 10, 0, 0, TimeSpan.Zero).AddTicks(1_234_560), _serializer.Data(loanEvent));
        return JsonNode.Parse(json)!.AsObject();
    }

    private static JsonSchema SchemaFor(LoanEvent loanEvent)
    {
        var file = Path.Combine(Schemas, loanEvent.GetType().Name + ".v1.json");
        File.Exists(file).Should().BeTrue("there is a schema for " + loanEvent.GetType().Name);
        return JsonSchema.FromText(File.ReadAllText(file));
    }

    private static EvaluationResults Validate(JsonSchema schema, JsonNode envelope) =>
        schema.Evaluate(JsonSerializer.SerializeToElement(envelope), new EvaluationOptions { OutputFormat = OutputFormat.List });

    [Fact]
    public void ThereIsOneSchemaPerEventType() =>
        Directory.GetFiles(Schemas, "*.json").Should().HaveCount(EveryEvent().Count);

    [Fact]
    public void EveryEnvelopeValidatesAgainstItsSchema()
    {
        foreach (var loanEvent in EveryEvent())
        {
            var result = Validate(SchemaFor(loanEvent), EnvelopeOf(loanEvent));
            result.IsValid.Should().BeTrue(loanEvent.GetType().Name + ": " + EnvelopeOf(loanEvent));
        }
    }

    [Fact]
    public void AnEnvelopeWithTheWrongTypeOrAMissingFieldIsRejected()
    {
        var loanEvent = EveryEvent()[2];
        var schema = SchemaFor(loanEvent);

        var wrongType = EnvelopeOf(loanEvent);
        wrongType["type"] = "loan.LoanActivated.v1";
        Validate(schema, wrongType).IsValid.Should().BeFalse();

        var missing = EnvelopeOf(loanEvent);
        missing["data"]!.AsObject().Remove("paymentId");
        Validate(schema, missing).IsValid.Should().BeFalse();
    }

    [Fact]
    public void EnvelopeCarriesTheCloudEventsAttributes()
    {
        var loanEvent = EveryEvent()[1];
        var envelope = EnvelopeOf(loanEvent);

        envelope.Select(p => p.Key).Should()
            .BeEquivalentTo("id", "type", "source", "subject", "time", "dataschema", "data");
        envelope["type"]!.GetValue<string>().Should().Be("loan.LoanActivated.v1");
        envelope["subject"]!.GetValue<string>().Should().Be(_loan.ToString());
        envelope["time"]!.GetValue<string>().Should().Be("2030-01-15T10:00:00.123456Z");
    }
}
