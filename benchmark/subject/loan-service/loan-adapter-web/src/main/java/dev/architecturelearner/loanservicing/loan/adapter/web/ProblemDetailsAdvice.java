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
import org.springframework.web.bind.annotation.ExceptionHandler;
import org.springframework.web.bind.annotation.RestControllerAdvice;
import org.springframework.web.context.request.WebRequest;
import org.springframework.web.servlet.mvc.method.annotation.ResponseEntityExceptionHandler;

import java.net.URI;

/**
 * RFC 9457 Problem Details (ADR-0014). The switch over the sealed {@link DomainException} has no
 * {@code default}, so a new domain exception does not compile until it is mapped here.
 * Every problem carries a stable {@code code} member; clients branch on it, not on the text.
 */
@RestControllerAdvice
public class ProblemDetailsAdvice extends ResponseEntityExceptionHandler {

    private static final Logger LOG = LoggerFactory.getLogger(ProblemDetailsAdvice.class);

    static final String VALIDATION = "validation";
    static final String UNPROCESSABLE_AMOUNT = "unprocessable-amount";

    @ExceptionHandler(DomainException.class)
    ResponseEntity<ProblemDetail> handleDomain(DomainException ex) {
        ProblemDetail problem = switch (ex) {
            case LoanNotFound e -> problem(HttpStatus.NOT_FOUND, e.code(), e.code(), "Loan not found", e);
            case IllegalTransition e -> problem(HttpStatus.CONFLICT, e.code(), e.code(), "Illegal transition", e);
            case CurrencyMismatch e ->
                    problem(HttpStatus.UNPROCESSABLE_ENTITY, UNPROCESSABLE_AMOUNT, e.code(), "Currency mismatch", e);
            case InvalidAmount e ->
                    problem(HttpStatus.UNPROCESSABLE_ENTITY, UNPROCESSABLE_AMOUNT, e.code(), "Invalid amount", e);
        };
        return respond(problem);
    }

    /** Optimistic-locking failure (ADR-0019). Not a domain error, so it has its own handler; the client may retry. */
    @ExceptionHandler(ConcurrentModification.class)
    ResponseEntity<ProblemDetail> handleConcurrentModification(ConcurrentModification ex) {
        return respond(problem(HttpStatus.CONFLICT, ConcurrentModification.CODE, ConcurrentModification.CODE,
                "Concurrent modification", ex));
    }

    @ExceptionHandler(PaymentsMoved.class)
    ResponseEntity<ProblemDetail> handlePaymentsMoved(PaymentsMoved ex) {
        ProblemDetail problem = problem(HttpStatus.GONE, PaymentsMoved.CODE, PaymentsMoved.CODE, "Payments moved", ex);
        problem.setProperty("paymentsEndpoint", PaymentsMoved.PAYMENTS_ENDPOINT);
        return respond(problem);
    }

    @ExceptionHandler(IdempotencyConflict.class)
    ResponseEntity<ProblemDetail> handleIdempotencyConflict(IdempotencyConflict ex) {
        return respond(problem(HttpStatus.UNPROCESSABLE_ENTITY, IdempotencyConflict.CODE, IdempotencyConflict.CODE,
                "Idempotency key reused", ex));
    }

    /**
     * The domain throws this for client mistakes (non-v7 id, payment before activation, rate out of range).
     * Logged at WARN, so a genuine bug that surfaces as a 400 stays visible.
     */
    @ExceptionHandler(IllegalArgumentException.class)
    ResponseEntity<ProblemDetail> handleIllegalArgument(IllegalArgumentException ex) {
        LOG.warn("Rejected request with IllegalArgumentException: {}", ex.getMessage(), ex);
        return respond(validation(ex.getMessage()));
    }

    /** Method-level constraints (header size) enforced by the validated generated interfaces. */
    @ExceptionHandler(ConstraintViolationException.class)
    ResponseEntity<ProblemDetail> handleConstraintViolation(ConstraintViolationException ex) {
        return respond(validation(ex.getMessage()));
    }

    /** Bean validation, missing header, unreadable JSON and bad UUIDs all come through here as 400. */
    @Override
    protected ResponseEntity<Object> handleExceptionInternal(Exception ex, Object body, HttpHeaders headers,
                                                             HttpStatusCode statusCode, WebRequest request) {
        ResponseEntity<Object> response = super.handleExceptionInternal(ex, body, headers, statusCode, request);
        // The superclass builds the ProblemDetail for most exceptions, so it is only available here.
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
