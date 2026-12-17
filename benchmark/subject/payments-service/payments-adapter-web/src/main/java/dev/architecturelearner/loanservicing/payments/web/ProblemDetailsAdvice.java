package dev.architecturelearner.loanservicing.payments.web;

import dev.architecturelearner.loanservicing.payments.domain.error.DomainException;
import dev.architecturelearner.loanservicing.payments.domain.error.DuplicateIdempotencyKey;
import dev.architecturelearner.loanservicing.payments.domain.error.IdempotencyConflict;
import dev.architecturelearner.loanservicing.payments.domain.error.InvalidPayment;
import dev.architecturelearner.loanservicing.payments.domain.error.PaymentNotFound;
import dev.architecturelearner.loanservicing.payments.domain.error.SagaConcurrentModification;
import jakarta.validation.ConstraintViolationException;
import org.springframework.http.HttpHeaders;
import org.springframework.http.HttpStatus;
import org.springframework.http.HttpStatusCode;
import org.springframework.http.ProblemDetail;
import org.springframework.http.ResponseEntity;
import org.springframework.web.bind.annotation.ExceptionHandler;
import org.springframework.web.bind.annotation.RestControllerAdvice;
import org.springframework.web.context.request.WebRequest;
import org.springframework.web.servlet.mvc.method.annotation.ResponseEntityExceptionHandler;

import java.net.URI;

/** RFC 9457 Problem Details, with the same shape and codes as loan-service (ADR-0014). */
@RestControllerAdvice
public class ProblemDetailsAdvice extends ResponseEntityExceptionHandler {

    @ExceptionHandler(DomainException.class)
    ResponseEntity<Object> handleDomain(DomainException ex) {
        // Exhaustive: a new DomainException subtype doesn't compile until it's mapped.
        ProblemDetail problem = switch (ex) {
            case PaymentNotFound e -> problem(HttpStatus.NOT_FOUND, "payment-not-found", "Payment not found", e);
            case InvalidPayment e ->
                problem(HttpStatus.UNPROCESSABLE_ENTITY, "unprocessable-payment", "Unprocessable payment", e);
            case IdempotencyConflict e ->
                problem(HttpStatus.UNPROCESSABLE_ENTITY, "idempotency-conflict", "Idempotency key reused", e);
            case DuplicateIdempotencyKey e ->
                problem(HttpStatus.CONFLICT, "duplicate-idempotency-key", "Request in progress", e);
            case SagaConcurrentModification e ->
                problem(HttpStatus.CONFLICT, "concurrent-modification", "Concurrent modification", e);
        };
        problem.setProperty("code", ex.code());
        return respond(problem);
    }

    /** Unknown currency, malformed amount. */
    @ExceptionHandler({IllegalArgumentException.class, ConstraintViolationException.class})
    ResponseEntity<Object> handleValidation(RuntimeException ex) {
        return respond(validation(ex.getMessage()));
    }

    /** Every 400 raised by Spring itself gets the validation type and code. */
    @Override
    protected ResponseEntity<Object> handleExceptionInternal(Exception ex, Object body, HttpHeaders headers,
                                                             HttpStatusCode statusCode, WebRequest request) {
        ResponseEntity<Object> response = super.handleExceptionInternal(ex, body, headers, statusCode, request);
        if (response != null && response.getBody() instanceof ProblemDetail problem
            && problem.getStatus() == HttpStatus.BAD_REQUEST.value()) {
            problem.setType(URI.create("/problems/validation"));
            problem.setProperty("code", "validation");
        }
        return response;
    }

    private static ProblemDetail validation(String detail) {
        ProblemDetail problem = ProblemDetail.forStatusAndDetail(HttpStatus.BAD_REQUEST, detail);
        problem.setType(URI.create("/problems/validation"));
        problem.setTitle("Validation failed");
        problem.setProperty("code", "validation");
        return problem;
    }

    private static ProblemDetail problem(HttpStatus status, String type, String title, Exception ex) {
        ProblemDetail problem = ProblemDetail.forStatusAndDetail(status, ex.getMessage());
        problem.setType(URI.create("/problems/" + type));
        problem.setTitle(title);
        return problem;
    }

    private static ResponseEntity<Object> respond(ProblemDetail problem) {
        return ResponseEntity.status(problem.getStatus()).body(problem);
    }
}
