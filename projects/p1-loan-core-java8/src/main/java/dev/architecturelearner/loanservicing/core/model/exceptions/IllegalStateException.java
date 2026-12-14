package dev.architecturelearner.loanservicing.core.model.exceptions;

import dev.architecturelearner.loanservicing.core.model.LoanStatus;

public class IllegalStateException extends RuntimeException {

    public static final String IS_NOT_ALLOWED = " is not allowed.";
    public static final String STATUS_TRANSITION = "Status transition from %s into %s";
    public static final String INVALID_VALUE = "Invalid value for %s";


    public IllegalStateException(String message) {
        super(message.concat(IS_NOT_ALLOWED) );
    }

    public IllegalStateException(String message, LoanStatus currentStatus) {
        super(String.format(message, currentStatus).concat(IS_NOT_ALLOWED));
    }

    public IllegalStateException(String message, String discriminator) {
        super(String.format(message, discriminator).concat(IS_NOT_ALLOWED));
    }

    public IllegalStateException(String message, LoanStatus initial, LoanStatus desired) {
        super(String.format(message, initial, desired).concat(IS_NOT_ALLOWED));
    }
}
