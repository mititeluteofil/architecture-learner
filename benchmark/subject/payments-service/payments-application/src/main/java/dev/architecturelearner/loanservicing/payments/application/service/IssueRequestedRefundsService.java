package dev.architecturelearner.loanservicing.payments.application.service;

import dev.architecturelearner.loanservicing.payments.application.port.in.IssueRequestedRefunds;
import dev.architecturelearner.loanservicing.payments.application.port.out.PaymentMessages;
import dev.architecturelearner.loanservicing.payments.application.port.out.PaymentRepository;
import dev.architecturelearner.loanservicing.payments.application.port.out.RefundGateway;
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

/**
 * The refund step: its own step with its own event, so it can fail and be retried (spec). A refund the gateway
 * cannot issue stays {@code REQUESTED} with its attempts counted, and the next run tries it again. The gateway call
 * happens inside the transaction, so a rolled-back run issues the refund again: the gateway is idempotent per refund id.
 */
public final class IssueRequestedRefundsService implements IssueRequestedRefunds {

    static final int BATCH = 20;

    private static final Logger LOG = LoggerFactory.getLogger(IssueRequestedRefundsService.class);

    private final RefundRequests requests;
    private final RefundGateway gateway;
    private final PaymentRepository payments;
    private final SagaRepository sagas;
    private final PaymentMessages messages;
    private final SagaActions actions;
    private final Clock clock;
    private final SagaPolicy policy;

    public IssueRequestedRefundsService(RefundRequests requests, RefundGateway gateway, PaymentRepository payments,
                                        SagaRepository sagas, PaymentMessages messages, SagaAlerts alerts,
                                        Clock clock, SagaPolicy policy) {
        this.requests = Objects.requireNonNull(requests, "requests");
        this.gateway = Objects.requireNonNull(gateway, "gateway");
        this.payments = Objects.requireNonNull(payments, "payments");
        this.sagas = Objects.requireNonNull(sagas, "sagas");
        this.messages = Objects.requireNonNull(messages, "messages");
        this.actions = new SagaActions(messages, requests, alerts);
        this.clock = Objects.requireNonNull(clock, "clock");
        this.policy = Objects.requireNonNull(policy, "policy");
    }

    @Override
    public int issue() {
        int issued = 0;
        for (RefundRequests.Refund refund : requests.lockRequested(BATCH)) {
            try {
                gateway.issue(refund.id(), refund.paymentId(), refund.amount());
            } catch (RuntimeException e) {
                requests.recordFailure(refund.id());
                LOG.warn("Refund {} could not be issued (attempt {}): {}", refund.id(), refund.attempts() + 1,
                        e.toString());
                continue;
            }
            Payment payment = payments.findById(refund.paymentId())
                    .orElseThrow(() -> new IllegalStateException("Refund " + refund.id() + " has no payment"));
            requests.markIssued(refund.id());
            messages.refundIssued(refund.id(), payment, refund.amount());
            PaymentAllocationSaga saga = sagas.findById(refund.sagaId())
                    .orElseThrow(() -> new IllegalStateException("Refund " + refund.id() + " has no saga"));
            Transition transition = saga.handle(new SagaInput.RefundIssued(refund.id()), clock.instant(), policy);
            if (transition.changed()) {
                sagas.save(saga);
                actions.execute(transition, saga, payment);
            }
            issued++;
        }
        return issued;
    }
}
