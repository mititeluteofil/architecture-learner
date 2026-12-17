package dev.architecturelearner.loanservicing.loan.adapter.web;

import dev.architecturelearner.loanservicing.loan.application.error.ConcurrentModification;
import dev.architecturelearner.loanservicing.loan.domain.error.CurrencyMismatch;
import dev.architecturelearner.loanservicing.loan.domain.error.DomainException;
import dev.architecturelearner.loanservicing.loan.domain.error.IllegalTransition;
import dev.architecturelearner.loanservicing.loan.domain.error.InvalidAmount;
import dev.architecturelearner.loanservicing.loan.domain.error.LoanNotFound;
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

    /** The switch is exhaustive over the sealed hierarchy: a new domain exception does not compile until mapped. */
    @ExceptionHandler(DomainException.class)
    ResponseEntity<Object> domain(DomainException e) {
        return switch (e) {
            case LoanNotFound x -> problem(HttpStatus.NOT_FOUND, "loan-not-found", x.code(), x.getMessage());
            case IllegalTransition x -> problem(HttpStatus.CONFLICT, "illegal-transition", x.code(), x.getMessage());
            case CurrencyMismatch x ->
                    problem(HttpStatus.UNPROCESSABLE_ENTITY, "unprocessable-amount", x.code(), x.getMessage());
            case InvalidAmount x ->
                    problem(HttpStatus.UNPROCESSABLE_ENTITY, "unprocessable-amount", x.code(), x.getMessage());
        };
    }

    /** ADR-0019: the request was valid but lost a race; the client may retry. Not a DomainException (ADR-0007). */
    @ExceptionHandler(ConcurrentModification.class)
    ResponseEntity<Object> concurrentModification(ConcurrentModification e) {
        return problem(HttpStatus.CONFLICT, "concurrent-modification", "concurrent-modification", e.getMessage());
    }

    /** The old payment route: 410 Gone, pointing to the new one. */
    @ExceptionHandler(PaymentsMoved.class)
    ResponseEntity<Object> paymentsMoved(PaymentsMoved e) {
        ResponseEntity<Object> response = problem(HttpStatus.GONE, "payments-moved", "payments-moved", e.getMessage());
        ((ProblemDetail) response.getBody()).setProperty("replacement", "POST /v1/payments");
        return response;
    }

    @ExceptionHandler(IdempotencyConflict.class)
    ResponseEntity<Object> idempotencyConflict(IdempotencyConflict e) {
        return problem(HttpStatus.UNPROCESSABLE_ENTITY, "idempotency-conflict", "idempotency-conflict",
                e.getMessage());
    }

    /** Bad header values (the generated interfaces are {@code @Validated}) and domain value-object checks. */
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
