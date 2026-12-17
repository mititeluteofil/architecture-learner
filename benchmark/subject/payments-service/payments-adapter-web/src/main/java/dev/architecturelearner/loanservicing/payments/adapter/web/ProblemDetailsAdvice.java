package dev.architecturelearner.loanservicing.payments.adapter.web;

import dev.architecturelearner.loanservicing.payments.domain.error.InvalidPayment;
import dev.architecturelearner.loanservicing.payments.domain.error.PaymentNotFound;
import dev.architecturelearner.loanservicing.payments.domain.error.PaymentsException;
import jakarta.validation.ConstraintViolationException;
import org.slf4j.Logger;
import org.slf4j.LoggerFactory;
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

/**
 * RFC 9457 Problem Details, as in loan-service (ADR-0014). The switch over the sealed {@link PaymentsException}
 * has no {@code default}, so a new payments error does not compile until it is mapped here.
 */
@RestControllerAdvice
public class ProblemDetailsAdvice extends ResponseEntityExceptionHandler {

    private static final Logger LOG = LoggerFactory.getLogger(ProblemDetailsAdvice.class);

    static final String VALIDATION = "validation";

    @ExceptionHandler(PaymentsException.class)
    ResponseEntity<ProblemDetail> handlePayments(PaymentsException ex) {
        ProblemDetail problem = switch (ex) {
            case PaymentNotFound e -> problem(HttpStatus.NOT_FOUND, e.code(), e.code(), "Payment not found", e);
            case InvalidPayment e -> problem(HttpStatus.UNPROCESSABLE_ENTITY, e.code(), e.code(), "Invalid amount", e);
        };
        return respond(problem);
    }

    @ExceptionHandler(IdempotencyConflict.class)
    ResponseEntity<ProblemDetail> handleIdempotencyConflict(IdempotencyConflict ex) {
        return respond(problem(HttpStatus.UNPROCESSABLE_ENTITY, IdempotencyConflict.CODE, IdempotencyConflict.CODE,
                "Idempotency key reused", ex));
    }

    /** The domain throws this for client mistakes such as an unknown currency. Logged at WARN. */
    @ExceptionHandler(IllegalArgumentException.class)
    ResponseEntity<ProblemDetail> handleIllegalArgument(IllegalArgumentException ex) {
        LOG.warn("Rejected request with IllegalArgumentException: {}", ex.getMessage(), ex);
        return respond(validation(ex.getMessage()));
    }

    @ExceptionHandler(ConstraintViolationException.class)
    ResponseEntity<ProblemDetail> handleConstraintViolation(ConstraintViolationException ex) {
        return respond(validation(ex.getMessage()));
    }

    /** Bean validation, missing header, unreadable JSON and bad UUIDs all come through here as 400. */
    @Override
    protected ResponseEntity<Object> handleExceptionInternal(Exception ex, Object body, HttpHeaders headers,
                                                             HttpStatusCode statusCode, WebRequest request) {
        ResponseEntity<Object> response = super.handleExceptionInternal(ex, body, headers, statusCode, request);
        if (response != null && response.getBody() instanceof ProblemDetail problem
                && statusCode.value() == HttpStatus.BAD_REQUEST.value()) {
            problem.setType(typeOf(VALIDATION));
            problem.setProperty("code", VALIDATION);
        }
        return response;
    }

    private static ProblemDetail validation(String detail) {
        ProblemDetail problem = ProblemDetail.forStatusAndDetail(HttpStatus.BAD_REQUEST, detail);
        problem.setType(typeOf(VALIDATION));
        problem.setTitle("Validation failed");
        problem.setProperty("code", VALIDATION);
        return problem;
    }

    private static ProblemDetail problem(HttpStatus status, String type, String code, String title, Exception ex) {
        ProblemDetail problem = ProblemDetail.forStatusAndDetail(status, ex.getMessage());
        problem.setType(typeOf(type));
        problem.setTitle(title);
        problem.setProperty("code", code);
        return problem;
    }

    private static URI typeOf(String slug) {
        return URI.create("/problems/" + slug);
    }

    private static ResponseEntity<ProblemDetail> respond(ProblemDetail problem) {
        return ResponseEntity.status(problem.getStatus()).body(problem);
    }
}
