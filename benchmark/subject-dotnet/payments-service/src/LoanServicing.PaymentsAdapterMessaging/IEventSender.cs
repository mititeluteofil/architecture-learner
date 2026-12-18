namespace LoanServicing.PaymentsAdapterMessaging;

/// <summary>Sends one record and returns only once the broker has acknowledged it.</summary>
public interface IEventSender
{
    void Send(string topic, string key, string value);
}
