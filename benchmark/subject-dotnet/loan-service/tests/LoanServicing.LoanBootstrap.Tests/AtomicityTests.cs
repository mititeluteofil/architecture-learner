using FluentAssertions;
using LoanServicing.LoanApplication.Port.In;
using LoanServicing.LoanDomain.Model;
using Microsoft.Extensions.DependencyInjection;

namespace LoanServicing.LoanBootstrap.Tests;

/// <summary>ADR-0020: the loan rows and the outbox rows commit together or not at all.</summary>
public sealed class AtomicityTests : IDisposable
{
    private readonly LoanServiceFactory _factory = new();
    private readonly TestDb _db = new(TestPostgres.DataSource());
    private readonly BorrowerId _borrower = new(Guid.NewGuid());

    public AtomicityTests()
    {
        _db.Execute("CREATE OR REPLACE FUNCTION force_failure() RETURNS trigger AS $$ BEGIN RAISE EXCEPTION 'forced failure'; END $$ LANGUAGE plpgsql");
    }

    public void Dispose()
    {
        _db.Execute("DROP TRIGGER IF EXISTS force_failure ON installments");
        _db.Execute("DROP TRIGGER IF EXISTS force_failure ON outbox");
        _factory.Dispose();
    }

    private T Service<T>()
        where T : notnull => _factory.Services.GetRequiredService<T>();

    private void FailInsertsInto(string table) =>
        _db.Execute("CREATE TRIGGER force_failure BEFORE INSERT ON " + table + " FOR EACH ROW EXECUTE FUNCTION force_failure()");

    private Loan Originate() => Service<IOriginateLoan>().Execute(new IOriginateLoan.Command(
        _borrower, new Money(1000.00m, Currency.GetInstance("EUR")), InterestRate.OfPercent("12"), new Term(3),
        DateOnly.FromDateTime(DateTime.UtcNow).AddMonths(1)));

    [Fact]
    public void a_failure_writing_installments_leaves_no_loan_and_no_events()
    {
        long outboxBefore = _db.Count("SELECT count(*) FROM outbox");
        FailInsertsInto("installments");

        FluentActions.Invoking(Originate).Should().Throw<Exception>().WithMessage("*forced failure*");

        _db.Count("SELECT count(*) FROM loans WHERE borrower_id = $1", _borrower.Value).Should().Be(0);
        _db.Count("SELECT count(*) FROM outbox").Should().Be(outboxBefore);
    }

    [Fact]
    public void a_failure_writing_the_outbox_leaves_no_loan_and_no_installments()
    {
        long outboxBefore = _db.Count("SELECT count(*) FROM outbox");
        long installmentsBefore = _db.Count("SELECT count(*) FROM installments");
        FailInsertsInto("outbox");

        FluentActions.Invoking(Originate).Should().Throw<Exception>().WithMessage("*forced failure*");

        _db.Count("SELECT count(*) FROM loans WHERE borrower_id = $1", _borrower.Value).Should().Be(0);
        _db.Count("SELECT count(*) FROM installments").Should().Be(installmentsBefore);
        _db.Count("SELECT count(*) FROM outbox").Should().Be(outboxBefore);
    }

    [Fact]
    public void a_failure_writing_the_outbox_during_a_payment_rolls_the_loan_back()
    {
        Loan loan = Originate();
        Service<IActivateLoan>().Execute(new IActivateLoan.Command(loan.Id));
        long outboxBefore = _db.Count("SELECT count(*) FROM outbox");
        FailInsertsInto("outbox");

        FluentActions.Invoking(() => Service<IApplyPayment>().Execute(new IApplyPayment.Command(
                loan.Id, PaymentId.NewId(), new Money(100.00m, Currency.GetInstance("EUR")))))
            .Should().Throw<Exception>().WithMessage("*forced failure*");

        _db.Count("SELECT count(*) FROM installments WHERE loan_id = $1 AND (principal_paid > 0 OR interest_paid > 0)", loan.Id.Value).Should().Be(0);
        _db.Count("SELECT version FROM loans WHERE id = $1", loan.Id.Value).Should().Be(1);
        _db.Count("SELECT count(*) FROM outbox").Should().Be(outboxBefore);
    }

    [Fact]
    public void a_successful_command_writes_loan_and_events_together()
    {
        long outboxBefore = _db.Count("SELECT count(*) FROM outbox");

        Loan loan = Originate();

        _db.Count("SELECT count(*) FROM loans WHERE id = $1", loan.Id.Value).Should().Be(1);
        _db.Count("SELECT count(*) FROM installments WHERE loan_id = $1", loan.Id.Value).Should().Be(3);
        _db.Count("SELECT count(*) FROM outbox WHERE aggregate_id = $1 AND published_at IS NULL", loan.Id.Value).Should().Be(1);
        _db.Count("SELECT count(*) FROM outbox").Should().Be(outboxBefore + 1);
    }
}
