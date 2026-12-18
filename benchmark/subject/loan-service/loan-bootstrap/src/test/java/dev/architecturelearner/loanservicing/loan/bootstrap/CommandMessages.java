package dev.architecturelearner.loanservicing.loan.bootstrap;

import java.time.Instant;
import java.time.LocalDate;
import java.util.UUID;

/** Builds {@code payments.ApplyPaymentToLoan.v1} envelopes the way payments-service sends them (ADR-0021). */
final class CommandMessages {

    private CommandMessages() {}

    static String applyPayment(UUID envelopeId, UUID commandId, UUID sagaId, UUID paymentId, String loanId,
                               String amount, String currency) {
        return """
                {"id":"%s","type":"payments.ApplyPaymentToLoan.v1","source":"/payments-service","subject":"%s",
                 "time":"%s","dataschema":"https://schemas.loan-servicing.example/events/payments/ApplyPaymentToLoan.v1.json",
                 "data":{"sagaId":"%s","commandId":"%s","paymentId":"%s","loanId":"%s",
                         "amount":{"amount":"%s","currency":"%s"},"receivedOn":"%s"}}
                """.formatted(envelopeId, loanId, Instant.now(), sagaId, commandId, paymentId, loanId, amount,
                currency, LocalDate.now());
    }
}
