using FluentAssertions;
using LoanServicing.Loans.Application.Port.In;
using LoanServicing.Loans.Application.Service;
using LoanServicing.Loans.Domain.Error;
using LoanServicing.Loans.Domain.Model;
using static LoanServicing.Loans.Adapter.Persistence.Tests.PersistenceFixtures;

namespace LoanServicing.Loans.Adapter.Persistence.Tests;

[Collection(PostgresCollection.Name)]
public sealed class PostgresLoanRepositoryTest
{
    private readonly PostgresFixture _pg;
    private readonly PostgresLoanRepository _repository;

    public PostgresLoanRepositoryTest(PostgresFixture pg)
    {
        _pg = pg;
        _repository = new PostgresLoanRepository(pg.Db, TimeProvider.System);
        pg.EmptyTables();
    }

    [Fact]
    public void MigrationsCreateTheTables()
    {
        var tables = _pg.Db.Query(
            "SELECT table_name FROM information_schema.tables WHERE table_schema = 'public' ORDER BY table_name",
            r => r.GetString(0));

        // DbUp journals in schemaversions where Flyway used flyway_schema_history.
        tables.Should().Contain(["loans", "installments", "outbox", "idempotency_keys", "schemaversions"]);
    }

    [Fact]
    public void SaveThenLoadRoundTripsTheAggregate()
    {
        var loan = DraftLoan();
        loan.Activate(new DateOnly(2029, 12, 1));
        loan.ApplyPayment(new PaymentId(Guid.NewGuid()), new Money(100.25m, Eur), new DateOnly(2030, 1, 2));

        _repository.Save(loan);
        var loaded = _repository.FindById(loan.Id)!;

        loaded.Should().Be(loan);
        loaded.Borrower.Should().Be(loan.Borrower);
        loaded.Principal.Should().Be(loan.Principal);
        loaded.Rate.Should().Be(loan.Rate);
        loaded.Term.Should().Be(loan.Term);
        loaded.State.Should().Be(new LoanState.Active(new DateOnly(2029, 12, 1)));
        loaded.Schedule.Should().Be(loan.Schedule);
        loaded.OutstandingBalance.Should().Be(loan.OutstandingBalance);
        loaded.PullEvents().Should().BeEmpty();
    }

    [Fact]
    public void UnknownLoanIsAbsent() => _repository.FindById(DraftLoan().Id).Should().BeNull();

    [Fact]
    public void VersionStartsAtOneAndGrowsByOnePerSave()
    {
        var loan = DraftLoan();
        loan.Version.Should().Be(0);

        _repository.Save(loan);
        loan.Version.Should().Be(1);

        loan.Activate(new DateOnly(2029, 12, 1));
        _repository.Save(loan);

        loan.Version.Should().Be(2);
        _repository.FindById(loan.Id)!.Version.Should().Be(2);
    }

    [Fact]
    public void OnlyChangedInstallmentsAreRewritten()
    {
        var loan = DraftLoan();
        _repository.Save(loan);
        loan.Activate(new DateOnly(2029, 12, 1));
        loan.ApplyPayment(new PaymentId(Guid.NewGuid()), new Money(50m, Eur), new DateOnly(2030, 1, 2));
        _repository.Save(loan);

        _pg.Count("installments").Should().Be(12);
        _repository.FindById(loan.Id)!.Schedule.Should().Be(loan.Schedule);
    }

    [Fact]
    public void SaveFromAStaleCopyThrowsConcurrentModification()
    {
        var original = DraftLoan();
        _repository.Save(original);
        var first = _repository.FindById(original.Id)!;
        var stale = _repository.FindById(original.Id)!;
        first.Activate(new DateOnly(2029, 12, 1));
        _repository.Save(first);

        stale.Activate(new DateOnly(2029, 12, 2));

        var save = () => _repository.Save(stale);
        save.Should().Throw<ConcurrentModification>();
        _repository.FindById(original.Id)!.State.Should().Be(new LoanState.Active(new DateOnly(2029, 12, 1)));
    }

    [Fact]
    public void SavingANewLoanTwiceIsAConflict()
    {
        var loan = DraftLoan();
        _repository.Save(loan);

        var duplicate = Loan.Originate(loan.Id, loan.Borrower, loan.Principal, loan.Rate, loan.Term,
            new DateOnly(2030, 1, 1));

        var save = () => _repository.Save(duplicate);
        save.Should().Throw<ConcurrentModification>();
    }

    [Fact]
    public void AFailedSaveLeavesNoOutboxRow()
    {
        var loan = DraftLoan();
        _repository.Save(loan);
        var stale = _repository.FindById(loan.Id)!;
        var fresh = _repository.FindById(loan.Id)!;
        fresh.Activate(new DateOnly(2029, 12, 1));
        _repository.Save(fresh);
        var outboxBefore = _pg.Count("outbox");

        var publisher = new OutboxWriter(_pg.Db, TimeProvider.System, Serializer());
        stale.Activate(new DateOnly(2029, 12, 2));
        var work = () => _pg.Tx.Execute(() =>
        {
            _repository.Save(stale);
            publisher.Publish(stale.PullEvents());
        });

        work.Should().Throw<ConcurrentModification>();
        _pg.Count("outbox").Should().Be(outboxBefore);
    }

    [Fact]
    public void AFailedOutboxInsertMeansTheLoanIsNotSaved()
    {
        var failing = new OutboxWriter(_pg.Db, TimeProvider.System, new FailingSerializer());
        var service = new OriginateLoanService(_repository, failing);
        var command = new IOriginateLoan.Command(DraftLoan().Borrower, new Money(500m, Eur),
            new InterestRate(5m), new Term(6), new DateOnly(2030, 1, 1));

        var work = () => _pg.Tx.Execute(() => service.Originate(command));

        work.Should().Throw<InvalidOperationException>();
        _pg.Count("loans").Should().Be(0);
        _pg.Count("installments").Should().Be(0);
        _pg.Count("outbox").Should().Be(0);
    }

    [Fact]
    public void ASuccessfulCommandCommitsLoanAndOutboxTogether()
    {
        var writer = new OutboxWriter(_pg.Db, TimeProvider.System, Serializer());
        var loan = DraftLoan();

        _pg.Tx.Execute(() =>
        {
            _repository.Save(loan);
            writer.Publish(loan.PullEvents());
        });

        _pg.Count("loans").Should().Be(1);
        _pg.Count("outbox").Should().Be(1);
    }
}
