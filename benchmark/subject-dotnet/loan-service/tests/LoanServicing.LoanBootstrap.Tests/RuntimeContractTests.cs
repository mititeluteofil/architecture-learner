using FluentAssertions;
using LoanServicing.LoanApplication.Port.Out;
using LoanServicing.LoanAdapterMessaging;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;

namespace LoanServicing.LoanBootstrap.Tests;

/// <summary>.NET only: the wiring choices that Spring Boot made implicitly.</summary>
public class RuntimeContractTests
{
    [Theory]
    [InlineData(null, 8080)]
    [InlineData("", 8080)]
    [InlineData("5081", 5081)]
    [InlineData("0", 0)]
    [InlineData("65535", 65535)]
    public void port_is_the_port_variable_and_8080_without_it(string? value, int expected)
    {
        ListenPort.Resolve(value).Should().Be(expected);
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("65536")]
    [InlineData("-1")]
    [InlineData("80 80")]
    public void a_port_that_is_not_a_port_is_refused(string value)
    {
        FluentActions.Invoking(() => ListenPort.Resolve(value)).Should().Throw<ArgumentException>();
    }

    [Fact]
    public async Task the_app_listens_on_all_interfaces_on_the_port_variable()
    {
        await using WebApplication app = LoanServiceApplication.Create(["--PORT=5099"]);
        app.Configuration["urls"].Should().Be("http://*:5099");

        await using WebApplication defaults = LoanServiceApplication.Create([]);
        defaults.Configuration["urls"].Should().Be("http://*:8080");
    }

    [Fact]
    public void the_clock_is_utc_so_today_does_not_depend_on_the_machine()
    {
        var clock = new UtcClock();

        clock.LocalTimeZone.Should().Be(TimeZoneInfo.Utc);
        clock.GetLocalNow().Offset.Should().Be(TimeSpan.Zero);
        clock.GetLocalNow().UtcDateTime.Should().BeCloseTo(DateTime.UtcNow, TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task the_use_cases_are_singletons_on_the_jdbc_adapters_with_a_24_hour_idempotency_ttl()
    {
        await using WebApplication app = LoanServiceApplication.Create([]);

        app.Services.GetRequiredService<TimeProvider>().Should().BeOfType<UtcClock>();
        app.Services.GetRequiredService<ILoanRepository>().GetType().Name.Should().Be("JdbcLoanRepository");
        app.Services.GetRequiredService<IIdempotencyStore>().GetType().Name.Should().Be("JdbcIdempotencyStore");
        app.Services.GetRequiredService<IIdempotencyStore>().Should().BeSameAs(app.Services.GetRequiredService<IIdempotencyStore>());
        LoanSettings.IdempotencyTimeToLive(app.Configuration).Should().Be(TimeSpan.FromHours(24));
    }

    [Fact]
    public async Task the_settings_have_the_defaults_of_the_runtime_contract_and_accept_both_spellings()
    {
        await using WebApplication defaults = LoanServiceApplication.Create([]);
        MessagingSettings standard = LoanSettings.Messaging(defaults.Configuration);
        standard.Should().Be(new MessagingSettings(true, "localhost:9092", TimeSpan.FromMilliseconds(500), TimeSpan.FromHours(1),
            "loan-service", TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(30), 5, true, true));

        await using WebApplication custom = LoanServiceApplication.Create(
            ["--LOAN_MESSAGING_ENABLED=false", "--loan.outbox.relay.interval=PT2S", "--LOAN_OUTBOX_JANITOR_INTERVAL=PT5M", "--KAFKA_BOOTSTRAP_SERVERS=kafka:9092",
                "--loan.messaging.commands.group-id=other", "--LOAN_MESSAGING_RETRY_INITIAL_INTERVAL=PT0.05S", "--loan.messaging.retry.max-interval=PT0.2S",
                "--loan.messaging.retry.attempts=3", "--spring.kafka.admin.auto-create=false", "--spring.kafka.listener.auto-startup=false"]);
        LoanSettings.Messaging(custom.Configuration).Should().Be(new MessagingSettings(false, "kafka:9092", TimeSpan.FromSeconds(2), TimeSpan.FromMinutes(5),
            "other", TimeSpan.FromMilliseconds(50), TimeSpan.FromMilliseconds(200), 3, false, false));
    }
}
