namespace LoanServicing.LoanService.Domain.Model;

public sealed record Active(DateOnly Since) : LoanState;
