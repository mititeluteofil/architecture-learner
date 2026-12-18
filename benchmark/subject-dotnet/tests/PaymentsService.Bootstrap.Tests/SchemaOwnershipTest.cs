using FluentAssertions;
using LoanServicing.LoanService.Adapter.Persistence;
using Npgsql;

namespace LoanServicing.PaymentsService.Bootstrap.Tests;

/// <summary>ADR-0022: separate schema and DB user on one server. Payments never reads loan tables, and the database enforces it.</summary>
public class SchemaOwnershipTest
{
    public SchemaOwnershipTest()
    {
        TestInfrastructure.Start();
        // The loan tables exist; idempotent, like the loan application's own migrations.
        LoanMigrations.Apply(TestInfrastructure.OwnerConnectionString(), TestInfrastructure.Migrations("loan"));
    }

    [Theory]
    [InlineData("public.loans")]
    [InlineData("public.installments")]
    [InlineData("public.outbox")]
    [InlineData("public.inbox")]
    public void payments_user_cannot_read_the_loan_tables(string table)
    {
        using var connection = TestInfrastructure.PaymentsConnection();
        using var command = new NpgsqlCommand("SELECT count(*) FROM " + table, connection);

        var act = () => command.ExecuteScalar();

        act.Should().Throw<PostgresException>().WithMessage("*permission denied*");
    }

    [Fact]
    public void the_owner_can_read_the_loan_tables_so_they_really_exist()
    {
        using var connection = TestInfrastructure.OwnerConnection();
        using var command = new NpgsqlCommand("SELECT count(*) FROM public.loans", connection);

        command.ExecuteScalar().Should().NotBeNull();
    }

    [Fact]
    public async Task payments_runs_migrations_and_its_queries_in_its_own_schema_as_its_own_user()
    {
        var app = PaymentsServiceApplication.Build(["--PORT=0"]);
        try
        {
            await app.StartAsync();
            DatabaseUrl.ConnectionString(app.Configuration).Should().Contain("Username=\"payments_user\"");
        }
        finally
        {
            await app.StopAsync();
            await app.DisposeAsync();
        }

        using var connection = TestInfrastructure.PaymentsConnection();
        foreach (var table in new[] { "payments", "payment_sagas", "refunds", "outbox", "inbox", "idempotency_keys", "loan_view" })
        {
            using var command = new NpgsqlCommand("SELECT count(*) FROM payments." + table, connection);
            command.ExecuteScalar().Should().NotBeNull(table);
        }
    }
}
