using Microsoft.AspNetCore.Mvc;

namespace LoanServicing.Loans.Adapter.Web.Idempotency;

/// <summary>Stores the response of the first request per Idempotency-Key (ADR-0015). Backed by a table from P5 (the in-memory store stays for web tests).</summary>
public interface IIdempotencyStore
{
    Entry? Find(string key);

    void Save(string key, Entry entry);

    sealed record Entry(string RequestHash, IActionResult Response);
}
