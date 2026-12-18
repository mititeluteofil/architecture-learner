namespace LoanServicing.PaymentsService.Adapter.Messaging;

/// <summary>A message that can never be processed, however often it is retried; it goes to the dead-letter topic.</summary>
public class MalformedMessageException : Exception
{
    public MalformedMessageException(string message) : base(message)
    {
    }

    public MalformedMessageException(string message, Exception? cause) : base(message, cause)
    {
    }
}
