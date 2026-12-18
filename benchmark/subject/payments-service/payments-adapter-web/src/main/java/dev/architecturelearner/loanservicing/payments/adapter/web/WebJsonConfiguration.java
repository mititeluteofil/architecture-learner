package dev.architecturelearner.loanservicing.payments.adapter.web;

import com.fasterxml.jackson.databind.cfg.CoercionAction;
import com.fasterxml.jackson.databind.cfg.CoercionInputShape;
import com.fasterxml.jackson.databind.type.LogicalType;
import org.springframework.boot.autoconfigure.jackson.Jackson2ObjectMapperBuilderCustomizer;
import org.springframework.context.annotation.Bean;
import org.springframework.context.annotation.Configuration;

@Configuration(proxyBeanMethods = false)
public class WebJsonConfiguration {

    /**
     * Money amounts are strings. By default Jackson turns {@code "amount": 1250.00} into the text "1250.0",
     * silently changing what the client sent, so numbers, and booleans, in string fields are rejected (400).
     */
    @Bean
    Jackson2ObjectMapperBuilderCustomizer rejectScalarsInStrings() {
        return builder -> builder.postConfigurer(mapper -> mapper.coercionConfigFor(LogicalType.Textual)
                .setCoercion(CoercionInputShape.Integer, CoercionAction.Fail)
                .setCoercion(CoercionInputShape.Float, CoercionAction.Fail)
                .setCoercion(CoercionInputShape.Boolean, CoercionAction.Fail));
    }
}
