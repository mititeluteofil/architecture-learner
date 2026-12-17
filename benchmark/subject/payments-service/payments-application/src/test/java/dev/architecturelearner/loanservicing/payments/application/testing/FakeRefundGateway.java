package dev.architecturelearner.loanservicing.payments.application.testing;

import dev.architecturelearner.loanservicing.payments.application.port.out.RefundGateway;
import dev.architecturelearner.loanservicing.payments.domain.model.Money;

import java.util.ArrayList;
import java.util.List;
import java.util.UUID;

/** Issues nothing; remembers what it was asked and can be told to fail. */
public final class FakeRefundGateway implements RefundGateway {

    public final List<UUID> issued = new ArrayList<>();
    public RuntimeException failure;

    @Override
    public void issue(UUID refundId, UUID paymentId, Money amount) {
        if (failure != null) {
            throw failure;
        }
        issued.add(refundId);
    }
}
