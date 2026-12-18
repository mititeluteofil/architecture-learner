package dev.architecturelearner.loanservicing.loan.domain.model;

import java.util.List;
import java.util.Objects;

/** Result of {@link Loan#applyPayment}: amounts are in the loan's currency (ADR-0026). */
public record PaymentApplication(PaymentId paymentId, Money applied, Money excess,
                                 List<InstallmentAllocation> lines) {
    public PaymentApplication {
        Objects.requireNonNull(paymentId, "paymentId");
        Objects.requireNonNull(applied, "applied");
        Objects.requireNonNull(excess, "excess");
        lines = List.copyOf(lines);
    }
}
