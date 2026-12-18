package dev.architecturelearner.loanservicing.payments.bootstrap.alert;

import dev.architecturelearner.loanservicing.payments.application.port.out.SagaAlerts;
import dev.architecturelearner.loanservicing.payments.domain.model.PaymentId;
import dev.architecturelearner.loanservicing.payments.domain.model.SagaId;
import dev.architecturelearner.loanservicing.payments.domain.saga.Step;
import io.micrometer.core.instrument.MeterRegistry;
import org.slf4j.Logger;
import org.slf4j.LoggerFactory;

/** The alert of ADR-0023 is the counter {@code payments.saga.failed} (tagged with the step), plus an error log. */
public final class MicrometerSagaAlerts implements SagaAlerts {

    static final String METRIC = "payments.saga.failed";

    private static final Logger LOG = LoggerFactory.getLogger(MicrometerSagaAlerts.class);

    private final MeterRegistry registry;

    public MicrometerSagaAlerts(MeterRegistry registry) {
        this.registry = registry;
    }

    @Override
    public void sagaFailed(SagaId saga, PaymentId payment, Step step, String reason) {
        registry.counter(METRIC, "step", step.name()).increment();
        LOG.error("ALERT saga {} of payment {} failed at {}: {}. The loan may have been credited; follow up.", saga,
                payment, step, reason);
    }
}
