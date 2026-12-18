using FluentAssertions;
using Npgsql;

namespace LoanServicing.SystemTests;

/// <summary>
/// Both services together over real Postgres and Kafka (ADR-0021..0024, ADR-0026): the saga's three paths, a loan that
/// is down while the saga runs, and the isolation between the two schemas.
/// </summary>
public sealed class PaymentSagaSystemTests(PaymentSagaSystemTests.Services services) : IClassFixture<PaymentSagaSystemTests.Services>
{
    /// <summary>The two services, started once for the class (<c>@BeforeAll</c>) and stopped with it (<c>@AfterAll</c>).</summary>
    public sealed class Services : IDisposable
    {
        internal Platform.Service<LoanBootstrap.LoanServiceApplication>? Loan { get; set; } = Platform.StartLoan();
        internal Platform.Service<PaymentsBootstrap.PaymentsServiceApplication> Payments { get; } = Platform.StartPayments();

        public void Dispose()
        {
            Payments.Dispose();
            Loan?.Dispose();
        }
    }

    private int PaymentsPort => services.Payments.Port;

    [Fact]
    public async Task aPaymentWithinTheBalanceIsAppliedAndCompleted()
    {
        int loanPort = services.Loan!.Port;
        string loanId = await Http.ActiveLoan(loanPort);
        string before = await Http.Outstanding(loanPort, loanId);

        string paymentId = await Http.Pay(PaymentsPort, loanId, "400.00");

        (await Http.AwaitStatus(PaymentsPort, paymentId, "COMPLETED")).Should().BeTrue();
        decimal.Parse(await Http.Outstanding(loanPort, loanId), System.Globalization.CultureInfo.InvariantCulture)
            .Should().BeLessThan(decimal.Parse(before, System.Globalization.CultureInfo.InvariantCulture));
        Platform.Count("payments", "SELECT count(*) FROM payments WHERE id = $1::uuid AND applied_amount = 400", paymentId).Should().Be(1);
        Platform.Count("payments", "SELECT count(*) FROM refunds WHERE payment_id = $1::uuid", paymentId).Should().Be(0);
    }

    [Fact]
    public async Task anOverpaymentIsAppliedAndTheExcessIsRefunded()
    {
        int loanPort = services.Loan!.Port;
        string loanId = await Http.ActiveLoan(loanPort);

        string paymentId = await Http.Pay(PaymentsPort, loanId, "5000.00");

        (await Http.AwaitStatus(PaymentsPort, paymentId, "COMPLETED")).Should().BeTrue();
        Platform.Count("payments", "SELECT count(*) FROM refunds WHERE payment_id = $1::uuid AND reason = 'EXCESS'", paymentId).Should().Be(1);
        decimal.Parse(await Http.Outstanding(loanPort, loanId), System.Globalization.CultureInfo.InvariantCulture).Should().Be(0.00m);
    }

    [Fact]
    public async Task aPaymentTheLoanRejectsIsRefunded()
    {
        string loanId = await Http.DraftLoan(services.Loan!.Port);

        string paymentId = await Http.Pay(PaymentsPort, loanId, "100.00");

        (await Http.AwaitStatus(PaymentsPort, paymentId, "REFUNDED")).Should().BeTrue();
        Platform.Count("payments", "SELECT count(*) FROM refunds WHERE payment_id = $1::uuid AND reason = 'REJECTED'", paymentId).Should().Be(1);
    }

    [Fact]
    public async Task aLoanThatIsDownWhileTheSagaRunsAppliesThePaymentExactlyOnceAfterTheResend()
    {
        int loanPort = services.Loan!.Port;
        string loanId = await Http.ActiveLoan(loanPort);
        string before = await Http.Outstanding(loanPort, loanId);
        services.Loan.Dispose();
        services.Loan = null;
        try
        {
            string paymentId = await Http.Pay(PaymentsPort, loanId, "250.00");
            (await Http.Await(TimeSpan.FromSeconds(30), () => Task.FromResult(Commands(paymentId) >= 1))).Should().BeTrue();
            // nobody answers: make the reply deadline pass, so that the sweeper resends the same command
            Platform.Update("payments", "UPDATE payment_sagas SET deadline = now() - interval '1 second' WHERE payment_id = $1::uuid", paymentId);
            (await Http.Await(TimeSpan.FromSeconds(30), () => Task.FromResult(Commands(paymentId) >= 2))).Should().BeTrue("the resend");
            (await Http.Status(PaymentsPort, paymentId)).Should().Be("AWAITING_LOAN");

            services.Loan = Platform.StartLoan();
            loanPort = services.Loan.Port;

            (await Http.AwaitStatus(PaymentsPort, paymentId, "COMPLETED")).Should().BeTrue();
            // a control loan with the same terms, paid once through the normal path, shows what one application does
            string control = await Http.ActiveLoan(loanPort);
            (await Http.AwaitStatus(PaymentsPort, await Http.Pay(PaymentsPort, control, "250.00"), "COMPLETED")).Should().BeTrue();
            string outstanding = await Http.Outstanding(loanPort, loanId);
            outstanding.Should().Be(await Http.Outstanding(loanPort, control), "applied once, although the command was delivered twice");
            outstanding.Should().NotBe(before);
            string commandId = CommandId(paymentId);
            Platform.Count("loan", "SELECT count(*) FROM inbox WHERE message_id = $1::uuid", commandId).Should().Be(1);
        }
        finally
        {
            services.Loan ??= Platform.StartLoan();
        }
    }

    [Fact]
    public void thePaymentsUserCannotReadTheLoanTables()
    {
        Action fromPayments = () => Platform.Count("payments", "SELECT count(*) FROM loan.loans");
        fromPayments.Should().Throw<PostgresException>().Which.Message.Should().Contain("permission denied");
        Action fromLoan = () =>
        {
            using NpgsqlConnection c = Platform.Connect("loan");
            using NpgsqlCommand s = Platform.Command(c, "SELECT count(*) FROM payments.payments");
            s.ExecuteScalar();
        };
        fromLoan.Should().Throw<PostgresException>().Which.Message.Should().Contain("permission denied");
    }

    private static long Commands(string paymentId)
    {
        return Platform.Count("payments", "SELECT count(*) FROM outbox WHERE event_type = 'payments.ApplyPaymentToLoan.v1' AND payload->>'paymentId' = $1", paymentId);
    }

    private static string CommandId(string paymentId)
    {
        using NpgsqlConnection c = Platform.Connect("payments");
        using NpgsqlCommand s = Platform.Command(c, "SELECT DISTINCT payload->>'commandId' FROM outbox WHERE event_type = 'payments.ApplyPaymentToLoan.v1' AND payload->>'paymentId' = $1", paymentId);
        using NpgsqlDataReader r = s.ExecuteReader();
        r.Read().Should().BeTrue();
        string id = r.GetString(0);
        r.Read().Should().BeFalse("a resend keeps its commandId");
        return Guid.Parse(id).ToString();
    }
}
