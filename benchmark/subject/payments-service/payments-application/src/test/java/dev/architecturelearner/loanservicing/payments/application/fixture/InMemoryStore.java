package dev.architecturelearner.loanservicing.payments.application.fixture;

import dev.architecturelearner.loanservicing.payments.application.port.out.LoanViewRepository;
import dev.architecturelearner.loanservicing.payments.application.port.out.PaymentRepository;
import dev.architecturelearner.loanservicing.payments.application.port.out.RefundRepository;
import dev.architecturelearner.loanservicing.payments.application.port.out.SagaRepository;
import dev.architecturelearner.loanservicing.payments.domain.error.DuplicateIdempotencyKey;
import dev.architecturelearner.loanservicing.payments.domain.error.SagaConcurrentModification;
import dev.architecturelearner.loanservicing.payments.domain.model.LoanId;
import dev.architecturelearner.loanservicing.payments.domain.model.LoanView;
import dev.architecturelearner.loanservicing.payments.domain.model.Payment;
import dev.architecturelearner.loanservicing.payments.domain.model.PaymentId;
import dev.architecturelearner.loanservicing.payments.domain.model.Refund;
import dev.architecturelearner.loanservicing.payments.domain.model.RefundId;
import dev.architecturelearner.loanservicing.payments.domain.model.RefundStatus;
import dev.architecturelearner.loanservicing.payments.domain.model.SagaId;
import dev.architecturelearner.loanservicing.payments.domain.saga.PaymentAllocationSaga;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaState;

import java.time.Instant;
import java.util.Comparator;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Map;
import java.util.Optional;

/** All the repositories in memory, with the optimistic version check the JDBC saga repository has. */
public final class InMemoryStore implements PaymentRepository, SagaRepository, RefundRepository, LoanViewRepository {

    public final Map<PaymentId, Payment> payments = new LinkedHashMap<>();
    public final Map<SagaId, PaymentAllocationSaga> sagas = new LinkedHashMap<>();
    public final Map<RefundId, Refund> refunds = new LinkedHashMap<>();
    public final Map<LoanId, LoanView> views = new LinkedHashMap<>();

    @Override
    public void insert(Payment payment) {
        if (findByIdempotencyKey(payment.idempotencyKey()).isPresent()) {
            throw new DuplicateIdempotencyKey(payment.idempotencyKey());
        }
        payments.put(payment.id(), payment);
    }

    @Override
    public Optional<Payment> findById(PaymentId id) {
        return Optional.ofNullable(payments.get(id));
    }

    @Override
    public Optional<Payment> findByIdempotencyKey(String key) {
        return payments.values().stream().filter(p -> p.idempotencyKey().equals(key)).findFirst();
    }

    @Override
    public void insert(PaymentAllocationSaga saga) {
        sagas.put(saga.id(), saga);
    }

    @Override
    public void update(PaymentAllocationSaga saga) {
        PaymentAllocationSaga stored = sagas.get(saga.id());
        if (stored == null || stored.version() != saga.version()) {
            throw new SagaConcurrentModification(saga.id().toString(), saga.version());
        }
        sagas.put(saga.id(), saga.withVersion(saga.version() + 1));
    }

    @Override
    public Optional<PaymentAllocationSaga> findById(SagaId id) {
        return Optional.ofNullable(sagas.get(id));
    }

    @Override
    public Optional<PaymentAllocationSaga> findByPaymentId(PaymentId paymentId) {
        return sagas.values().stream().filter(s -> s.paymentId().equals(paymentId)).findFirst();
    }

    @Override
    public List<SagaId> findDue(Instant now, int limit) {
        return sagas.values().stream()
            .filter(s -> s.state() instanceof SagaState.AwaitingLoan && s.deadline() != null
                && !s.deadline().isAfter(now))
            .sorted(Comparator.comparing(PaymentAllocationSaga::deadline)).limit(limit)
            .map(PaymentAllocationSaga::id).toList();
    }

    @Override
    public void insertIfAbsent(Refund refund) {
        refunds.putIfAbsent(refund.id(), refund);
    }

    @Override
    public List<Refund> findPending(int limit) {
        return refunds.values().stream().filter(r -> r.status() == RefundStatus.PENDING).limit(limit).toList();
    }

    @Override
    public List<Refund> findForPayment(PaymentId paymentId) {
        return refunds.values().stream().filter(r -> r.paymentId().equals(paymentId)).toList();
    }

    @Override
    public boolean markIssued(RefundId id, Instant at) {
        Refund refund = refunds.get(id);
        if (refund == null || refund.status() != RefundStatus.PENDING) {
            return false;
        }
        refunds.put(id, new Refund(refund.id(), refund.paymentId(), refund.sagaId(), refund.amount(), refund.cause(),
            RefundStatus.ISSUED, refund.attempts() + 1, null, refund.createdAt(), at));
        return true;
    }

    @Override
    public void recordFailure(RefundId id, String error) {
        Refund refund = refunds.get(id);
        refunds.put(id, new Refund(refund.id(), refund.paymentId(), refund.sagaId(), refund.amount(), refund.cause(),
            refund.status(), refund.attempts() + 1, error, refund.createdAt(), refund.issuedAt()));
    }

    @Override
    public void upsert(LoanId loanId, String currency, String state, Instant at) {
        LoanView old = views.get(loanId);
        if (old != null && old.updatedAt().isAfter(at)) {
            return;
        }
        views.put(loanId, new LoanView(loanId, currency != null ? currency : old == null ? null : old.currency(), state,
            at));
    }

    @Override
    public Optional<LoanView> find(LoanId loanId) {
        return Optional.ofNullable(views.get(loanId));
    }
}
