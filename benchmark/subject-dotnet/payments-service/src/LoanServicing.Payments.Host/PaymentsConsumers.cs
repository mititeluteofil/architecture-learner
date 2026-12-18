using LoanServicing.Payments.Adapter.Messaging;

namespace LoanServicing.Payments.Host;

/// <summary>
/// Runs the <c>loan.replies.v1</c> and <c>loan.events.v1</c> consumers (group <c>payments-service</c>), one loop on
/// a dedicated thread each. Only registered when <c>Payments:Consumer:Enabled</c> is true (the default), like
/// Spring's <c>autoStartup</c>.
/// </summary>
public sealed class PaymentsConsumers(LoanReplyListener replies, LoanEventListener events, IConfiguration configuration,
    ILogger<PaymentsConsumers> log) : BackgroundService
{
    internal const string GroupId = "payments-service";

    protected override Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var bootstrap = configuration["KAFKA_BOOTSTRAP_SERVERS"] ?? "localhost:9092";
        return Task.WhenAll(
            Start(new KafkaConsumerLoop(bootstrap, GroupId, KafkaTopics.LoanReplies, replies.OnReply, log),
                "payments-reply-consumer", stoppingToken),
            Start(new KafkaConsumerLoop(bootstrap, GroupId, KafkaTopics.LoanEvents, events.OnEvent, log),
                "payments-event-consumer", stoppingToken));
    }

    private Task Start(KafkaConsumerLoop loop, string name, CancellationToken stoppingToken)
    {
        var completion = new TaskCompletionSource();
        var thread = new Thread(() =>
        {
            try
            {
                loop.Run(stoppingToken);
                completion.SetResult();
            }
            catch (Exception e)
            {
                log.LogError(e, "The consumer {Name} stopped", name);
                completion.SetException(e);
            }
        })
        {
            IsBackground = true,
            Name = name,
        };
        thread.Start();
        return completion.Task;
    }
}
