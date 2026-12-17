package dev.architecturelearner.loanservicing.payments.application.service;

import dev.architecturelearner.loanservicing.payments.domain.saga.SagaInput;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaPolicy;
import dev.architecturelearner.loanservicing.payments.application.port.in.HandleLoanReply;
import dev.architecturelearner.loanservicing.payments.application.port.out.PaymentRepository;
import dev.architecturelearner.loanservicing.payments.application.port.out.RefundRepository;
import dev.architecturelearner.loanservicing.payments.application.port.out.SagaAlerts;
import dev.architecturelearner.loanservicing.payments.application.port.out.SagaMessages;
import dev.architecturelearner.loanservicing.payments.application.port.out.SagaRepository;
import dev.architecturelearner.loanservicing.payments.application.port.out.UnitOfWork;

import java.time.Clock;

public final class HandleLoanReplyService implements HandleLoanReply {

    private final SagaRepository sagas;
    private final SagaCoordinator coordinator;
    private final UnitOfWork unitOfWork;

    public HandleLoanReplyService(SagaRepository sagas, PaymentRepository payments, RefundRepository refunds,
                                  SagaMessages messages, SagaAlerts alerts, UnitOfWork unitOfWork, Clock clock,
                                  SagaPolicy policy) {
        this.sagas = sagas;
        this.coordinator = new SagaCoordinator(sagas, payments, refunds, messages, alerts, clock, policy);
        this.unitOfWork = unitOfWork;
    }

    @Override
    public void handle(Reply reply) {
        unitOfWork.inTransaction(() -> {
            sagas.findById(reply.sagaId()).ifPresent(saga -> coordinator.apply(saga, input(reply)));
            return null;
        });
    }

    private static SagaInput input(Reply reply) {
        return switch (reply) {
            case Applied applied -> new SagaInput.LoanApplied(applied.commandId(), applied.applied(), applied.excess());
            case Rejected rejected -> new SagaInput.LoanRejected(rejected.commandId(), rejected.reason());
        };
    }
}
