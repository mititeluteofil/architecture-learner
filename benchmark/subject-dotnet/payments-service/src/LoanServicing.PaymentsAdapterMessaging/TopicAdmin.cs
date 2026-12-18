using Confluent.Kafka;
using Confluent.Kafka.Admin;
using Microsoft.Extensions.Logging;

namespace LoanServicing.PaymentsAdapterMessaging;

/// <summary>
/// Creates the topics before anything uses them: a send to a missing topic would make the broker create it with one
/// partition (the <c>NewTopic</c> beans of Spring Kafka's admin).
/// </summary>
internal static class TopicAdmin
{
    private const int Attempts = 5;

    internal static async Task Ensure(MessagingSettings settings, IReadOnlyList<TopicSpecification> topics, ILogger log, CancellationToken stoppingToken)
    {
        if (!settings.AdminAutoCreate)
        {
            return;
        }

        using IAdminClient admin = new AdminClientBuilder(new AdminClientConfig { BootstrapServers = settings.BootstrapServers }).Build();
        for (int attempt = 1; attempt <= Attempts && !stoppingToken.IsCancellationRequested; attempt++)
        {
            try
            {
                await admin.CreateTopicsAsync(topics);
                return;
            }
            catch (CreateTopicsException e) when (e.Results.All(r => r.Error.Code is ErrorCode.TopicAlreadyExists or ErrorCode.NoError))
            {
                return;
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                log.LogWarning(e, "Could not create topics {Topics} (attempt {Attempt} of {Max})",
                    string.Join(", ", topics.Select(t => t.Name)), attempt, Attempts);
                try
                {
                    await Task.Delay(TimeSpan.FromSeconds(2), stoppingToken);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
            }
        }
    }
}
