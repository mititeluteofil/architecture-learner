package dev.architecturelearner.loanservicing.core.model.exceptions;

public class CurrencyMismatchException extends RuntimeException {
    private static final String DEFAULT_MESSAGE = "Different currency operations are not allowed.";

    public CurrencyMismatchException(String message) {
        super(message);
    }

    public CurrencyMismatchException() {
        super(DEFAULT_MESSAGE);
    }
}
