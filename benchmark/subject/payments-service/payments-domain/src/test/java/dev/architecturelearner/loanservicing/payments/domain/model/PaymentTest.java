package dev.architecturelearner.loanservicing.payments.domain.model;

import dev.architecturelearner.loanservicing.payments.domain.error.InvalidPayment;
import org.junit.jupiter.api.Test;

import java.math.BigDecimal;
import java.time.LocalDate;
import java.util.Currency;
import java.util.UUID;

import static org.assertj.core.api.Assertions.assertThat;
import static org.assertj.core.api.Assertions.assertThatThrownBy;

class PaymentTest {

    private static final Currency EUR = Currency.getInstance("EUR");
    private static final LocalDate DAY = LocalDate.parse("2026-03-01");

    @Test
    void aReceivedPaymentGetsAVersion7Id() {
        Payment payment = Payment.receive(UUID.randomUUID(), new Money(new BigDecimal("5.00"), EUR), DAY);

        assertThat(payment.id().value().version()).isEqualTo(7);
        assertThat(PaymentId.newId()).isNotEqualTo(PaymentId.newId());
    }

    @Test
    void aPaymentMustBePositive() {
        assertThatThrownBy(() -> Payment.receive(UUID.randomUUID(), Money.zero(EUR), DAY))
                .isInstanceOf(InvalidPayment.class)
                .satisfies(e -> assertThat(((InvalidPayment) e).code()).isEqualTo("invalid-amount"));
        assertThatThrownBy(() -> Payment.receive(UUID.randomUUID(), new Money(new BigDecimal("-1.00"), EUR), DAY))
                .isInstanceOf(InvalidPayment.class);
    }

    @Test
    void errorsHaveStableCodes() {
        assertThat(new InvalidPayment("x").code()).isEqualTo("invalid-amount");
        assertThat(new dev.architecturelearner.loanservicing.payments.domain.error.PaymentNotFound(UUID.randomUUID()).code()).isEqualTo("payment-not-found");
    }
}
