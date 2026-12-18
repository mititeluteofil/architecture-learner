using Microsoft.AspNetCore.Mvc;

namespace LoanServicing.Loans.Adapter.Web.Idempotency;

/// <summary>Stores the response of the first request per Idempotency-Key (ADR-0015). Replaced by a table in P5.</summary>
public interface IIdempotencyStore
{
    Entry? Find(string key);

    void Save(string key, Entry entry);

    sealed record Entry(string RequestHash, IActionResult Response);
}
