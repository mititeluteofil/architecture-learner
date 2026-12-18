package dev.architecturelearner.loanservicing.loan.web;

/** {@code POST /v1/loans/{id}/payments} moved to payments-service {@code POST /v1/payments}. */
class PaymentEndpointGone extends RuntimeException {

    static final String ALTERNATE = "/v1/payments";

    PaymentEndpointGone() {
        super("Payments are no longer applied through loan-service; send them to " + ALTERNATE);
    }
}
