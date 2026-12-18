package dev.architecturelearner.loanservicing.payments.application.port.out;

import dev.architecturelearner.loanservicing.payments.domain.model.Payment;
import dev.architecturelearner.loanservicing.payments.domain.model.PaymentId;

import java.util.Optional;

public interface PaymentRepository {

    Optional<Payment> findById(PaymentId id);

    /** Inserts or updates. */
    void save(Payment payment);
}
