package dev.architecturelearner.loanservicing.payments.adapter.web;

import com.fasterxml.jackson.databind.cfg.CoercionAction;
import com.fasterxml.jackson.databind.cfg.CoercionInputShape;
import com.fasterxml.jackson.databind.type.LogicalType;
import org.springframework.boot.autoconfigure.jackson.Jackson2ObjectMapperBuilderCustomizer;
import org.springframework.context.annotation.Bean;
import org.springframework.context.annotation.Configuration;

/** Money is a string on the wire: Jackson must not coerce {@code 1250.00} into a text field. */
@Configuration(proxyBeanMethods = false)
public class StrictStringsConfig {

    @Bean
    Jackson2ObjectMapperBuilderCustomizer rejectNumbersAsStrings() {
        return builder -> builder.postConfigurer(mapper -> {
            var coercion = mapper.coercionConfigFor(LogicalType.Textual);
            coercion.setCoercion(CoercionInputShape.Integer, CoercionAction.Fail);
            coercion.setCoercion(CoercionInputShape.Float, CoercionAction.Fail);
            coercion.setCoercion(CoercionInputShape.Boolean, CoercionAction.Fail);
        });
    }
}
