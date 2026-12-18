package dev.architecturelearner.loanservicing.payments.application.service;

import dev.architecturelearner.loanservicing.payments.application.port.in.GetPayment;
import dev.architecturelearner.loanservicing.payments.application.port.in.HandleLoanEvent;
import dev.architecturelearner.loanservicing.payments.application.port.in.HandleLoanReply;
import dev.architecturelearner.loanservicing.payments.application.port.in.ProcessRefunds;
import dev.architecturelearner.loanservicing.payments.application.port.in.ReceivePayment;
import dev.architecturelearner.loanservicing.payments.application.port.in.SweepSagas;
import dev.architecturelearner.loanservicing.payments.application.port.out.Inbox;
import dev.architecturelearner.loanservicing.payments.application.port.out.LoanViews;
import dev.architecturelearner.loanservicing.payments.application.port.out.PaymentMessagePublisher;
import dev.architecturelearner.loanservicing.payments.application.port.out.PaymentRepository;
import dev.architecturelearner.loanservicing.payments.application.port.out.RefundGateway;
import dev.architecturelearner.loanservicing.payments.application.port.out.RefundRepository;
import dev.architecturelearner.loanservicing.payments.application.port.out.SagaAlerts;
import dev.architecturelearner.loanservicing.payments.application.port.out.SagaRepository;
import dev.architecturelearner.loanservicing.payments.application.port.out.UnitOfWork;

import java.time.Clock;

/**
 * Builds the use-case services with the saga engine they share. The engine is package-private, so the bootstrap
 * module wires services through this one class and the services stay free of framework annotations (ADR-0012).
 */
public final class PaymentsServices {

    private final SagaEngine engine;
    private final SagaRepository sagas;
    private final PaymentRepository payments;
    private final RefundRepository refunds;
    private final LoanViews loanViews;
    private final Clock clock;

    public PaymentsServices(SagaRepository sagas, PaymentRepository payments, RefundRepository refunds,
                            LoanViews loanViews, PaymentMessagePublisher publisher, SagaAlerts alerts, Clock clock) {
        this.sagas = sagas;
        this.payments = payments;
        this.refunds = refunds;
        this.loanViews = loanViews;
        this.clock = clock;
        this.engine = new SagaEngine(sagas, payments, refunds, publisher, alerts, clock);
    }

    public ReceivePayment receivePayment() {
        return new ReceivePaymentService(payments, sagas, loanViews, engine, clock);
    }

    public GetPayment getPayment() {
        return new GetPaymentService(payments, sagas);
    }

    public HandleLoanReply handleLoanReply(Inbox inbox) {
        return new HandleLoanReplyService(inbox, sagas, payments, engine);
    }

    public HandleLoanEvent handleLoanEvent(Inbox inbox) {
        return new HandleLoanEventService(inbox, loanViews);
    }

    public SweepSagas sweepSagas(UnitOfWork unitOfWork) {
        return new SweepSagasService(sagas, payments, engine, unitOfWork, clock);
    }

    public ProcessRefunds processRefunds(RefundGateway gateway, UnitOfWork unitOfWork) {
        return new ProcessRefundsService(sagas, payments, refunds, gateway, engine, unitOfWork, clock);
    }
}
