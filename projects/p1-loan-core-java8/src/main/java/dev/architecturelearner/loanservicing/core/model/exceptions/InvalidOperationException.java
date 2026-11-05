package dev.architecturelearner.loanservicing.core.model.exceptions;

import dev.architecturelearner.loanservicing.core.model.LoanStatus;

public class InvalidOperationException extends RuntimeException {

    /* Subtracting below zero is not allowed as the substraction might represent a payment from an account
    | to a loan account. You shall not be able to pay more than the Loan's total sum. so the bank won't need to reimburse
    | having an exception thrown means that even if the frontend won't allow it - if somehow a call would get through,
    \ the backend still don't allow this as a valid state */
    public static final String SUBTRACTING_BELOW_ZERO = "Subtracting below zero";
    public static final String NEGATIVE_AMOUNT = "A negative amount Money instance";
    public static final String LOAN_ID_VERSION = "A UUID version different than V7";
    public static final String IS_NOT_ALLOWED = " is not allowed.";
    public static final String PAYMENT_STATUS_FAILURE = "Processing a payment with status %s";

    public InvalidOperationException(String message) {
        super(message.concat(IS_NOT_ALLOWED) );
    }

    public InvalidOperationException(String message, LoanStatus currentStatus) {
        super(String.format(message, currentStatus).concat(IS_NOT_ALLOWED));
    }
}
