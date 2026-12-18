package dev.architecturelearner.loanservicing.payments.application.testing;

import dev.architecturelearner.loanservicing.payments.application.port.out.RefundRequests;
import dev.architecturelearner.loanservicing.payments.domain.model.Money;

import java.util.ArrayList;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Map;
import java.util.UUID;

public final class InMemoryRefundRequests implements RefundRequests {

    private final Map<UUID, Refund> requested = new LinkedHashMap<>();
    private final List<UUID> issued = new ArrayList<>();

    @Override
    public void request(UUID refundId, UUID paymentId, UUID sagaId, Money amount) {
        requested.putIfAbsent(refundId, new Refund(refundId, paymentId, sagaId, amount, 0));
    }

    @Override
    public List<Refund> lockRequested(int limit) {
        return requested.values().stream().limit(limit).toList();
    }

    @Override
    public void markIssued(UUID refundId) {
        requested.remove(refundId);
        issued.add(refundId);
    }

    @Override
    public void recordFailure(UUID refundId) {
        Refund refund = requested.get(refundId);
        requested.put(refundId, new Refund(refund.id(), refund.paymentId(), refund.sagaId(), refund.amount(),
                refund.attempts() + 1));
    }

    public List<Refund> pending() {
        return List.copyOf(requested.values());
    }

    public List<UUID> issued() {
        return List.copyOf(issued);
    }
}
