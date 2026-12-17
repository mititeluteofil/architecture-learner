package dev.architecturelearner.loanservicing.payments.adapter.messaging;

/** A message that can never be processed, however often it is retried; it goes to the dead-letter topic. */
public class MalformedMessageException extends RuntimeException {

    public MalformedMessageException(String message, Throwable cause) {
        super(message, cause);
    }

    public MalformedMessageException(String message) {
        super(message);
    }
}
