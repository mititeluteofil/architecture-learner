namespace LoanServicing.LoanAdapterMessaging;

/// <summary>A message that can never be handled, however often it is retried: it goes straight to the dead-letter topic.</summary>
internal sealed class MalformedCommand : Exception
{
    internal MalformedCommand(string message, Exception cause) : base(message, cause)
    {
    }
}
