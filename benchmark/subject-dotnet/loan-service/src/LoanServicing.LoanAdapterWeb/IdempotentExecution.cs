using System.Security.Cryptography;
using System.Text;
using LoanServicing.LoanApplication.Port.Out;
using Microsoft.AspNetCore.Mvc;

namespace LoanServicing.LoanAdapterWeb;

/// <summary>What a POST answers: the HTTP status, the body and an optional <c>Location</c>.</summary>
internal readonly record struct Reply(int Status, object Body, string? Location = null);

/// <summary>
/// Runs a POST at most once per idempotency key (ADR-0015). The stored key is the scope (operation and loan) plus the
/// client's key, so one key used on another endpoint or loan is a different request. Only successful responses are
/// stored, because the store never sees an exception.
/// </summary>
public sealed class IdempotentExecution
{
    private readonly IIdempotencyStore _store;

    public IdempotentExecution(IIdempotencyStore store)
    {
        _store = store;
    }

    /// <param name="scope">Operation and target, for example <c>payment:&lt;loanId&gt;</c>.</param>
    /// <param name="clientKey">The <c>Idempotency-Key</c> header, or null when the client sent none.</param>
    /// <param name="request">The request body (or null); its JSON is hashed, so white space does not matter.</param>
    /// <param name="action">Runs the use case; called at most once per key.</param>
    internal ActionResult Run(string scope, string? clientKey, object? request, Func<Reply> action)
    {
        if (clientKey is null)
        {
            Reply reply = action();
            return new JsonBodyResult(reply.Status, reply.Location, WebJson.Serialize(reply.Body));
        }

        string key = scope + "|" + clientKey;
        string hash = Sha256(WebJson.Serialize(request));
        IIdempotencyStore.StoredResponse stored = _store.ComputeIfAbsent(key, () =>
        {
            Reply reply = action();
            return new IIdempotencyStore.StoredResponse(hash, reply.Status, reply.Location, WebJson.Serialize(reply.Body));
        });
        if (stored.RequestHash != hash)
        {
            throw new IdempotencyConflict(clientKey);
        }

        return new JsonBodyResult(stored.Status, stored.Location, stored.Body);
    }

    private static string Sha256(string text) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
}
