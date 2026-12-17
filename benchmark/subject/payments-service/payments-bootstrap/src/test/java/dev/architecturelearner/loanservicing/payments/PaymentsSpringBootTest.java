package dev.architecturelearner.loanservicing.payments;

import org.springframework.boot.test.context.SpringBootTest;

import java.lang.annotation.ElementType;
import java.lang.annotation.Retention;
import java.lang.annotation.RetentionPolicy;
import java.lang.annotation.Target;

/** A Spring Boot test that reads {@code payments.yml}/{@code payments.properties} instead of application.*. */
@Target(ElementType.TYPE)
@Retention(RetentionPolicy.RUNTIME)
@SpringBootTest(webEnvironment = SpringBootTest.WebEnvironment.RANDOM_PORT,
    properties = PaymentsServiceApplication.CONFIG_NAME)
public @interface PaymentsSpringBootTest {
}
