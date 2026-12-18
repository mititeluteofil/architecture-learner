using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.Extensions.Options;

namespace LoanServicing.Loans.Adapter.Web.Idempotency;

/// <summary>Runs a POST once per Idempotency-Key; replays the stored 2xx response for the same request.</summary>
public sealed class IdempotentExecutor
{
    private const int Stripes = 64;
    private const int MaxKeyLength = 255;

    private readonly IIdempotencyStore _store;
    private readonly ITransactionWrapper _transaction;
    private readonly JsonSerializerOptions _hashOptions;
    private readonly Lock[] _locks = new Lock[Stripes];

    public IdempotentExecutor(IIdempotencyStore store, IOptions<JsonOptions> jsonOptions,
        ITransactionWrapper transaction)
    {
        _store = store;
        _transaction = transaction;
        // Jackson ignores unknown fields, so the generated AdditionalProperties must not change the hash.
        _hashOptions = new JsonSerializerOptions(jsonOptions.Value.JsonSerializerOptions)
        {
            TypeInfoResolver = new DefaultJsonTypeInfoResolver
            {
                Modifiers = { DropExtensionData },
            },
        };
        for (var i = 0; i < Stripes; i++)
        {
            _locks[i] = new Lock();
        }
    }

    /// <summary>The operation names the use case and its path variables, so a key can't be reused across them.</summary>
    public ActionResult<T> Execute<T>(string? key, string operation, object? request, Func<ActionResult<T>> action)
    {
        if (key is null)
        {
            return action();
        }

        if (key.Length is < 1 or > MaxKeyLength)
        {
            throw new ArgumentException($"Idempotency-Key must be 1 to {MaxKeyLength} characters long");
        }

        var hash = Hash(operation, request);
        lock (_locks[(uint)key.GetHashCode() % Stripes])
        {
            // The lock stays outside the transaction so a replay waits for the first request's commit.
            return _transaction.InTransaction(() =>
            {
                var existing = _store.Find(key);
                if (existing is not null)
                {
                    if (existing.RequestHash != hash)
                    {
                        throw new IdempotencyConflict(key);
                    }

                    return (ActionResult<T>)(ActionResult)existing.Response;
                }

                var response = action();
                var result = response.Result ?? new OkObjectResult(response.Value);
                if (result is IStatusCodeActionResult { StatusCode: >= 200 and < 300 })
                {
                    _store.Save(key, new IIdempotencyStore.Entry(hash, result));
                }

                return response;
            });
        }
    }

    private static void DropExtensionData(JsonTypeInfo type)
    {
        for (var i = type.Properties.Count - 1; i >= 0; i--)
        {
            if (type.Properties[i].IsExtensionData)
            {
                type.Properties.RemoveAt(i);
            }
        }
    }

    private string Hash(string operation, object? request)
    {
        var body = request is null ? "" : JsonSerializer.Serialize(request, request.GetType(), _hashOptions);
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(operation + "\n" + body)));
    }
}
