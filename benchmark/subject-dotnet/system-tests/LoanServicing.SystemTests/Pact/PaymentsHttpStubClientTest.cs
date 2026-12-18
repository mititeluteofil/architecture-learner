using PactNet;
using FluentAssertions;

namespace LoanServicing.SystemTests.Pact;

/// <summary>
/// Consumer side of payments-service's HTTP contract (contracts/pact/system-tests-payments-service.json): the client
/// talks to the Pact mock server, and the interactions it recorded must equal the committed pact. payments-service
/// verifies that same file on its side, so if the producer changes the API without changing the contract its own
/// test fails; if the contract changes, these fail.
/// </summary>
public sealed class PaymentsHttpStubClientTest
{
    private const string PactFile = "system-tests-payments-service.json";
    private static readonly Guid Loan = Guid.Parse("0192f3a0-0000-7000-8000-000000000001");
    private static readonly Guid PaymentId = Guid.Parse("33333333-3333-4333-8333-333333333333");
    private static readonly DateOnly ReceivedOn = new(2030, 1, 15);

    private static PactNet.IPactV4 NewPact()
    {
        PactFiles.Fresh(PactFile);
        return PactNet.Pact.V4("system-tests", "payments-service", PactFiles.Config());
    }

    private static object Money(string amount) => new { amount, currency = "EUR" };

    [Fact]
    public async Task ReceivingAPaymentIsAcceptedAndWaitsForTheLoan()
    {
        const string description = "receiving a payment answers 202 with the payment, now waiting for loan-service";
        var http = NewPact().WithHttpInteractions();
        http.UponReceiving(description)
            .WithRequest(HttpMethod.Post, "/v1/payments")
            .WithHeader("Idempotency-Key", "pay-key-1")
            .WithHeader("Content-Type", "application/json")
            .WithJsonBody(new { loanId = Loan.ToString(), amount = Money("150.00"), receivedOn = "2030-01-15" })
            .WillRespond()
            .WithStatus(202)
            .WithHeader("Content-Type", "application/json")
            .WithHeader("Location", "/v1/payments/" + PaymentId)
            .WithJsonBody(new
            {
                id = PaymentId.ToString(),
                loanId = Loan.ToString(),
                amount = Money("150.00"),
                receivedOn = "2030-01-15",
                status = "AWAITING_LOAN",
                refunds = Array.Empty<object>(),
            });

        await http.VerifyAsync(async context =>
        {
            using var client = new PaymentsClient(context.MockServerUri.ToString());
            var payment = await client.Receive(Loan, "150.00", "EUR", ReceivedOn, "pay-key-1");

            payment["id"]!.ToString().Should().Be(PaymentId.ToString());
            payment["status"]!.ToString().Should().Be("AWAITING_LOAN");
            payment["loanId"]!.ToString().Should().Be(Loan.ToString());
            payment["amount"]!["amount"]!.ToString().Should().Be("150.00");
        });

        PactFiles.AssertMatchesCommitted(PactFile, description);
    }

    [Fact]
    public async Task AnOverpaidPaymentShowsWhatWasAppliedAndRefunded()
    {
        const string description = "a payment that was overpaid shows what the loan took and the refund of the excess";
        var http = NewPact().WithHttpInteractions();
        http.UponReceiving(description)
            .WithRequest(HttpMethod.Get, "/v1/payments/" + PaymentId)
            .WillRespond()
            .WithStatus(200)
            .WithHeader("Content-Type", "application/json")
            .WithJsonBody(new
            {
                id = PaymentId.ToString(),
                loanId = Loan.ToString(),
                amount = Money("150.00"),
                receivedOn = "2030-01-15",
                status = "COMPLETED",
                applied = Money("100.00"),
                excess = Money("50.00"),
                refunds = new[]
                {
                    new
                    {
                        id = "44444444-4444-4444-8444-444444444444",
                        amount = Money("50.00"),
                        cause = "EXCESS",
                        status = "ISSUED",
                    },
                },
            });

        await http.VerifyAsync(async context =>
        {
            using var client = new PaymentsClient(context.MockServerUri.ToString());
            var payment = (await client.Find(PaymentId))!;

            payment["status"]!.ToString().Should().Be("COMPLETED");
            payment["excess"]!["amount"]!.ToString().Should().Be("50.00");
            var refund = payment["refunds"]!.AsArray().Should().ContainSingle().Subject!;
            refund["status"]!.ToString().Should().Be("ISSUED");
        });

        PactFiles.AssertMatchesCommitted(PactFile, description);
    }

    [Fact]
    public async Task AnUnknownPaymentIsEmpty()
    {
        const string description = "an unknown payment is 404 with a problem body";
        var unknown = Guid.Parse("99999999-9999-4999-8999-999999999999");
        var http = NewPact().WithHttpInteractions();
        http.UponReceiving(description)
            .WithRequest(HttpMethod.Get, "/v1/payments/" + unknown)
            .WillRespond()
            .WithStatus(404)
            .WithHeader("Content-Type", "application/problem+json")
            .WithJsonBody(new
            {
                type = "/problems/payment-not-found",
                title = "Payment not found",
                status = 404,
                detail = "Payment not found: " + unknown,
                code = "payment-not-found",
            });

        await http.VerifyAsync(async context =>
        {
            using var client = new PaymentsClient(context.MockServerUri.ToString());
            (await client.Find(unknown)).Should().BeNull();
        });

        PactFiles.AssertMatchesCommitted(PactFile, description);
    }

    [Fact]
    public async Task APaymentOfZeroIsRejectedWithTheProblemBody()
    {
        const string description = "a payment that is not positive is refused with 422 and a problem body";
        var http = NewPact().WithHttpInteractions();
        http.UponReceiving(description)
            .WithRequest(HttpMethod.Post, "/v1/payments")
            .WithHeader("Idempotency-Key", "pay-key-zero")
            .WithHeader("Content-Type", "application/json")
            .WithJsonBody(new { loanId = Loan.ToString(), amount = Money("0.00"), receivedOn = "2030-01-15" })
            .WillRespond()
            .WithStatus(422)
            .WithHeader("Content-Type", "application/problem+json")
            .WithJsonBody(new
            {
                type = "/problems/unprocessable-payment",
                title = "Unprocessable payment",
                status = 422,
                detail = "The amount must be positive, got 0",
                code = "invalid-payment",
            });

        await http.VerifyAsync(async context =>
        {
            using var client = new PaymentsClient(context.MockServerUri.ToString());
            var thrown = await FluentActions.Awaiting(() =>
                client.Receive(Loan, "0.00", "EUR", ReceivedOn, "pay-key-zero")).Should()
                .ThrowAsync<PaymentsClient.Rejected>();

            thrown.Which.Problem["code"]!.ToString().Should().Be("invalid-payment");
            thrown.Which.Problem["type"]!.ToString().Should().Be("/problems/unprocessable-payment");
        });

        PactFiles.AssertMatchesCommitted(PactFile, description);
    }
}
