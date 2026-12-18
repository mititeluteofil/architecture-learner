using FluentAssertions;
using LoanServicing.LoanApplication.Error;
using LoanServicing.LoanDomain.Model;

namespace LoanServicing.LoanAdapterPersistence.Tests;

public class JdbcLoanRepositoryTests
{
    private readonly JdbcClient _jdbc = PostgresSupport.Jdbc();
    private readonly TransactionTemplate _tx = PostgresSupport.Transaction();
    private readonly JdbcLoanRepository _repository;

    public JdbcLoanRepositoryTests()
    {
        _repository = new JdbcLoanRepository(_jdbc);
    }

    private void Save(Loan loan) => _tx.Execute(() => _repository.Save(loan));

    private Loan Load(LoanId id) => _repository.FindById(id) ?? throw new InvalidOperationException("no such loan");

    [Fact]
    public void migrations_create_the_specified_tables()
    {
        List<string> tables = _jdbc.Query(
            "SELECT table_name FROM information_schema.tables WHERE table_schema = 'public'", null, rs => rs.GetString(0));
        // DbUp keeps its journal in schemaversions where Flyway used flyway_schema_history.
        tables.Should().Contain(["loans", "installments", "outbox", "idempotency_keys", "schemaversions"]);
    }

    [Fact]
    public void all_five_states_round_trip()
    {
        Dictionary<Type, Loan> loans = new[] { LoanFixtures.Draft(), LoanFixtures.Active(), LoanFixtures.Delinquent(), LoanFixtures.PaidInFull(), LoanFixtures.Closed() }
            .ToDictionary(l => l.State.GetType());
        loans.Keys.Should().BeEquivalentTo([typeof(Draft), typeof(Active), typeof(Delinquent), typeof(PaidInFull), typeof(Closed)]);

        foreach (Loan original in loans.Values)
        {
            Save(original);
            Loan loaded = Load(original.Id);
            loaded.State.Should().Be(original.State);
            loaded.Borrower.Should().Be(original.Borrower);
            loaded.Principal.Should().Be(original.Principal);
            loaded.Rate.Should().Be(original.Rate);
            loaded.Term.Should().Be(original.Term);
            loaded.Schedule.Should().Be(original.Schedule);
        }

        loans[typeof(Delinquent)].State.Should().Be(new Delinquent(new DateOnly(2024, 3, 5), 33));
    }

    [Fact]
    public void whole_number_rates_come_back_without_padding()
    {
        Loan loan = LoanFixtures.Draft();
        var twelve = Loan.Originate(LoanId.NewId(), loan.Borrower, loan.Principal, InterestRate.OfPercent("12"), loan.Term, new DateOnly(2024, 2, 1));
        Save(twelve);

        Load(twelve.Id).Rate.AnnualPercent.ToString(global::System.Globalization.CultureInfo.InvariantCulture).Should().Be("12");
    }

    [Fact]
    public void a_missing_loan_is_null()
    {
        _repository.FindById(LoanId.NewId()).Should().BeNull();
    }

    [Fact]
    public void a_stale_save_throws_concurrent_modification()
    {
        Loan stored = LoanFixtures.Active();
        Save(stored);

        Loan first = Load(stored.Id);
        Loan second = Load(stored.Id);
        first.ApplyPayment(PaymentId.NewId(), LoanFixtures.EurAmount("100.00"), new DateOnly(2024, 1, 10));
        second.ApplyPayment(PaymentId.NewId(), LoanFixtures.EurAmount("50.00"), new DateOnly(2024, 1, 10));

        Save(first);
        FluentActions.Invoking(() => Save(second)).Should().Throw<ConcurrentModification>();
        // The loser changed nothing: the winner's payment is what is stored.
        Load(stored.Id).Schedule.Should().Be(first.Schedule);
    }

    [Fact]
    public void only_changed_installments_are_rewritten()
    {
        Loan stored = LoanFixtures.Active();
        Save(stored);
        Dictionary<int, string> before = RowVersions(stored.Id);

        Loan loan = Load(stored.Id);
        Installment first = loan.Schedule.Installments[0];
        loan.ApplyPayment(PaymentId.NewId(), first.InterestDue, new DateOnly(2024, 1, 10));
        Save(loan);
        Dictionary<int, string> after = RowVersions(stored.Id);

        after[1].Should().NotBe(before[1]);
        after[2].Should().Be(before[2]);
        after[3].Should().Be(before[3]);
        Load(stored.Id).Schedule.Should().Be(loan.Schedule);
    }

    private Dictionary<int, string> RowVersions(LoanId id) =>
        _jdbc.Query(
                "SELECT number, xmin::text AS x FROM installments WHERE loan_id = @id",
                p => p.Set("id", id.Value),
                rs => (Number: rs.GetInt32(0), Xmin: rs.GetString(1)))
            .ToDictionary(r => r.Number, r => r.Xmin);
}
