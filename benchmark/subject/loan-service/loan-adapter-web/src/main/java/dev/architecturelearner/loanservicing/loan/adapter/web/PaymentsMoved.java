package dev.architecturelearner.loanservicing.loan.adapter.web;

/** The loan payment endpoint was moved to payments-service (ADR-0022); answered with 410. */
public final class PaymentsMoved extends RuntimeException {

    public static final String CODE = "payments-moved";
    public static final String PAYMENTS_ENDPOINT = "POST /v1/payments";

    public PaymentsMoved() {
        super("Payments are taken by payments-service: use " + PAYMENTS_ENDPOINT + " with the loanId in the body");
    }
}
