package dev.architecturelearner.loanservicing.payments.bootstrap;

import dev.architecturelearner.loanservicing.payments.application.port.out.SagaAlerts;
import io.micrometer.core.instrument.Counter;
import io.micrometer.core.instrument.MeterRegistry;
import org.slf4j.Logger;
import org.slf4j.LoggerFactory;

import java.util.UUID;

/** ADR-0023: a failed saga raises the {@code payments.saga.failed} counter, which is what gets alerted on. */
class MicrometerSagaAlerts implements SagaAlerts {

    static final String METRIC = "payments.saga.failed";

    private static final Logger LOG = LoggerFactory.getLogger(MicrometerSagaAlerts.class);

    private final Counter failed;

    MicrometerSagaAlerts(MeterRegistry registry) {
        this.failed = Counter.builder(METRIC).description("Allocation sagas that ended Failed").register(registry);
    }

    @Override
    public void sagaFailed(UUID sagaId, UUID paymentId, String cause) {
        failed.increment();
        LOG.error("ALERT saga {} of payment {} failed: {}", sagaId, paymentId, cause);
    }
}
