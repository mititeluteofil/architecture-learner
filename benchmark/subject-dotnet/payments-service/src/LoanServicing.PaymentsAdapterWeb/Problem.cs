using System.Buffers;
using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;

namespace LoanServicing.PaymentsAdapterWeb;

/// <summary>
/// An RFC 9457 Problem Details body (ADR-0014). Members come in the order of Spring's <c>ProblemDetail</c>: type, title,
/// status, detail, instance, then the <c>code</c> extension member. A member without a value is left out.
/// </summary>
internal sealed record Problem(int Status, string Type, string? Detail, string? Code)
{
    private static readonly Dictionary<int, string> Titles = new()
    {
        [400] = "Bad Request",
        [404] = "Not Found",
        [405] = "Method Not Allowed",
        [406] = "Not Acceptable",
        [409] = "Conflict",
        [410] = "Gone",
        [415] = "Unsupported Media Type",
        [422] = "Unprocessable Entity",
        [500] = "Internal Server Error",
    };

    /// <summary>Extension members written after <c>code</c>, in order.</summary>
    internal IReadOnlyList<KeyValuePair<string, string>> Extras { get; init; } = [];

    internal Problem With(string name, string value) => this with { Extras = [.. Extras, new(name, value)] };

    internal const string Blank = "about:blank";

    /// <summary>Headers to add to the response, for instance <c>Allow</c>.</summary>
    internal IReadOnlyDictionary<string, string> Headers { get; init; } = new Dictionary<string, string>();

    /// <summary>A problem of ADR-0014: <c>type</c> is <c>/problems/&lt;name&gt;</c> and <c>code</c> is set.</summary>
    internal static Problem Of(int status, string name, string code, string? detail) =>
        new(status, "/problems/" + name, detail, code);

    internal static Problem Validation(string? detail) => Of(400, "validation", "validation", detail);

    /// <summary>A problem raised by the framework itself: <c>about:blank</c> and no <c>code</c>.</summary>
    internal static Problem Plain(int status, string detail) => new(status, Blank, detail, null);

    internal byte[] ToJson(string instance)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
        {
            writer.WriteStartObject();
            writer.WriteString("type", Type);
            writer.WriteString("title", Titles[Status]);
            writer.WriteNumber("status", Status);
            if (Detail is not null)
            {
                writer.WriteString("detail", Detail);
            }

            writer.WriteString("instance", instance);
            if (Code is not null)
            {
                writer.WriteString("code", Code);
            }

            foreach ((string name, string value) in Extras)
            {
                writer.WriteString(name, value);
            }

            writer.WriteEndObject();
        }

        return buffer.WrittenSpan.ToArray();
    }

    /// <summary>
    /// Writes the problem as <c>application/problem+json</c>; a client that accepts <c>application/json</c> but not
    /// the problem type gets <c>application/json</c>, as Spring negotiates it.
    /// </summary>
    internal async Task WriteAsync(HttpContext context)
    {
        HttpResponse response = context.Response;
        byte[] body = ToJson(context.Request.Path.ToUriComponent());
        response.StatusCode = Status;
        foreach ((string name, string value) in Headers)
        {
            response.Headers[name] = value;
        }

        bool problemJson = MediaTypes.Accepts(context.Request, "application/problem+json");
        response.ContentType = problemJson || !MediaTypes.Accepts(context.Request, "application/json")
            ? "application/problem+json"
            : "application/json";
        response.ContentLength = body.Length;
        await response.Body.WriteAsync(body);
    }

    internal ProblemResult ToResult() => new(this);
}

internal sealed class ProblemResult : ActionResult
{
    private readonly Problem _problem;

    internal ProblemResult(Problem problem)
    {
        _problem = problem;
    }

    public override Task ExecuteResultAsync(ActionContext context) => _problem.WriteAsync(context.HttpContext);
}

/// <summary>A JSON response written as Jackson would: <c>application/json</c> with no charset.</summary>
internal sealed class JsonBodyResult : ActionResult
{
    private readonly int _status;
    private readonly string? _location;
    private readonly byte[] _body;

    internal JsonBodyResult(int status, string? location, string json)
    {
        _status = status;
        _location = location;
        _body = System.Text.Encoding.UTF8.GetBytes(json);
    }

    public override async Task ExecuteResultAsync(ActionContext context)
    {
        HttpResponse response = context.HttpContext.Response;
        response.StatusCode = _status;
        if (_location is not null)
        {
            response.Headers[HeaderNames.Location] = _location;
        }

        response.ContentType = "application/json";
        response.ContentLength = _body.Length;
        await response.Body.WriteAsync(_body);
    }
}

/// <summary>Reading of the <c>Accept</c> header, with the compatibility rules of Spring's <c>MediaType</c>.</summary>
internal static class MediaTypes
{
    /// <summary>True when the request has no <c>Accept</c> header, or one entry covers <paramref name="mediaType"/>.</summary>
    internal static bool Accepts(HttpRequest request, string mediaType)
    {
        if (!request.Headers.ContainsKey(HeaderNames.Accept))
        {
            return true;
        }

        IList<MediaTypeHeaderValue> accepted;
        try
        {
            accepted = request.GetTypedHeaders().Accept;
        }
        catch (Exception)
        {
            return false;
        }

        if (accepted.Count == 0)
        {
            return false;
        }

        string[] wanted = mediaType.Split('/');
        return accepted.Any(entry => Covers(entry, wanted[0], wanted[1]));
    }

    private static bool Covers(MediaTypeHeaderValue entry, string type, string subtype)
    {
        string[] parts = (entry.MediaType.Value ?? string.Empty).Split('/');
        if (parts.Length != 2)
        {
            return false;
        }

        if (parts[0] == "*")
        {
            return true;
        }

        if (!parts[0].Equals(type, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (parts[1] == "*" || parts[1].Equals(subtype, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        // application/*+json covers only a subtype with a +json suffix.
        if (parts[1].StartsWith("*+", StringComparison.Ordinal))
        {
            return subtype.EndsWith(parts[1][1..], StringComparison.OrdinalIgnoreCase);
        }

        return false;
    }
}
