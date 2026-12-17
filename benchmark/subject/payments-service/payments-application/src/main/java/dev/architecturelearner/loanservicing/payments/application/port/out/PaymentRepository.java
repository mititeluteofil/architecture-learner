package dev.architecturelearner.loanservicing.payments.application.port.out;

import dev.architecturelearner.loanservicing.payments.domain.model.Payment;
import dev.architecturelearner.loanservicing.payments.domain.model.PaymentId;

import java.util.Optional;

public interface PaymentRepository {

    /** Throws DuplicateIdempotencyKey if another request got there first with the same key. */
    void insert(Payment payment);

    Optional<Payment> findById(PaymentId id);

    Optional<Payment> findByIdempotencyKey(String key);
}
