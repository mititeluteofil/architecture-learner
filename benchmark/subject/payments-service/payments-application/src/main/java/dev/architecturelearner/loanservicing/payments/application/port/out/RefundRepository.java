package dev.architecturelearner.loanservicing.payments.application.port.out;

import dev.architecturelearner.loanservicing.payments.domain.model.PaymentId;
import dev.architecturelearner.loanservicing.payments.domain.model.Refund;

import java.util.Optional;

public interface RefundRepository {

    Optional<Refund> findByPayment(PaymentId paymentId);

    /** Inserts or updates. */
    void save(Refund refund);
}
