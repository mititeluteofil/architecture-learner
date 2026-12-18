using FluentAssertions;
using LoanServicing.LoanApplication.Port.In;
using LoanServicing.LoanDomain.Model;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;

namespace LoanServicing.LoanBootstrap.Tests;

/// <summary>"Done when": killing the app between commit and publish loses no event.</summary>
public class CrashRecoveryTests
{
    private static async Task<WebApplication> Start(bool messaging)
    {
        WebApplication app = LoanServiceApplication.Create(
        [
            "--PORT=0",
            "--DATABASE_URL=" + TestPostgres.Url,
            "--loan.messaging.enabled=" + (messaging ? "true" : "false"),
            "--loan.outbox.relay.interval=PT0.1S",
            "--KAFKA_BOOTSTRAP_SERVERS=" + KafkaSupport.BootstrapServers,
        ]);
        await app.StartAsync();
        return app;
    }

    [Fact]
    public async Task an_event_committed_before_the_app_stopped_is_published_after_the_restart()
    {
        string loanId;
        // The first run commits the loan and its event, but its relay never runs: the app "dies" before publishing.
        WebApplication firstRun = await Start(messaging: false);
        try
        {
            Loan loan = firstRun.Services.GetRequiredService<IOriginateLoan>().Execute(new IOriginateLoan.Command(
                new BorrowerId(Guid.NewGuid()), new Money(800.00m, Currency.GetInstance("EUR")), InterestRate.OfPercent("9"), new Term(4),
                DateOnly.FromDateTime(DateTime.UtcNow).AddMonths(1)));
            loanId = loan.Id.ToString();
        }
        finally
        {
            await firstRun.StopAsync();
            await firstRun.DisposeAsync();
        }

        WebApplication secondRun = await Start(messaging: true);
        try
        {
            var received = KafkaSupport.Consume(records => records.Any(r => r.Message.Key == loanId), TimeSpan.FromSeconds(60));

            var mine = received.Where(r => r.Message.Key == loanId).ToList();
            mine.Should().HaveCount(1);
            KafkaSupport.Envelope(mine[0])["type"]!.GetValue<string>().Should().Be("loan.LoanOriginated.v1");
            KafkaSupport.Envelope(mine[0])["subject"]!.GetValue<string>().Should().Be(loanId);
        }
        finally
        {
            await secondRun.StopAsync();
            await secondRun.DisposeAsync();
        }
    }
}
