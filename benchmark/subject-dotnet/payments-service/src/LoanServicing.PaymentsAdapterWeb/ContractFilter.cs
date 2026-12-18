using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.Net.Http.Headers;

namespace LoanServicing.PaymentsAdapterWeb;

/// <summary>
/// The request-line and header rules of the contract that ASP.NET routing is looser about than Spring MVC, checked
/// before the arguments are bound and in the order Spring uses: the path (exact case, no trailing slash), then the
/// body's media type (415) and last the <c>Accept</c> header (406).
/// </summary>
public sealed class ContractFilter : IResourceFilter
{
    private const string Json = "application/json";

    public void OnResourceExecuting(ResourceExecutingContext context)
    {
        HttpRequest request = context.HttpContext.Request;
        if (context.ActionDescriptor.AttributeRouteInfo?.Template is { } template
            && !PathMatches(template, request.Path.Value ?? string.Empty))
        {
            context.Result = Unmatched(request.Method, request.Path.Value ?? string.Empty).ToResult();
            return;
        }

        bool hasBody = context.ActionDescriptor.Parameters.Any(p => p.BindingInfo?.BindingSource == BindingSource.Body);
        if (hasBody && !IsJson(request))
        {
            string contentType = string.IsNullOrEmpty(request.ContentType) ? "application/octet-stream" : request.ContentType;
            context.Result = (Problem.Plain(415, "Content-Type '" + contentType + "' is not supported.") with
            {
                Headers = new Dictionary<string, string> { [HeaderNames.Accept] = Json },
            }).ToResult();
            return;
        }

        if (!MediaTypes.Accepts(request, Json))
        {
            context.Result = Problem.Plain(406, "Acceptable representations: [" + Json + "].").ToResult();
        }
    }

    public void OnResourceExecuted(ResourceExecutedContext context)
    {
    }

    /// <summary>What Spring answers when no controller maps the path: its resource handler, which only serves GET and HEAD.</summary>
    internal static Problem Unmatched(string method, string path)
    {
        if (HttpMethods.IsGet(method) || HttpMethods.IsHead(method))
        {
            return Problem.Plain(404, "No static resource " + path.TrimStart('/') + ".");
        }

        return MethodNotAllowed(method, "GET,HEAD");
    }

    internal static Problem MethodNotAllowed(string method, string allow) =>
        Problem.Plain(405, "Method '" + method + "' is not supported.") with
        {
            Headers = new Dictionary<string, string> { [HeaderNames.Allow] = allow },
        };

    private static bool IsJson(HttpRequest request)
    {
        if (string.IsNullOrEmpty(request.ContentType) || !MediaTypeHeaderValue.TryParse(request.ContentType, out MediaTypeHeaderValue? type))
        {
            return false;
        }

        return string.Equals(type.MediaType.Value, Json, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Literal segments match in exact case and the segment count is exact, so a trailing slash does not match.</summary>
    private static bool PathMatches(string template, string path)
    {
        string[] expected = template.Split('/');
        string[] actual = path.TrimStart('/').Split('/');
        if (expected.Length != actual.Length)
        {
            return false;
        }

        for (int i = 0; i < expected.Length; i++)
        {
            bool parameter = expected[i].StartsWith('{') && expected[i].EndsWith('}');
            if (parameter ? actual[i].Length == 0 : !string.Equals(expected[i], actual[i], StringComparison.Ordinal))
            {
                return false;
            }
        }

        return true;
    }
}
