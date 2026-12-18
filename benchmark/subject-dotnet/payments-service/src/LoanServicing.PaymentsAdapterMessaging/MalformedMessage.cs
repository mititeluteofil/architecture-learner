namespace LoanServicing.PaymentsAdapterMessaging;

/// <summary>A message that can never be handled, however often it is retried: it goes straight to the dead-letter topic.</summary>
internal sealed class MalformedMessage : Exception
{
    internal MalformedMessage(string message, Exception cause) : base(message, cause)
    {
    }
}
