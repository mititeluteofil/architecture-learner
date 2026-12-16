package dev.architecturelearner.loanservicing.loan.domain.model;

import java.util.List;
import java.util.Objects;

/** Result of a payment (ADR-0026): the part applied, the excess to refund, and the per-installment lines. */
public record PaymentApplication(PaymentId paymentId, Money applied, Money excess,
                                 List<InstallmentAllocation> lines) {

    public PaymentApplication {
        Objects.requireNonNull(paymentId, "paymentId");
        Objects.requireNonNull(applied, "applied");
        Objects.requireNonNull(excess, "excess");
        lines = List.copyOf(lines);
    }
}
