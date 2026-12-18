namespace LoanServicing.Payments.Adapter.Messaging;

/// <summary>A message that can never be processed, however often it is retried; it goes straight to the dead-letter topic.</summary>
public sealed class MalformedMessageException(string message, Exception? cause = null)
    : Exception(message, cause);
