package dev.architecturelearner.loanservicing.payments.application.testing;

import dev.architecturelearner.loanservicing.payments.application.error.ConcurrentModification;
import dev.architecturelearner.loanservicing.payments.application.port.out.Inbox;
import dev.architecturelearner.loanservicing.payments.application.port.out.LoanViews;
import dev.architecturelearner.loanservicing.payments.application.port.out.PaymentMessagePublisher;
import dev.architecturelearner.loanservicing.payments.application.port.out.PaymentRepository;
import dev.architecturelearner.loanservicing.payments.application.port.out.RefundGateway;
import dev.architecturelearner.loanservicing.payments.application.port.out.RefundRepository;
import dev.architecturelearner.loanservicing.payments.application.port.out.SagaAlerts;
import dev.architecturelearner.loanservicing.payments.application.port.out.SagaRepository;
import dev.architecturelearner.loanservicing.payments.application.port.out.UnitOfWork;
import dev.architecturelearner.loanservicing.payments.domain.model.LoanId;
import dev.architecturelearner.loanservicing.payments.domain.model.Payment;
import dev.architecturelearner.loanservicing.payments.domain.model.PaymentId;
import dev.architecturelearner.loanservicing.payments.domain.model.Refund;
import dev.architecturelearner.loanservicing.payments.domain.model.Saga;
import dev.architecturelearner.loanservicing.payments.domain.model.SagaId;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaState;
import dev.architecturelearner.loanservicing.payments.domain.saga.Step;

import java.time.Clock;
import java.time.Duration;
import java.time.Instant;
import java.time.ZoneOffset;
import java.util.ArrayList;
import java.util.Currency;
import java.util.HashMap;
import java.util.HashSet;
import java.util.List;
import java.util.Map;
import java.util.Optional;
import java.util.Set;
import java.util.UUID;
import java.util.function.Supplier;

/** In-memory adapters for the use-case tests: no database, no broker. */
public final class Fakes {

    private Fakes() {}

    /** A clock the test moves forward. */
    public static final class MutableClock extends Clock {
        private Instant now = Instant.parse("2030-01-10T10:00:00Z");

        public void advance(Duration duration) {
            now = now.plus(duration);
        }

        @Override
        public ZoneOffset getZone() {
            return ZoneOffset.UTC;
        }

        @Override
        public Clock withZone(java.time.ZoneId zone) {
            return this;
        }

        @Override
        public Instant instant() {
            return now;
        }
    }

    public static final class InMemoryPayments implements PaymentRepository {
        public final Map<PaymentId, Payment> rows = new HashMap<>();

        @Override
        public Optional<Payment> findById(PaymentId id) {
            return Optional.ofNullable(rows.get(id));
        }

        @Override
        public void save(Payment payment) {
            rows.put(payment.id(), payment);
        }
    }

    /** Checks the version like the table does: an update from a stale copy fails. */
    public static final class InMemorySagas implements SagaRepository {
        public final Map<SagaId, Saga> rows = new HashMap<>();

        @Override
        public void insert(Saga saga) {
            rows.put(saga.id(), saga);
        }

        @Override
        public Optional<Saga> findByPaymentId(PaymentId paymentId) {
            return rows.values().stream().filter(s -> s.paymentId().equals(paymentId)).findFirst();
        }

        @Override
        public Optional<Saga> lockById(SagaId id) {
            return Optional.ofNullable(rows.get(id));
        }

        @Override
        public void update(Saga saga) {
            Saga stored = rows.get(saga.id());
            if (stored == null || stored.version() != saga.version()) {
                throw new ConcurrentModification(saga.id());
            }
            rows.put(saga.id(), new Saga(saga.id(), saga.paymentId(), saga.state(), saga.deadline(),
                    saga.version() + 1));
        }

        @Override
        public List<SagaId> findDueAwaitingLoan(Instant now, int limit) {
            return due(SagaState.AwaitingLoan.class, now);
        }

        @Override
        public List<SagaId> findDueRefunds(Instant now, int limit) {
            return due(SagaState.RefundPending.class, now);
        }

        private List<SagaId> due(Class<? extends SagaState> type, Instant now) {
            return rows.values().stream().filter(s -> type.isInstance(s.state()) && s.isDue(now)).map(Saga::id)
                    .toList();
        }

        public Saga only() {
            return rows.values().iterator().next();
        }
    }

    public static final class InMemoryRefunds implements RefundRepository {
        public final Map<PaymentId, Refund> rows = new HashMap<>();

        @Override
        public Optional<Refund> findByPayment(PaymentId paymentId) {
            return Optional.ofNullable(rows.get(paymentId));
        }

        @Override
        public void save(Refund refund) {
            rows.put(refund.paymentId(), refund);
        }
    }

    public static final class RecordingPublisher implements PaymentMessagePublisher {
        public final List<PaymentMessage> messages = new ArrayList<>();

        @Override
        public void publish(PaymentMessage message) {
            messages.add(message);
        }

        public <T extends PaymentMessage> List<T> ofType(Class<T> type) {
            return messages.stream().filter(type::isInstance).map(type::cast).toList();
        }
    }

    public static final class InMemoryInbox implements Inbox {
        public final Set<UUID> seen = new HashSet<>();

        @Override
        public boolean firstTime(UUID messageId) {
            return seen.add(messageId);
        }
    }

    public static final class InMemoryLoanViews implements LoanViews {
        public final Map<LoanId, LoanView> rows = new HashMap<>();

        @Override
        public Optional<LoanView> find(LoanId loanId) {
            return Optional.ofNullable(rows.get(loanId));
        }

        @Override
        public boolean upsert(LoanId loanId, Currency currency, String state) {
            LoanView old = rows.get(loanId);
            Currency known = currency != null ? currency : old == null ? null : old.currency();
            if (known == null) {
                return false;
            }
            rows.put(loanId, new LoanView(loanId, known, state));
            return true;
        }
    }

    public static final class RecordingAlerts implements SagaAlerts {
        public final List<Step> failedAt = new ArrayList<>();

        @Override
        public void sagaFailed(SagaId saga, PaymentId payment, Step step, String reason) {
            failedAt.add(step);
        }
    }

    /** Succeeds unless told to fail; remembers every attempt. */
    public static final class ScriptedRefundGateway implements RefundGateway {
        public int failuresLeft;
        public final List<Refund> attempts = new ArrayList<>();

        @Override
        public void refund(Refund refund) {
            attempts.add(refund);
            if (failuresLeft > 0) {
                failuresLeft--;
                throw new IllegalStateException("provider unavailable");
            }
        }
    }

    public static final class DirectUnitOfWork implements UnitOfWork {
        @Override
        public <T> T inTransaction(Supplier<T> work) {
            return work.get();
        }
    }
}
