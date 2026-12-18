package dev.architecturelearner.loanservicing.payments.application.testing;

import dev.architecturelearner.loanservicing.payments.application.port.out.SagaAlerts;

import java.util.ArrayList;
import java.util.List;
import java.util.UUID;

public final class RecordingSagaAlerts implements SagaAlerts {

    public final List<String> causes = new ArrayList<>();

    @Override
    public void sagaFailed(UUID sagaId, UUID paymentId, String cause) {
        causes.add(cause);
    }
}
