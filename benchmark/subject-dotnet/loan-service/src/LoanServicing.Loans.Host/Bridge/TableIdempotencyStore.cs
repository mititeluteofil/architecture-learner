using System.Text.Json;
using LoanServicing.Loans.Adapter.Persistence;
using LoanServicing.Loans.Adapter.Web.Idempotency;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.Extensions.Options;

namespace LoanServicing.Loans.Host.Bridge;

/// <summary>
/// Stores the web adapter's idempotent responses in the <c>idempotency_keys</c> table. Only status and body are
/// kept (the table has no headers column), so a replayed 201 does not carry the original Location header.
/// </summary>
public sealed class TableIdempotencyStore(PostgresIdempotencyStore store, IOptions<Microsoft.AspNetCore.Mvc.JsonOptions> json)
    : IIdempotencyStore
{
    private readonly JsonSerializerOptions _options = json.Value.JsonSerializerOptions;

    public IIdempotencyStore.Entry? Find(string key)
    {
        var stored = store.Find(key);
        if (stored is null)
        {
            return null;
        }

        object? body = stored.ResponseBodyJson is null ? null : ReadBody(stored.ResponseBodyJson);
        return new IIdempotencyStore.Entry(stored.RequestHash, new ObjectResult(body) { StatusCode = stored.ResponseStatus });
    }

    public void Save(string key, IIdempotencyStore.Entry entry)
    {
        var response = entry.Response;
        var status = (response as IStatusCodeActionResult)?.StatusCode ?? StatusCodes.Status200OK;
        var value = (response as ObjectResult)?.Value;
        var body = value is null ? null : JsonSerializer.Serialize(value, value.GetType(), _options);
        store.Save(key, new PostgresIdempotencyStore.Stored(entry.RequestHash, status, body));
    }

    private static JsonElement ReadBody(string text)
    {
        using var document = JsonDocument.Parse(text);
        return document.RootElement.Clone();
    }
}
