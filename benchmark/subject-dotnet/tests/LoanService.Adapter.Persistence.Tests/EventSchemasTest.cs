using System.Text.Json;
using FluentAssertions;
using Json.Schema;
using LoanServicing.LoanService.Domain.Event;

namespace LoanServicing.LoanService.Adapter.Persistence.Tests;

/// <summary>ADR-0021: every event the outbox writer produces is valid against its JSON Schema in <c>contracts/events</c>.</summary>
public class EventSchemasTest
{
    private static readonly string Schemas = Path.Combine(AppContext.BaseDirectory, "schemas", "loan");

    private readonly PostgresFixture _db = new();

    public EventSchemasTest() => _db.Clean();

    private static JsonSchema Load(string file) => JsonSchema.FromText(
        File.ReadAllText(Path.Combine(Schemas, file)), new BuildOptions { SchemaRegistry = new SchemaRegistry() });

    private static bool IsValid(JsonSchema schema, string json) =>
        schema.Evaluate(JsonDocument.Parse(json).RootElement, new EvaluationOptions { OutputFormat = OutputFormat.List }).IsValid;

    [Fact]
    public void every_event_type_has_a_schema_and_its_payload_validates()
    {
        _db.InTx(() => _db.OutboxWriter.Publish(Samples.OneOfEach()));
        var rows = _db.Db.Query(
            "SELECT event_type, CAST(payload AS text) AS payload FROM outbox", rs => (Type: rs.GetString(0), Payload: rs.GetString(1)));
        rows.Should().HaveCount(7);

        foreach (var row in rows)
        {
            // loan.PaymentApplied.v1 -> PaymentApplied.v1.json
            var file = row.Type[(row.Type.IndexOf('.') + 1)..] + ".json";
            File.Exists(Path.Combine(Schemas, file)).Should().BeTrue("schema for " + row.Type);
            IsValid(Load(file), row.Payload).Should().BeTrue(row.Type + " " + row.Payload);
        }
    }

    [Fact]
    public void the_schemas_reject_what_they_should()
    {
        var schema = Load("PaymentApplied.v1.json");
        var loanId = LoanServicing.LoanService.Domain.Model.LoanId.NewId().ToString();
        var valid = $$"""
            {"loanId":"{{loanId}}","paymentId":"{{Guid.NewGuid()}}","applied":{"amount":"1.00","currency":"EUR"},
             "excess":{"amount":"0.00","currency":"EUR"},"on":"2025-03-01"}
            """;

        IsValid(schema, valid).Should().BeTrue();
        // amounts are strings, never numbers
        IsValid(schema, valid.Replace("\"1.00\"", "1.00")).Should().BeFalse();
        // unknown fields are refused
        IsValid(schema, valid.Replace("{\"loanId\"", "{\"extra\":1,\"loanId\"")).Should().BeFalse();
    }

    [Fact]
    public void there_is_no_schema_without_an_event()
    {
        Directory.GetFiles(Schemas).Select(Path.GetFileName).Should().BeEquivalentTo(
            "LoanOriginated.v1.json", "LoanActivated.v1.json", "PaymentApplied.v1.json",
            "LoanDelinquent.v1.json", "LoanCured.v1.json", "LoanPaidInFull.v1.json", "LoanClosed.v1.json");
    }
}
