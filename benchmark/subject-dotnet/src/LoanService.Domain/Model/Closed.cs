namespace LoanServicing.LoanService.Domain.Model;

public sealed record Closed(DateOnly On) : LoanState;
