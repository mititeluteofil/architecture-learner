package dev.architecturelearner.loanservicing.payments.adapter.messaging;

/** A message that can never be handled, however often it is retried: it goes straight to the dead-letter topic. */
final class MalformedMessage extends RuntimeException {

    MalformedMessage(String message, Throwable cause) {
        super(message, cause);
    }
}
