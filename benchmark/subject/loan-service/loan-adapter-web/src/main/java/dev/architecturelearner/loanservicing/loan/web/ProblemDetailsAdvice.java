package dev.architecturelearner.loanservicing.loan.web;

import dev.architecturelearner.loanservicing.loan.domain.error.ConcurrentModification;
import dev.architecturelearner.loanservicing.loan.domain.error.CurrencyMismatch;
import dev.architecturelearner.loanservicing.loan.domain.error.DomainException;
import dev.architecturelearner.loanservicing.loan.domain.error.IllegalTransition;
import dev.architecturelearner.loanservicing.loan.domain.error.InvalidAmount;
import dev.architecturelearner.loanservicing.loan.domain.error.LoanNotFound;
import dev.architecturelearner.loanservicing.loan.web.idempotency.IdempotencyConflict;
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

/** RFC 9457 Problem Details and the error mapping table (ADR-0014). */
@RestControllerAdvice
public class ProblemDetailsAdvice extends ResponseEntityExceptionHandler {

    @ExceptionHandler(DomainException.class)
    ResponseEntity<Object> handleDomain(DomainException ex) {
        // Exhaustive: a new DomainException subtype doesn't compile until it's mapped.
        ProblemDetail problem = switch (ex) {
            case LoanNotFound e -> problem(HttpStatus.NOT_FOUND, "loan-not-found", "Loan not found", e);
            case IllegalTransition e -> problem(HttpStatus.CONFLICT, "illegal-transition", "Illegal transition", e);
            case ConcurrentModification e ->
                problem(HttpStatus.CONFLICT, "concurrent-modification", "Concurrent modification", e);
            case CurrencyMismatch e ->
                problem(HttpStatus.UNPROCESSABLE_ENTITY, "unprocessable-amount", "Unprocessable amount", e);
            case InvalidAmount e ->
                problem(HttpStatus.UNPROCESSABLE_ENTITY, "unprocessable-amount", "Unprocessable amount", e);
        };
        problem.setProperty("code", ex.code());
        return respond(problem);
    }

    @ExceptionHandler(IdempotencyConflict.class)
    ResponseEntity<Object> handleIdempotencyConflict(IdempotencyConflict ex) {
        ProblemDetail problem = problem(HttpStatus.UNPROCESSABLE_ENTITY, "idempotency-conflict",
            "Idempotency key reused", ex);
        problem.setProperty("code", "idempotency-conflict");
        return respond(problem);
    }

    /** The removed payments endpoint: 410, with a pointer to where payments go now. */
    @ExceptionHandler(PaymentEndpointGone.class)
    ResponseEntity<Object> handleGone(PaymentEndpointGone ex) {
        ProblemDetail problem = problem(HttpStatus.GONE, "gone", "Endpoint removed", ex);
        problem.setProperty("code", "gone");
        problem.setProperty("alternate", PaymentEndpointGone.ALTERNATE);
        return respond(problem);
    }

    /** Bad UUID version, term or rate out of range, unknown currency, malformed amount. */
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
