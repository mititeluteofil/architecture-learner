package dev.architecturelearner.loanservicing.payments.bootstrap;

import dev.architecturelearner.loanservicing.payments.application.port.in.GetPayment;
import dev.architecturelearner.loanservicing.payments.application.port.in.HandleLoanReply;
import dev.architecturelearner.loanservicing.payments.application.port.in.IssueRefunds;
import dev.architecturelearner.loanservicing.payments.application.port.in.ReceivePayment;
import dev.architecturelearner.loanservicing.payments.application.port.in.RecordLoanEvent;
import dev.architecturelearner.loanservicing.payments.application.port.in.SweepSagas;
import dev.architecturelearner.loanservicing.payments.application.port.out.LoanViewRepository;
import dev.architecturelearner.loanservicing.payments.application.port.out.PaymentRepository;
import dev.architecturelearner.loanservicing.payments.application.port.out.RefundGateway;
import dev.architecturelearner.loanservicing.payments.application.port.out.RefundRepository;
import dev.architecturelearner.loanservicing.payments.application.port.out.SagaAlerts;
import dev.architecturelearner.loanservicing.payments.application.port.out.SagaMessages;
import dev.architecturelearner.loanservicing.payments.application.port.out.SagaRepository;
import dev.architecturelearner.loanservicing.payments.application.port.out.UnitOfWork;
import dev.architecturelearner.loanservicing.payments.application.service.GetPaymentService;
import dev.architecturelearner.loanservicing.payments.application.service.HandleLoanReplyService;
import dev.architecturelearner.loanservicing.payments.application.service.IssueRefundsService;
import dev.architecturelearner.loanservicing.payments.application.service.ReceivePaymentService;
import dev.architecturelearner.loanservicing.payments.application.service.RecordLoanEventService;
import dev.architecturelearner.loanservicing.payments.application.service.SweepSagasService;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaPolicy;
import dev.architecturelearner.loanservicing.payments.bootstrap.adapter.LoggingRefundGateway;
import dev.architecturelearner.loanservicing.payments.bootstrap.adapter.MetricsSagaAlerts;
import io.micrometer.core.instrument.MeterRegistry;
import org.springframework.beans.factory.annotation.Value;
import org.springframework.context.annotation.Bean;
import org.springframework.context.annotation.Configuration;
import org.springframework.transaction.support.TransactionTemplate;

import java.time.Clock;
import java.time.Duration;
import java.util.function.Supplier;

/**
 * Wires the use-case services. Transactions are owned here, not in the domain or the services (ADR-0011): the saga
 * row, the refund row and the outbox rows of a step commit together or not at all (ADR-0020).
 */
@Configuration(proxyBeanMethods = false)
public class UseCaseConfiguration {

    @Bean
    Clock clock() {
        return Clock.systemUTC();
    }

    @Bean
    SagaPolicy sagaPolicy(@Value("${payments.saga.timeout:PT5M}") Duration timeout,
                          @Value("${payments.saga.max-resends:3}") int maxResends) {
        return new SagaPolicy(timeout, maxResends);
    }

    @Bean
    UnitOfWork unitOfWork(TransactionTemplate transaction) {
        return new UnitOfWork() {
            @Override
            public <T> T inTransaction(Supplier<T> work) {
                return transaction.execute(status -> work.get());
            }
        };
    }

    @Bean
    RefundGateway refundGateway() {
        return new LoggingRefundGateway();
    }

    @Bean
    SagaAlerts sagaAlerts(MeterRegistry meters) {
        return new MetricsSagaAlerts(meters);
    }

    @Bean
    ReceivePayment receivePayment(PaymentRepository payments, SagaRepository sagas, RefundRepository refunds,
                                  SagaMessages messages, SagaAlerts alerts, UnitOfWork unitOfWork, Clock clock,
                                  SagaPolicy policy) {
        return new ReceivePaymentService(payments, sagas, refunds, messages, alerts, unitOfWork, clock, policy);
    }

    @Bean
    GetPayment getPayment(PaymentRepository payments, SagaRepository sagas, RefundRepository refunds) {
        return new GetPaymentService(payments, sagas, refunds);
    }

    @Bean
    HandleLoanReply handleLoanReply(SagaRepository sagas, PaymentRepository payments, RefundRepository refunds,
                                    SagaMessages messages, SagaAlerts alerts, UnitOfWork unitOfWork, Clock clock,
                                    SagaPolicy policy) {
        return new HandleLoanReplyService(sagas, payments, refunds, messages, alerts, unitOfWork, clock, policy);
    }

    @Bean
    RecordLoanEvent recordLoanEvent(LoanViewRepository views) {
        return new RecordLoanEventService(views);
    }

    @Bean
    SweepSagas sweepSagas(SagaRepository sagas, PaymentRepository payments, RefundRepository refunds,
                          SagaMessages messages, SagaAlerts alerts, UnitOfWork unitOfWork, Clock clock,
                          SagaPolicy policy) {
        return new SweepSagasService(sagas, payments, refunds, messages, alerts, unitOfWork, clock, policy);
    }

    @Bean
    IssueRefunds issueRefunds(RefundRepository refunds, SagaRepository sagas, PaymentRepository payments,
                              SagaMessages messages, RefundGateway gateway, SagaAlerts alerts, UnitOfWork unitOfWork,
                              Clock clock, SagaPolicy policy) {
        return new IssueRefundsService(refunds, sagas, payments, messages, gateway, alerts, unitOfWork, clock,
            policy);
    }
}
