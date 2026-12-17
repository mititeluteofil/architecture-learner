namespace LoanServicing.LoanService.Domain.Model;

public sealed record PaidInFull(DateOnly On) : LoanState;
