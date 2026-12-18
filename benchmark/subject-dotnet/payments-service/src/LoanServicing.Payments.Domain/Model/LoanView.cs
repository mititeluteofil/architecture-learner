namespace LoanServicing.Payments.Domain.Model;

/// <summary>What payments-service knows about a loan, learned from loan.events.v1 (ADR-0022). Currency is null until seen.</summary>
public sealed record LoanView(LoanId LoanId, string? Currency, string State, DateTimeOffset UpdatedAt);
