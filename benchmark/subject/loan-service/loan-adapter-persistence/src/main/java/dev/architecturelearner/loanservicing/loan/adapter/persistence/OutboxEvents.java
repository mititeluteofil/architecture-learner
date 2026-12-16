package dev.architecturelearner.loanservicing.loan.adapter.persistence;

import com.fasterxml.jackson.databind.node.JsonNodeFactory;
import com.fasterxml.jackson.databind.node.ObjectNode;
import dev.architecturelearner.loanservicing.loan.domain.event.LoanActivated;
import dev.architecturelearner.loanservicing.loan.domain.event.LoanClosed;
import dev.architecturelearner.loanservicing.loan.domain.event.LoanCured;
import dev.architecturelearner.loanservicing.loan.domain.event.LoanDelinquent;
import dev.architecturelearner.loanservicing.loan.domain.event.LoanEvent;
import dev.architecturelearner.loanservicing.loan.domain.event.LoanOriginated;
import dev.architecturelearner.loanservicing.loan.domain.event.LoanPaidInFull;
import dev.architecturelearner.loanservicing.loan.domain.event.PaymentApplied;
import dev.architecturelearner.loanservicing.loan.domain.model.Money;

import java.time.LocalDate;

/**
 * Maps each domain event to its envelope type and its {@code data} JSON, as described by
 * {@code contracts/events/loan/<Event>.v1.json} (ADR-0021). Amounts are decimal strings. The switch has no
 * {@code default}, so a new event does not compile until it is mapped here.
 */
final class OutboxEvents {

    static final String AGGREGATE_TYPE = "Loan";

    /** An event ready to be stored: the {@code loan.<Name>.v1} type and the {@code data} object. */
    record Mapped(String type, ObjectNode data) {
    }

    private static final JsonNodeFactory JSON = JsonNodeFactory.instance;

    private OutboxEvents() {
    }

    static Mapped map(LoanEvent event) {
        return switch (event) {
            case LoanOriginated e -> {
                ObjectNode data = base(e);
                data.put("borrowerId", e.borrower().value().toString());
                data.set("principal", money(e.principal()));
                data.put("annualRatePercent", e.rate().annualPercent().stripTrailingZeros().toPlainString());
                data.put("termMonths", e.term().months());
                yield new Mapped("loan.LoanOriginated.v1", data);
            }
            case LoanActivated e -> new Mapped("loan.LoanActivated.v1", on(base(e), e.on()));
            case PaymentApplied e -> {
                ObjectNode data = base(e);
                data.put("paymentId", e.paymentId().value().toString());
                data.set("applied", money(e.applied()));
                data.set("excess", money(e.excess()));
                yield new Mapped("loan.PaymentApplied.v1", on(data, e.on()));
            }
            case LoanDelinquent e -> {
                ObjectNode data = base(e);
                data.put("daysPastDue", e.daysPastDue());
                yield new Mapped("loan.LoanDelinquent.v1", on(data, e.on()));
            }
            case LoanCured e -> new Mapped("loan.LoanCured.v1", on(base(e), e.on()));
            case LoanPaidInFull e -> new Mapped("loan.LoanPaidInFull.v1", on(base(e), e.on()));
            case LoanClosed e -> new Mapped("loan.LoanClosed.v1", on(base(e), e.on()));
        };
    }

    private static ObjectNode base(LoanEvent event) {
        ObjectNode data = JSON.objectNode();
        data.put("loanId", event.loanId().value().toString());
        return data;
    }

    private static ObjectNode on(ObjectNode data, LocalDate on) {
        data.put("on", on.toString());
        return data;
    }

    private static ObjectNode money(Money money) {
        ObjectNode node = JSON.objectNode();
        node.put("amount", money.amount().toPlainString());
        node.put("currency", money.currency().getCurrencyCode());
        return node;
    }
}
