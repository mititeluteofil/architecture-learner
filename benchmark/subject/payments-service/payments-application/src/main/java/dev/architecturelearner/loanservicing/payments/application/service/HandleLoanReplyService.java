package dev.architecturelearner.loanservicing.payments.application.service;

import dev.architecturelearner.loanservicing.payments.application.port.in.HandleLoanReply;
import dev.architecturelearner.loanservicing.payments.application.port.out.Inbox;
import dev.architecturelearner.loanservicing.payments.application.port.out.PaymentRepository;
import dev.architecturelearner.loanservicing.payments.application.port.out.SagaRepository;
import dev.architecturelearner.loanservicing.payments.domain.model.Payment;
import dev.architecturelearner.loanservicing.payments.domain.model.Saga;
import dev.architecturelearner.loanservicing.payments.domain.model.SagaId;
import dev.architecturelearner.loanservicing.payments.domain.saga.PaymentAllocationSaga;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaInput;
import dev.architecturelearner.loanservicing.payments.domain.saga.Step;
import org.slf4j.Logger;
import org.slf4j.LoggerFactory;

import java.util.Optional;

/**
 * Inbox, then saga, in one transaction (ADR-0024). The saga row is locked first, so a reply and the sweeper never
 * work on one saga at once. A reply for a command the saga did not send is dropped; a duplicate or late reply is
 * dropped by the saga itself, which logs it.
 */
public final class HandleLoanReplyService implements HandleLoanReply {

    private static final Logger LOG = LoggerFactory.getLogger(HandleLoanReplyService.class);

    private final Inbox inbox;
    private final SagaRepository sagas;
    private final PaymentRepository payments;
    private final SagaEngine engine;

    HandleLoanReplyService(Inbox inbox, SagaRepository sagas, PaymentRepository payments, SagaEngine engine) {
        this.inbox = inbox;
        this.sagas = sagas;
        this.payments = payments;
        this.engine = engine;
    }

    @Override
    public void handle(Reply reply) {
        if (!inbox.firstTime(reply.messageId())) {
            return;
        }
        SagaId sagaId = new SagaId(reply.sagaId());
        Optional<Saga> found = sagas.lockById(sagaId);
        if (found.isEmpty()) {
            LOG.warn("Reply {} is for unknown saga {}; dropped", reply.messageId(), sagaId);
            return;
        }
        Saga saga = found.get();
        if (!PaymentAllocationSaga.commandId(sagaId, Step.APPLY_TO_LOAN).equals(reply.commandId())) {
            LOG.warn("Reply {} answers command {}, which saga {} never sent; dropped", reply.messageId(),
                    reply.commandId(), sagaId);
            return;
        }
        Payment payment = payments.findById(saga.paymentId()).orElseThrow(
                () -> new IllegalStateException("Saga " + sagaId + " has no payment " + saga.paymentId()));
        SagaInput input = switch (reply) {
            case Applied applied -> new SagaInput.LoanApplied(applied.applied(), applied.excess());
            case Rejected rejected -> new SagaInput.LoanRejected(rejected.reason());
        };
        engine.run(saga, payment, input);
    }

}
