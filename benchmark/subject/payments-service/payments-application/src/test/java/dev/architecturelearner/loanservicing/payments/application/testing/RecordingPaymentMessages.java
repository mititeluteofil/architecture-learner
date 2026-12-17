package dev.architecturelearner.loanservicing.payments.application.testing;

import dev.architecturelearner.loanservicing.payments.application.port.out.PaymentMessages;
import dev.architecturelearner.loanservicing.payments.domain.model.Money;
import dev.architecturelearner.loanservicing.payments.domain.model.Payment;
import dev.architecturelearner.loanservicing.payments.domain.model.RejectionReason;

import java.util.ArrayList;
import java.util.List;
import java.util.UUID;

/** Records what would go to the outbox, as readable strings: {@code command:<commandId>}, {@code completed:...}. */
public final class RecordingPaymentMessages implements PaymentMessages {

    public record Command(UUID sagaId, UUID commandId, Payment payment) {
    }

    public final List<Command> commands = new ArrayList<>();
    public final List<String> events = new ArrayList<>();

    @Override
    public void applyPaymentToLoan(UUID sagaId, UUID commandId, Payment payment) {
        commands.add(new Command(sagaId, commandId, payment));
    }

    @Override
    public void paymentCompleted(Payment payment, Money applied, Money refunded) {
        events.add("completed:" + applied + ":" + refunded);
    }

    @Override
    public void paymentRefunded(Payment payment, Money refunded, RejectionReason reason) {
        events.add("refunded:" + refunded + ":" + reason);
    }

    @Override
    public void refundIssued(UUID refundId, Payment payment, Money amount) {
        events.add("refundIssued:" + amount);
    }
}
