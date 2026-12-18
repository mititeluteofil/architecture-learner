package dev.architecturelearner.loanservicing.payments.application.service;

import dev.architecturelearner.loanservicing.payments.application.port.in.HandleLoanReply;
import dev.architecturelearner.loanservicing.payments.application.port.out.Inbox;
import dev.architecturelearner.loanservicing.payments.application.port.out.PaymentMessages;
import dev.architecturelearner.loanservicing.payments.application.port.out.PaymentRepository;
import dev.architecturelearner.loanservicing.payments.application.port.out.RefundRequests;
import dev.architecturelearner.loanservicing.payments.application.port.out.SagaAlerts;
import dev.architecturelearner.loanservicing.payments.application.port.out.SagaRepository;
import dev.architecturelearner.loanservicing.payments.domain.model.Payment;
import dev.architecturelearner.loanservicing.payments.domain.saga.PaymentAllocationSaga;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaInput;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaPolicy;
import dev.architecturelearner.loanservicing.payments.domain.saga.Transition;
import org.slf4j.Logger;
import org.slf4j.LoggerFactory;

import java.time.Clock;
import java.util.Objects;
import java.util.UUID;

/**
 * Steps 3a to 3c: feeds a reply to its saga. The inbox row, the new saga state and what follows from it (an event,
 * a refund request) are one transaction, so a redelivered reply changes nothing (ADR-0024). A reply the saga no
 * longer waits for is ignored by the saga itself.
 */
public final class HandleLoanReplyService implements HandleLoanReply {

    private static final Logger LOG = LoggerFactory.getLogger(HandleLoanReplyService.class);

    private final Inbox inbox;
    private final PaymentRepository payments;
    private final SagaRepository sagas;
    private final SagaActions actions;
    private final Clock clock;
    private final SagaPolicy policy;

    public HandleLoanReplyService(Inbox inbox, PaymentRepository payments, SagaRepository sagas,
                                  PaymentMessages messages, RefundRequests refunds, SagaAlerts alerts, Clock clock,
                                  SagaPolicy policy) {
        this.inbox = Objects.requireNonNull(inbox, "inbox");
        this.payments = Objects.requireNonNull(payments, "payments");
        this.sagas = Objects.requireNonNull(sagas, "sagas");
        this.actions = new SagaActions(messages, refunds, alerts);
        this.clock = Objects.requireNonNull(clock, "clock");
        this.policy = Objects.requireNonNull(policy, "policy");
    }

    @Override
    public void handle(UUID messageId, Reply reply) {
        if (!inbox.firstDelivery(messageId)) {
            LOG.info("Reply {} was already handled; skipping", messageId);
            return;
        }
        PaymentAllocationSaga saga = sagas.findById(reply.sagaId()).orElse(null);
        if (saga == null) {
            LOG.warn("Reply {} is for unknown saga {}; ignoring it", messageId, reply.sagaId());
            return;
        }
        SagaInput input = switch (reply) {
            case Applied applied -> new SagaInput.LoanApplied(applied.commandId(), applied.applied(), applied.excess());
            case Rejected rejected -> new SagaInput.LoanRejected(rejected.commandId(), rejected.reason());
        };
        Transition transition = saga.handle(input, clock.instant(), policy);
        if (!transition.changed()) {
            LOG.info("Reply {} changes nothing in saga {} (state {})", messageId, saga.id(), saga.state().stateName());
            return;
        }
        Payment payment = payments.findById(saga.paymentId())
                .orElseThrow(() -> new IllegalStateException("Saga " + saga.id() + " has no payment"));
        sagas.save(saga);
        actions.execute(transition, saga, payment);
    }
}
