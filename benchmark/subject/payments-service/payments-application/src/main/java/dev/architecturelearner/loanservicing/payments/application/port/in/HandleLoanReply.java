package dev.architecturelearner.loanservicing.payments.application.port.in;

import dev.architecturelearner.loanservicing.payments.domain.model.CommandId;
import dev.architecturelearner.loanservicing.payments.domain.model.Money;
import dev.architecturelearner.loanservicing.payments.domain.model.RejectionReason;
import dev.architecturelearner.loanservicing.payments.domain.model.SagaId;

/** loan-service's answer to an ApplyPaymentToLoan command. Unknown sagas and repeated replies are ignored. */
public interface HandleLoanReply {

    sealed interface Reply permits Applied, Rejected {
        SagaId sagaId();

        CommandId commandId();
    }

    record Applied(SagaId sagaId, CommandId commandId, Money applied, Money excess) implements Reply {}

    record Rejected(SagaId sagaId, CommandId commandId, RejectionReason reason) implements Reply {}

    void handle(Reply reply);
}
