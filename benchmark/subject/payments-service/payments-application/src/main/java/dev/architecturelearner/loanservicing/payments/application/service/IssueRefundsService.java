package dev.architecturelearner.loanservicing.payments.application.service;

import dev.architecturelearner.loanservicing.payments.domain.error.SagaConcurrentModification;
import dev.architecturelearner.loanservicing.payments.domain.event.RefundIssued;
import dev.architecturelearner.loanservicing.payments.domain.model.Refund;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaInput;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaPolicy;
import dev.architecturelearner.loanservicing.payments.application.port.in.IssueRefunds;
import dev.architecturelearner.loanservicing.payments.application.port.out.PaymentRepository;
import dev.architecturelearner.loanservicing.payments.application.port.out.RefundGateway;
import dev.architecturelearner.loanservicing.payments.application.port.out.RefundRepository;
import dev.architecturelearner.loanservicing.payments.application.port.out.SagaAlerts;
import dev.architecturelearner.loanservicing.payments.application.port.out.SagaMessages;
import dev.architecturelearner.loanservicing.payments.application.port.out.SagaRepository;
import dev.architecturelearner.loanservicing.payments.application.port.out.UnitOfWork;

import java.time.Clock;
import java.time.LocalDate;

/**
 * The refund step. The gateway is asked outside any transaction, with the refund's fixed id, so a crash or a retry
 * between the gateway and the commit asks again and the gateway refunds once. Bookkeeping then commits together:
 * the refund is marked issued, RefundIssued is published and the saga moves on.
 */
public final class IssueRefundsService implements IssueRefunds {

    static final int BATCH = 50;

    private final RefundRepository refunds;
    private final SagaRepository sagas;
    private final SagaMessages messages;
    private final RefundGateway gateway;
    private final SagaCoordinator coordinator;
    private final UnitOfWork unitOfWork;
    private final Clock clock;

    public IssueRefundsService(RefundRepository refunds, SagaRepository sagas, PaymentRepository payments,
                               SagaMessages messages, RefundGateway gateway, SagaAlerts alerts,
                               UnitOfWork unitOfWork, Clock clock, SagaPolicy policy) {
        this.refunds = refunds;
        this.sagas = sagas;
        this.messages = messages;
        this.gateway = gateway;
        this.coordinator = new SagaCoordinator(sagas, payments, refunds, messages, alerts, clock, policy);
        this.unitOfWork = unitOfWork;
        this.clock = clock;
    }

    @Override
    public int issuePending() {
        int issued = 0;
        for (Refund refund : refunds.findPending(BATCH)) {
            try {
                gateway.issue(refund.id(), refund.paymentId(), refund.amount());
            } catch (RuntimeException e) {
                unitOfWork.inTransaction(() -> {
                    refunds.recordFailure(refund.id(), String.valueOf(e.getMessage()));
                    return null;
                });
                continue;
            }
            try {
                if (unitOfWork.inTransaction(() -> complete(refund))) {
                    issued++;
                }
            } catch (SagaConcurrentModification e) {
                // The saga moved under us; the refund is still pending and the next run completes it.
            }
        }
        return issued;
    }

    private boolean complete(Refund refund) {
        if (!refunds.markIssued(refund.id(), clock.instant())) {
            return false;
        }
        var saga = sagas.findById(refund.sagaId()).orElseThrow();
        messages.publish(new RefundIssued(refund.paymentId(), saga.loanId(), refund.id(), refund.amount(),
            refund.cause(), LocalDate.now(clock)));
        coordinator.apply(saga, new SagaInput.RefundDone());
        return true;
    }
}
