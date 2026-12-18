package dev.architecturelearner.loanservicing.payments.domain.error;

import java.util.Objects;
import java.util.UUID;

/** No payment exists for the given id. */
public final class PaymentNotFound extends PaymentsException {

    public static final String CODE = "payment-not-found";

    private final UUID paymentId;

    public PaymentNotFound(UUID paymentId) {
        super("Payment not found: " + paymentId);
        this.paymentId = Objects.requireNonNull(paymentId, "paymentId");
    }

    public UUID paymentId() {
        return paymentId;
    }

    @Override
    public String code() {
        return CODE;
    }
}
