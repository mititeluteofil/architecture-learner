package dev.architecturelearner.loanservicing.payments.domain.model;

import dev.architecturelearner.loanservicing.payments.domain.error.InvalidPayment;
import org.junit.jupiter.api.Test;

import java.math.BigDecimal;
import java.time.LocalDate;
import java.util.Currency;

import static org.assertj.core.api.Assertions.assertThat;
import static org.assertj.core.api.Assertions.assertThatThrownBy;

class PaymentModelTest {

    private static final Currency EUR = Currency.getInstance("EUR");

    private static Money eur(String amount) {
        return new Money(new BigDecimal(amount), EUR);
    }

    @Test
    void moneyKeepsTheCurrencysScaleAndRefusesRounding() {
        assertThat(eur("5").amount()).hasToString("5.00");
        assertThatThrownBy(() -> eur("5.001")).isInstanceOf(InvalidPayment.class);
        assertThatThrownBy(() -> eur("-1.00")).isInstanceOf(InvalidPayment.class);
    }

    @Test
    void moneyOfTwoCurrenciesDoesNotMix() {
        assertThatThrownBy(() -> eur("1.00").plus(new Money(BigDecimal.ONE, Currency.getInstance("USD"))))
                .isInstanceOf(InvalidPayment.class);
    }

    @Test
    void aPaymentMustBePositive() {
        assertThatThrownBy(() -> Payment.receive(PaymentId.newId(), new LoanId(java.util.UUID.randomUUID()),
                eur("0.00"), LocalDate.now())).isInstanceOf(InvalidPayment.class);
    }

    @Test
    void refundAmountsAreTheExcessOrTheWholePayment() {
        Payment payment = Payment.receive(PaymentId.newId(), new LoanId(java.util.UUID.randomUUID()), eur("100.00"),
                LocalDate.now());

        assertThat(payment.refundAmount(RefundReason.REJECTED)).isEqualTo(eur("100.00"));
        assertThat(payment.withApplication(eur("80.00"), eur("20.00")).refundAmount(RefundReason.EXCESS))
                .isEqualTo(eur("20.00"));
    }

    @Test
    void paymentIdsAreV7AndIncreaseWithTime() throws Exception {
        PaymentId first = PaymentId.newId();
        Thread.sleep(2);
        PaymentId second = PaymentId.newId();

        assertThat(first.value().version()).isEqualTo(7);
        assertThat(first.value().toString()).isLessThan(second.value().toString());
    }

    @Test
    void aRefundCountsItsAttempts() {
        Refund refund = Refund.request(PaymentId.newId(), eur("1.00"), RefundReason.EXCESS);

        assertThat(refund.failed(false)).extracting(Refund::status, Refund::attempts)
                .containsExactly(Refund.Status.PENDING, 1);
        assertThat(refund.failed(true).status()).isEqualTo(Refund.Status.FAILED);
        assertThat(refund.succeeded().status()).isEqualTo(Refund.Status.SUCCEEDED);
    }
}
