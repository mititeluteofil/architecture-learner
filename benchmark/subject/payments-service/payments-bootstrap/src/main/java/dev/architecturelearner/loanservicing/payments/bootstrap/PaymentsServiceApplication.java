package dev.architecturelearner.loanservicing.payments.bootstrap;

import org.springframework.boot.autoconfigure.SpringBootApplication;
import org.springframework.boot.builder.SpringApplicationBuilder;

@SpringBootApplication
public class PaymentsServiceApplication {

    /**
     * The settings live in {@code payments-service.yml}, not {@code application.yml}, so that this service and
     * loan-service can share one classpath in the two-service system test without shadowing each other's file.
     */
    public static final String CONFIG_NAME = "spring.config.name=payments-service";

    public static void main(String[] args) {
        new SpringApplicationBuilder(PaymentsServiceApplication.class).properties(CONFIG_NAME).run(args);
    }
}
