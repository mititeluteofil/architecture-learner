package dev.architecturelearner.loanservicing.payments.bootstrap;

import dev.architecturelearner.loanservicing.payments.adapter.messaging.MessagingAdapterConfiguration;
import dev.architecturelearner.loanservicing.payments.adapter.persistence.PersistenceAdapterConfiguration;
import dev.architecturelearner.loanservicing.payments.adapter.web.WebAdapterConfiguration;
import dev.architecturelearner.loanservicing.payments.bootstrap.alert.MicrometerSagaAlerts;
import dev.architecturelearner.loanservicing.payments.bootstrap.refund.LoggingRefundGateway;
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
import dev.architecturelearner.loanservicing.payments.application.service.PaymentsServices;
import io.micrometer.core.instrument.MeterRegistry;
import org.springframework.context.annotation.Bean;
import org.springframework.context.annotation.Configuration;
import org.springframework.context.annotation.Import;

import java.time.Clock;

/**
 * Wires the framework-free use-case services to the adapters. Each use case runs inside {@link TransactionBoundary},
 * so a saga step, its facts and its outbox messages are one transaction (ADR-0020). The sweepers open their own
 * transactions, one per saga, through the boundary's {@code UnitOfWork}.
 */
@Configuration(proxyBeanMethods = false)
@Import({WebAdapterConfiguration.class, PersistenceAdapterConfiguration.class, MessagingAdapterConfiguration.class,
        SagaSchedulers.class})
public class UseCaseConfiguration {

    @Bean
    Clock clock() {
        return Clock.systemUTC();
    }

    @Bean
    RefundGateway refundGateway() {
        return new LoggingRefundGateway();
    }

    @Bean
    SagaAlerts sagaAlerts(MeterRegistry registry) {
        return new MicrometerSagaAlerts(registry);
    }

    @Bean
    PaymentsServices paymentsServices(SagaRepository sagas, PaymentRepository payments, RefundRepository refunds,
                                      LoanViews loanViews, PaymentMessagePublisher publisher, SagaAlerts alerts,
                                      Clock clock) {
        return new PaymentsServices(sagas, payments, refunds, loanViews, publisher, alerts, clock);
    }

    @Bean
    ReceivePayment receivePayment(PaymentsServices services, TransactionBoundary tx) {
        ReceivePayment service = services.receivePayment();
        return command -> tx.required(() -> service.execute(command));
    }

    @Bean
    GetPayment getPayment(PaymentsServices services, TransactionBoundary tx) {
        GetPayment service = services.getPayment();
        return id -> tx.required(() -> service.execute(id));
    }

    @Bean
    HandleLoanReply handleLoanReply(PaymentsServices services, Inbox inbox, TransactionBoundary tx) {
        HandleLoanReply service = services.handleLoanReply(inbox);
        return reply -> tx.required(() -> {
            service.handle(reply);
            return null;
        });
    }

    @Bean
    HandleLoanEvent handleLoanEvent(PaymentsServices services, Inbox inbox, TransactionBoundary tx) {
        HandleLoanEvent service = services.handleLoanEvent(inbox);
        return event -> tx.required(() -> {
            service.handle(event);
            return null;
        });
    }

    @Bean
    SweepSagas sweepSagas(PaymentsServices services, TransactionBoundary tx) {
        return services.sweepSagas(tx);
    }

    @Bean
    ProcessRefunds processRefunds(PaymentsServices services, RefundGateway gateway, TransactionBoundary tx) {
        return services.processRefunds(gateway, tx);
    }
}
