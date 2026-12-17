package dev.architecturelearner.loanservicing.payments;

import org.springframework.boot.autoconfigure.SpringBootApplication;
import org.springframework.boot.builder.SpringApplicationBuilder;

@SpringBootApplication
public class PaymentsServiceApplication {

    /**
     * Configuration is read from {@code payments.yml}, not {@code application.yml}: loan-service has the latter,
     * and both can be on one classpath (the system tests run them in one JVM).
     */
    public static final String CONFIG_NAME = "spring.config.name=payments";

    public static void main(String[] args) {
        new SpringApplicationBuilder(PaymentsServiceApplication.class).properties(CONFIG_NAME).run(args);
    }
}
