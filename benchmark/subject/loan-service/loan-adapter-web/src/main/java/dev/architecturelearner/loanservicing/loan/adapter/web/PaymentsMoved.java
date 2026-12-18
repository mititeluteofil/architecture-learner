package dev.architecturelearner.loanservicing.loan.adapter.web;

/** The removed {@code POST /v1/loans/{id}/payments} was called; payments-service owns payment intake (ADR-0022). */
final class PaymentsMoved extends RuntimeException {

    PaymentsMoved() {
        super("Payments are taken by payments-service: use POST /v1/payments");
    }
}
