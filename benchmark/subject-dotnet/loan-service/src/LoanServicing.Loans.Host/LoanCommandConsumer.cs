using LoanServicing.Loans.Adapter.Messaging;

namespace LoanServicing.Loans.Host;

/// <summary>
/// Runs the <c>loan.commands.v1</c> consumer (group <c>loan-service</c>) on a dedicated thread. Only started when
/// <c>Loan:Consumer:Enabled</c> is true (the default), like Spring's <c>autoStartup</c>.
/// </summary>
public sealed class LoanCommandConsumer(LoanCommandListener listener, IConfiguration configuration,
    ILogger<LoanCommandConsumer> log) : BackgroundService
{
    internal const string GroupId = "loan-service";

    protected override Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var bootstrap = configuration["KAFKA_BOOTSTRAP_SERVERS"] ?? "localhost:9092";
        var loop = new KafkaConsumerLoop(bootstrap, GroupId, KafkaTopics.LoanCommandsName, listener.OnCommand, log);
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
                log.LogError(e, "The loan command consumer stopped");
                completion.SetException(e);
            }
        })
        {
            IsBackground = true,
            Name = "loan-command-consumer",
        };
        thread.Start();
        return completion.Task;
    }
}
