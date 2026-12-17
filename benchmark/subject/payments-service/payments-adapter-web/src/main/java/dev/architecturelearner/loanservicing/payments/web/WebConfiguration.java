package dev.architecturelearner.loanservicing.payments.web;

import org.springframework.context.annotation.Bean;
import org.springframework.context.annotation.Configuration;

@Configuration(proxyBeanMethods = false)
public class WebConfiguration {

    @Bean
    PaymentWebMapper paymentWebMapper() {
        return new PaymentWebMapper();
    }
}
