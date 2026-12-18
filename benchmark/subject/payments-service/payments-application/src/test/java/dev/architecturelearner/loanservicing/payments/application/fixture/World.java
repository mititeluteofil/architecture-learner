package dev.architecturelearner.loanservicing.payments.application.fixture;

import dev.architecturelearner.loanservicing.payments.application.port.in.GetPayment;
import dev.architecturelearner.loanservicing.payments.application.port.in.HandleLoanReply;
import dev.architecturelearner.loanservicing.payments.application.port.in.IssueRefunds;
import dev.architecturelearner.loanservicing.payments.application.port.in.ReceivePayment;
import dev.architecturelearner.loanservicing.payments.application.port.in.SweepSagas;
import dev.architecturelearner.loanservicing.payments.application.port.out.RefundGateway;
import dev.architecturelearner.loanservicing.payments.application.port.out.SagaAlerts;
import dev.architecturelearner.loanservicing.payments.application.port.out.SagaMessages;
import dev.architecturelearner.loanservicing.payments.application.service.GetPaymentService;
import dev.architecturelearner.loanservicing.payments.application.service.HandleLoanReplyService;
import dev.architecturelearner.loanservicing.payments.application.service.IssueRefundsService;
import dev.architecturelearner.loanservicing.payments.application.service.ReceivePaymentService;
import dev.architecturelearner.loanservicing.payments.application.service.SweepSagasService;
import dev.architecturelearner.loanservicing.payments.domain.event.PaymentEvent;
import dev.architecturelearner.loanservicing.payments.domain.model.Money;
import dev.architecturelearner.loanservicing.payments.domain.model.PaymentId;
import dev.architecturelearner.loanservicing.payments.domain.model.RefundId;
import dev.architecturelearner.loanservicing.payments.domain.model.SagaId;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaPolicy;

import java.math.BigDecimal;
import java.time.Clock;
import java.time.Duration;
import java.time.Instant;
import java.time.ZoneId;
import java.time.ZoneOffset;
import java.util.ArrayList;
import java.util.Currency;
import java.util.List;

/** The application layer wired to in-memory fakes, with a clock the test moves. */
public final class World {

    public static final Currency EUR = Currency.getInstance("EUR");
    public static final SagaPolicy POLICY = new SagaPolicy(Duration.ofMinutes(5), 3);

    public static Money eur(String amount) {
        return new Money(new BigDecimal(amount), EUR);
    }

    public record Issued(RefundId id, PaymentId paymentId, Money amount) {}

    public static final class MutableClock extends Clock {
        private Instant now = Instant.parse("2030-01-15T10:00:00Z");

        public void advance(Duration duration) {
            now = now.plus(duration);
        }

        @Override
        public ZoneId getZone() {
            return ZoneOffset.UTC;
        }

        @Override
        public Clock withZone(ZoneId zone) {
            return this;
        }

        @Override
        public Instant instant() {
            return now;
        }
    }

    public final MutableClock clock = new MutableClock();
    public final InMemoryStore store = new InMemoryStore();
    public final List<SagaMessages.ApplyPaymentToLoan> commands = new ArrayList<>();
    public final List<PaymentEvent> events = new ArrayList<>();
    public final List<String> alerts = new ArrayList<>();
    public final List<Issued> issued = new ArrayList<>();
    /** How many gateway calls should fail before one succeeds. */
    public int gatewayFailures;

    public final ReceivePayment receive;
    public final GetPayment get;
    public final HandleLoanReply replies;
    public final SweepSagas sweeper;
    public final IssueRefunds refundWorker;

    public World() {
        SagaMessages messages = new SagaMessages() {
            @Override
            public void sendApplyPayment(ApplyPaymentToLoan command) {
                commands.add(command);
            }

            @Override
            public void publish(PaymentEvent event) {
                events.add(event);
            }
        };
        SagaAlerts alertSink = (sagaId, paymentId, reason) -> alerts.add(sagaId + ": " + reason);
        RefundGateway gateway = (id, paymentId, amount) -> {
            if (gatewayFailures > 0) {
                gatewayFailures--;
                throw new IllegalStateException("gateway is down");
            }
            // Idempotent by refund id, like a real gateway.
            if (issued.stream().noneMatch(i -> i.id().equals(id))) {
                issued.add(new Issued(id, paymentId, amount));
            }
        };
        var unitOfWork = new DirectUnitOfWork(store);
        receive = new ReceivePaymentService(store, store, store, messages, alertSink, unitOfWork, clock, POLICY);
        get = new GetPaymentService(store, store, store);
        replies = new HandleLoanReplyService(store, store, store, messages, alertSink, unitOfWork, clock, POLICY);
        sweeper = new SweepSagasService(store, store, store, messages, alertSink, unitOfWork, clock, POLICY);
        refundWorker = new IssueRefundsService(store, store, store, messages, gateway, alertSink, unitOfWork, clock,
            POLICY);
    }

    public SagaId onlySagaId() {
        return store.sagas.keySet().iterator().next();
    }
}
