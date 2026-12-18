using Confluent.Kafka;
using FluentAssertions;
using LoanServicing.LoanApplication.Error;
using LoanServicing.LoanApplication.Port.In;
using LoanServicing.LoanDomain.Model;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace LoanServicing.LoanBootstrap.Tests;

/// <summary>
/// A failure that may pass (ADR-0024: <c>ConcurrentModification</c>, transient database errors) is retried with
/// backoff, five attempts in all, and only then dead-lettered.
/// </summary>
public sealed class LoanCommandsListenerRetryTests : IDisposable
{
    private readonly IHandleApplyPaymentCommand _handler = Substitute.For<IHandleApplyPaymentCommand>();
    private readonly LoanServiceFactory _factory;

    public LoanCommandsListenerRetryTests()
    {
        _factory = new LoanServiceFactory(
            new Dictionary<string, string>
            {
                ["loan.messaging.enabled"] = "true",
                ["loan.messaging.retry.initial-interval"] = "PT0.05S",
                ["loan.messaging.retry.max-interval"] = "PT0.2S",
                ["loan.messaging.retry.attempts"] = "5",
                ["KAFKA_BOOTSTRAP_SERVERS"] = KafkaSupport.BootstrapServers,
            },
            services => services.AddSingleton(_handler));
        // The host starts, and so the consumer with it, once the first client is made.
        _factory.CreateClient().Dispose();
    }

    public void Dispose() => _factory.Dispose();

    [Fact]
    public void a_retryable_failure_is_tried_five_times_then_dead_lettered()
    {
        LoanId loan = LoanId.NewId();
        _handler.When(h => h.Handle(Arg.Any<IHandleApplyPaymentCommand.Command>()))
            .Do(_ => throw new ConcurrentModification(loan));
        string message = CommandMessages.ApplyPayment(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            loan.ToString(), "100.00", "EUR");
        KafkaSupport.Send("loan.commands.v1", loan.ToString(), message);

        List<ConsumeResult<string, string>> dead = KafkaSupport.Consume("loan.commands.v1.dlt",
            records => records.Any(r => r.Message.Value == message), TimeSpan.FromSeconds(60));

        dead.Should().Contain(r => r.Message.Value == message);
        _handler.ReceivedCalls().Count(call => call.GetMethodInfo().Name == nameof(IHandleApplyPaymentCommand.Handle)
            && ((IHandleApplyPaymentCommand.Command)call.GetArguments()[0]!).LoanId == loan).Should().Be(5);
    }
}
