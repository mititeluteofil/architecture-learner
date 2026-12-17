using FluentAssertions;
using LoanServicing.LoanService.Adapter.Persistence;
using LoanServicing.LoanService.Application.Port.Out;
using LoanServicing.LoanService.Domain.Model;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace LoanServicing.LoanService.Bootstrap.Tests;

/// <summary>
/// ADR-0019 over HTTP, against the real database: two payments to one loan both load version 1 and both try to save.
/// The barrier makes the race certain instead of likely.
/// </summary>
public sealed class ConcurrentModificationHttpTest : IClassFixture<WebApplicationFactory<Program>>, IDisposable
{
    /// <summary>While set, <c>FindById</c> waits here after loading, so concurrent requests hold the same version.</summary>
    private static volatile Barrier? _barrier;

    private sealed class RacingRepository(ILoanRepository inner) : ILoanRepository
    {
        public Loan? FindById(LoanId id)
        {
            var loan = inner.FindById(id);
            var barrier = _barrier;
            if (barrier is not null && !barrier.SignalAndWait(TimeSpan.FromSeconds(20)))
            {
                throw new InvalidOperationException("The other request never arrived");
            }

            return loan;
        }

        public void Save(Loan loan) => inner.Save(loan);
    }

    private readonly WebApplicationFactory<Program> _factory;
    private readonly ApiClient _api;
    private readonly LoanDatabase _db;

    public ConcurrentModificationHttpTest(WebApplicationFactory<Program> factory)
    {
        _factory = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddSingleton<ILoanRepository>(sp => new RacingRepository(sp.GetRequiredService<JdbcLoanRepository>()))));
        _api = new ApiClient(_factory.CreateClient());
        _db = _factory.Services.GetRequiredService<LoanDatabase>();
    }

    public void Dispose()
    {
        var barrier = Interlocked.Exchange(ref _barrier, null);
        barrier?.Dispose();
    }

    private async Task<(HttpResponseMessage A, HttpResponseMessage B)> Race(Func<Task<HttpResponseMessage>> a, Func<Task<HttpResponseMessage>> b)
    {
        _barrier = new Barrier(2);
        try
        {
            var first = Task.Run(a);
            var second = Task.Run(b);
            return (await first.WaitAsync(TimeSpan.FromSeconds(60)), await second.WaitAsync(TimeSpan.FromSeconds(60)));
        }
        finally
        {
            _barrier = null;
        }
    }

    [Fact]
    public async Task of_two_concurrent_payments_one_is_200_and_the_other_is_409_concurrent_modification()
    {
        var loan = await _api.Originate();
        ((int)(await _api.Activate(loan)).StatusCode).Should().Be(200);

        var (a, b) = await Race(
            () => _api.Pay(loan, Guid.NewGuid().ToString(), "50.00"),
            () => _api.Pay(loan, Guid.NewGuid().ToString(), "50.00"));

        new[] { (int)a.StatusCode, (int)b.StatusCode }.Should().BeEquivalentTo([200, 409]);
        var conflict = (int)a.StatusCode == 409 ? a : b;
        var problem = await ApiClient.Body(conflict);
        problem["code"]!.GetValue<string>().Should().Be("concurrent-modification");
        problem["type"]!.GetValue<string>().Should().Be("/problems/concurrent-modification");

        // Only the winner's payment exists: 50.00 paid, one PaymentApplied event.
        (await ApiClient.Body(await _api.Get(loan)))["outstanding"]!["amount"]!.GetValue<string>().Should().Be("1156.00");
        _db.Single(
            "SELECT count(*) FROM outbox WHERE aggregate_id = @id AND event_type = 'loan.PaymentApplied.v1'",
            rs => rs.GetInt64(0), ("id", ApiClient.IdOf(loan))).Should().Be(1);
    }

    [Fact]
    public async Task the_losing_request_can_be_retried_with_the_same_key()
    {
        var loan = await _api.Originate();
        await _api.Activate(loan);
        var keyA = Guid.NewGuid().ToString();
        var keyB = Guid.NewGuid().ToString();

        var (a, _) = await Race(() => _api.Pay(loan, keyA, "10.00"), () => _api.Pay(loan, keyB, "20.00"));

        var aLost = (int)a.StatusCode == 409;
        var retry = await _api.Pay(loan, aLost ? keyA : keyB, aLost ? "10.00" : "20.00");

        ((int)retry.StatusCode).Should().Be(200);
    }
}
