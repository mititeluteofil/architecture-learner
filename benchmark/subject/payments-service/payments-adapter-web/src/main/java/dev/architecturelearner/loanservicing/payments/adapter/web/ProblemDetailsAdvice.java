package dev.architecturelearner.loanservicing.payments.adapter.web;

import dev.architecturelearner.loanservicing.payments.domain.error.DomainException;
import dev.architecturelearner.loanservicing.payments.domain.error.InvalidPayment;
import dev.architecturelearner.loanservicing.payments.domain.error.PaymentNotFound;
import jakarta.validation.ConstraintViolationException;
import org.slf4j.Logger;
import org.slf4j.LoggerFactory;
import org.springframework.http.HttpHeaders;
import org.springframework.http.HttpStatus;
import org.springframework.http.HttpStatusCode;
import org.springframework.http.ProblemDetail;
import org.springframework.http.ResponseEntity;
import org.springframework.lang.Nullable;
import org.springframework.web.bind.annotation.ExceptionHandler;
import org.springframework.web.bind.annotation.RestControllerAdvice;
import org.springframework.web.context.request.WebRequest;
import org.springframework.web.servlet.mvc.method.annotation.ResponseEntityExceptionHandler;

import java.net.URI;

/**
 * Maps errors to RFC 9457 Problem Details (ADR-0014). {@code type} is {@code /problems/<name>} and the body adds a
 * {@code code} extension member; clients branch on {@code code}, never on message text.
 */
@RestControllerAdvice
public class ProblemDetailsAdvice extends ResponseEntityExceptionHandler {

    private static final Logger LOG = LoggerFactory.getLogger(ProblemDetailsAdvice.class);

    /** Exhaustive over the sealed hierarchy: a new domain exception does not compile until it is mapped. */
    @ExceptionHandler(DomainException.class)
    ResponseEntity<Object> domain(DomainException e) {
        return switch (e) {
            case PaymentNotFound x -> problem(HttpStatus.NOT_FOUND, "payment-not-found", x.code(), x.getMessage());
            case InvalidPayment x -> problem(HttpStatus.UNPROCESSABLE_ENTITY, "invalid-payment", x.code(), x.getMessage());
        };
    }

    @ExceptionHandler(IdempotencyConflict.class)
    ResponseEntity<Object> idempotencyConflict(IdempotencyConflict e) {
        return problem(HttpStatus.UNPROCESSABLE_ENTITY, "idempotency-conflict", "idempotency-conflict",
                e.getMessage());
    }

    /** Bad header values (the generated interfaces are {@code @Validated}), bad ids and unknown currencies. */
    @ExceptionHandler({ConstraintViolationException.class, IllegalArgumentException.class})
    ResponseEntity<Object> validation(RuntimeException e) {
        return problem(HttpStatus.BAD_REQUEST, "validation", "validation", e.getMessage());
    }

    @ExceptionHandler(Exception.class)
    ResponseEntity<Object> unexpected(Exception e) {
        LOG.error("Unhandled exception", e);
        return problem(HttpStatus.INTERNAL_SERVER_ERROR, "internal-error", "internal-error",
                "An unexpected error occurred");
    }

    /** Every 400 raised by Spring MVC itself (unreadable body, bad parameter, missing header) is a validation error. */
    @Override
    protected ResponseEntity<Object> handleExceptionInternal(Exception ex, @Nullable Object body, HttpHeaders headers,
                                                             HttpStatusCode statusCode, WebRequest request) {
        ResponseEntity<Object> response = super.handleExceptionInternal(ex, body, headers, statusCode, request);
        if (response != null && response.getBody() instanceof ProblemDetail detail
                && statusCode.value() == HttpStatus.BAD_REQUEST.value()) {
            detail.setType(URI.create("/problems/validation"));
            detail.setProperty("code", "validation");
        }
        return response;
    }

    private static ResponseEntity<Object> problem(HttpStatus status, String type, String code, String detail) {
        ProblemDetail problem = ProblemDetail.forStatusAndDetail(status, detail);
        problem.setType(URI.create("/problems/" + type));
        problem.setTitle(status.getReasonPhrase());
        problem.setProperty("code", code);
        return ResponseEntity.status(status).body(problem);
    }
}
