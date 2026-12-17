package dev.architecturelearner.loanservicing.loan.adapter.messaging;

/** A message that can never be handled, however often it is retried: it goes straight to the dead-letter topic. */
final class MalformedCommand extends RuntimeException {

    MalformedCommand(String message, Throwable cause) {
        super(message, cause);
    }
}
