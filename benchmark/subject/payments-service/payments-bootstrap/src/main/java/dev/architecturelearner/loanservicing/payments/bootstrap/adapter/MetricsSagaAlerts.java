package dev.architecturelearner.loanservicing.payments.bootstrap.adapter;

import dev.architecturelearner.loanservicing.payments.application.port.out.SagaAlerts;
import dev.architecturelearner.loanservicing.payments.domain.model.PaymentId;
import dev.architecturelearner.loanservicing.payments.domain.model.SagaId;
import io.micrometer.core.instrument.Counter;
import io.micrometer.core.instrument.MeterRegistry;
import org.slf4j.Logger;
import org.slf4j.LoggerFactory;

/** The alert for a failed saga: an error log line and the {@code payments.saga.failed} counter to alert on. */
public final class MetricsSagaAlerts implements SagaAlerts {

    public static final String METRIC = "payments.saga.failed";

    private static final Logger log = LoggerFactory.getLogger(MetricsSagaAlerts.class);

    private final Counter failed;

    public MetricsSagaAlerts(MeterRegistry meters) {
        this.failed = Counter.builder(METRIC).description("Payment sagas that gave up waiting for loan-service")
            .register(meters);
    }

    @Override
    public void sagaFailed(SagaId sagaId, PaymentId paymentId, String reason) {
        failed.increment();
        log.error("ALERT payment saga {} for payment {} failed: {}", sagaId, paymentId, reason);
    }
}
