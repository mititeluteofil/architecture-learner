using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LoanServicing.PaymentsService.Application.Port.Out;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace LoanServicing.PaymentsService.Adapter.Web;

/// <summary>
/// Runs a POST at most once per <c>Idempotency-Key</c> (ADR-0015). The request hash is SHA-256 over method, path
/// and canonical JSON body, so one key cannot be reused on another loan or endpoint. Only successful responses
/// are stored; a failed request can be retried with the same key. Without a key the action simply runs.
/// </summary>
public sealed class IdempotentRequests(
    IIdempotencyStore store, IOptions<JsonOptions> json, IHttpContextAccessor accessor)
{
    private const int MaxKeyLength = 255;

    /// <summary>Status and body to answer with, whether freshly produced or replayed.</summary>
    public sealed record Outcome<R>(int Status, R? Body);

    private JsonSerializerOptions Json => json.Value.JsonSerializerOptions;

    public Outcome<R> Execute<R>(string? key, object? requestBody, int successStatus, Func<R> action)
        where R : class
    {
        if (key is null)
        {
            return new Outcome<R>(successStatus, action());
        }

        var (entry, hash) = Run(key, requestBody, () =>
        {
            var body = action();
            return new IIdempotencyStore.Response(successStatus, Write(body));
        });
        if (entry.RequestHash != hash)
        {
            throw new IdempotencyConflict(key);
        }

        var stored = entry.Response;
        return new Outcome<R>(stored.Status, stored.Body is null ? null : JsonSerializer.Deserialize<R>(stored.Body, Json));
    }

    /// <summary>For actions without a response body; returns the status to answer with.</summary>
    public int Execute(string? key, object? requestBody, int successStatus, Action action)
    {
        if (key is null)
        {
            action();
            return successStatus;
        }

        var (entry, hash) = Run(key, requestBody, () =>
        {
            action();
            return new IIdempotencyStore.Response(successStatus, null);
        });
        if (entry.RequestHash != hash)
        {
            throw new IdempotencyConflict(key);
        }

        return entry.Response.Status;
    }

    private (IIdempotencyStore.Entry Entry, string Hash) Run(
        string key, object? requestBody, Func<IIdempotencyStore.Response> first)
    {
        // Stands in for the header constraint (minLength 1, maxLength 255) Java enforces on the interface.
        if (key.Length is < 1 or > MaxKeyLength)
        {
            throw new ArgumentException($"Idempotency-Key must be between 1 and {MaxKeyLength} characters");
        }

        var hash = Hash(requestBody);
        return (store.GetOrStore(key, hash, first), hash);
    }

    private string Hash(object? requestBody)
    {
        var request = accessor.HttpContext?.Request
            ?? throw new InvalidOperationException("No current HTTP request");
        var canonical = $"{request.Method}\n{request.PathBase}{request.Path}\n"
            + (requestBody is null ? "" : Write(requestBody));
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)));
    }

    private string Write(object value) => JsonSerializer.Serialize(value, value.GetType(), Json);
}
