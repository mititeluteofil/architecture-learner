using System.Text.Json;
using FluentAssertions;
using Json.Schema;
using LoanServicing.PaymentsService.Domain.Model;

namespace LoanServicing.PaymentsService.Adapter.Persistence.Tests;

/// <summary>ADR-0021: everything payments-service writes to the outbox is valid against its JSON Schema in <c>contracts</c>.</summary>
public class PaymentSchemasTest
{
    private static readonly string Contracts = Path.Combine(AppContext.BaseDirectory, "contracts");

    /// <summary>Event type to the schema file it is described by.</summary>
    private static readonly Dictionary<string, string> Folder = new()
    {
        ["loan.ApplyPaymentToLoan.v1"] = "commands/loan/ApplyPaymentToLoan.v1.json",
        ["payment.PaymentCompleted.v1"] = "events/payment/PaymentCompleted.v1.json",
        ["payment.PaymentRefunded.v1"] = "events/payment/PaymentRefunded.v1.json",
        ["payment.RefundIssued.v1"] = "events/payment/RefundIssued.v1.json",
    };

    private readonly PostgresFixture _db = new();

    public PaymentSchemasTest() => _db.Clean();

    private static Money Eur(string amount) => new(decimal.Parse(amount, System.Globalization.CultureInfo.InvariantCulture), Currency.Of("EUR"));

    private static JsonSchema Load(string relative) => JsonSchema.FromText(
        File.ReadAllText(Path.Combine(Contracts, relative)), new BuildOptions { SchemaRegistry = new SchemaRegistry() });

    private static bool IsValid(JsonSchema schema, string json) =>
        schema.Evaluate(JsonDocument.Parse(json).RootElement, new EvaluationOptions { OutputFormat = OutputFormat.List }).IsValid;

    [Fact]
    public void every_message_type_has_a_schema_and_its_payload_validates()
    {
        var payment = Payment.Receive(Guid.NewGuid(), Eur("100.00"), new DateOnly(2026, 3, 1));
        _db.InTx(() =>
        {
            _db.Messages.ApplyPaymentToLoan(Guid.NewGuid(), Guid.NewGuid(), payment);
            _db.Messages.PaymentCompleted(payment, Eur("80.00"), Eur("20.00"));
            _db.Messages.PaymentRefunded(payment, Eur("100.00"), RejectionReason.LOAN_CLOSED);
            _db.Messages.RefundIssued(Guid.NewGuid(), payment, Eur("20.00"));
        });
        var rows = _db.Db.Query(
            "SELECT event_type, CAST(payload AS text) AS payload FROM outbox", rs => (Type: rs.GetString(0), Payload: rs.GetString(1)));
        rows.Should().HaveCount(4);

        foreach (var row in rows)
        {
            var schemaFile = Path.Combine(Contracts, Folder[row.Type]);
            File.Exists(schemaFile).Should().BeTrue("schema for " + row.Type);
            IsValid(Load(Folder[row.Type]), row.Payload).Should().BeTrue(row.Type + " " + row.Payload);
        }
    }

    [Fact]
    public void the_schemas_reject_what_they_should()
    {
        var command = Load("commands/loan/ApplyPaymentToLoan.v1.json");
        var valid = $$"""
            {"commandId":"{{Guid.NewGuid()}}","sagaId":"{{Guid.NewGuid()}}","paymentId":"{{Guid.NewGuid()}}","loanId":"{{Guid.NewGuid()}}",
             "amount":{"amount":"1.00","currency":"EUR"},"receivedOn":"2026-03-01"}
            """;

        IsValid(command, valid).Should().BeTrue();
        // amounts are strings, never numbers
        IsValid(command, valid.Replace("\"1.00\"", "1.00")).Should().BeFalse();
        // unknown fields are refused
        IsValid(command, valid.Replace("{\"commandId\"", "{\"extra\":1,\"commandId\"")).Should().BeFalse();

        var rejected = Load("replies/loan/PaymentRejectedByLoan.v1.json");
        var reply = (string reason) =>
            $$"""{"commandId":"{{Guid.NewGuid()}}","sagaId":"{{Guid.NewGuid()}}","paymentId":"{{Guid.NewGuid()}}","loanId":"{{Guid.NewGuid()}}","reason":"{{reason}}"}""";
        IsValid(rejected, reply("NOT_FOUND")).Should().BeTrue();
        IsValid(rejected, reply("INVALID_AMOUNT")).Should().BeFalse();
    }

    [Fact]
    public void the_contract_folders_hold_exactly_the_known_schemas()
    {
        Names("commands/loan").Should().Equal("ApplyPaymentToLoan.v1.json");
        Names("replies/loan").Should().BeEquivalentTo("PaymentAppliedToLoan.v1.json", "PaymentRejectedByLoan.v1.json");
        Names("events/payment").Should().BeEquivalentTo(
            "PaymentCompleted.v1.json", "PaymentRefunded.v1.json", "RefundIssued.v1.json");
    }

    private static string[] Names(string folder) =>
        Directory.GetFiles(Path.Combine(Contracts, folder)).Select(p => Path.GetFileName(p)).ToArray();
}
