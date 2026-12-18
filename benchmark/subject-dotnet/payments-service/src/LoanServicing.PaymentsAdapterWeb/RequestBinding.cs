using System.Globalization;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.Formatters;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.ModelBinding.Metadata;

namespace LoanServicing.PaymentsAdapterWeb;

/// <summary>
/// A request the web layer cannot use. It is stored in the model state by the binders below, and
/// <see cref="InvalidRequestFilter"/> turns the first one into the 400 problem with the text Spring MVC would use.
/// </summary>
internal sealed class RequestFault : Exception
{
    /// <summary>The order in which Spring MVC meets them: arguments in turn, then the method validation.</summary>
    internal enum FaultKind
    {
        Conversion = 0,
        MissingHeader = 1,
        Unreadable = 2,
        Invalid = 3,
        Constraint = 4,
    }

    internal RequestFault(FaultKind kind, string detail) : base(detail)
    {
        Kind = kind;
    }

    internal FaultKind Kind { get; }
}

/// <summary>
/// <c>UUID.fromString</c> of Java: five groups split by '-', each read as hex by <c>Long.parseLong</c> (so a group may
/// be short and may carry a sign). <see cref="Guid.TryParse(string, out Guid)"/> would accept braces and the plain
/// 32-digit form instead.
/// </summary>
internal static class JavaUuid
{
    internal static bool TryParse(string? text, out Guid guid)
    {
        guid = default;
        if (text is null || text.Length > 36)
        {
            return false;
        }

        string[] parts = text.Split('-');
        if (parts.Length != 5)
        {
            return false;
        }

        if (!TryHex(parts[0], out long p0) || !TryHex(parts[1], out long p1) || !TryHex(parts[2], out long p2)
            || !TryHex(parts[3], out long p3) || !TryHex(parts[4], out long p4))
        {
            return false;
        }

        long most = p0 & 0xffffffffL;
        most = (most << 16) | (p1 & 0xffffL);
        most = (most << 16) | (p2 & 0xffffL);
        long least = ((p3 & 0xffffL) << 48) | (p4 & 0xffffffffffffL);
        Span<byte> bytes = stackalloc byte[16];
        System.Buffers.Binary.BinaryPrimitives.WriteInt64BigEndian(bytes, most);
        System.Buffers.Binary.BinaryPrimitives.WriteInt64BigEndian(bytes[8..], least);
        guid = new Guid(bytes, bigEndian: true);
        return true;
    }

    /// <summary><c>Long.parseLong(s, 16)</c>: an optional sign, then hex digits, within the range of a long.</summary>
    private static bool TryHex(string text, out long value)
    {
        value = 0;
        int index = 0;
        bool negative = false;
        if (text.Length > 0 && (text[0] == '-' || text[0] == '+'))
        {
            negative = text[0] == '-';
            index = 1;
        }

        if (index >= text.Length)
        {
            return false;
        }

        System.Numerics.BigInteger number = System.Numerics.BigInteger.Zero;
        for (; index < text.Length; index++)
        {
            char c = text[index];
            int digit = c is >= '0' and <= '9' ? c - '0'
                : c is >= 'a' and <= 'f' ? c - 'a' + 10
                : c is >= 'A' and <= 'F' ? c - 'A' + 10
                : -1;
            if (digit < 0)
            {
                return false;
            }

            number = (number * 16) + digit;
        }

        if (negative)
        {
            number = -number;
        }

        if (number < long.MinValue || number > long.MaxValue)
        {
            return false;
        }

        value = (long)number;
        return true;
    }
}

/// <summary>Binds every <see cref="Guid"/> parameter (the <c>loanId</c> path value) with <see cref="JavaUuid"/>.</summary>
internal sealed class PathUuidBinderProvider : IModelBinderProvider
{
    public IModelBinder? GetBinder(ModelBinderProviderContext context) =>
        context.Metadata.MetadataKind == ModelMetadataKind.Parameter && context.Metadata.ModelType == typeof(Guid)
            ? new PathUuidBinder()
            : null;

    private sealed class PathUuidBinder : IModelBinder
    {
        public Task BindModelAsync(ModelBindingContext bindingContext)
        {
            string name = bindingContext.ModelName;
            string? raw = Convert.ToString(bindingContext.ActionContext.RouteData.Values[name], CultureInfo.InvariantCulture);
            if (JavaUuid.TryParse(raw, out Guid guid))
            {
                bindingContext.Result = ModelBindingResult.Success(guid);
                return Task.CompletedTask;
            }

            bindingContext.ModelState.TryAddModelError(
                name,
                new RequestFault(RequestFault.FaultKind.Conversion, "Failed to convert '" + name + "' with value: '" + raw + "'"),
                bindingContext.ModelMetadata);
            bindingContext.Result = ModelBindingResult.Failed();
            return Task.CompletedTask;
        }
    }
}

/// <summary>
/// Binds the <c>Idempotency-Key</c> header. An empty value is a value, and breaks the 1 to 255 size rule; the default
/// header binder would treat it as no value.
/// </summary>
internal sealed class IdempotencyKeyBinderProvider : IModelBinderProvider
{
    internal const string HeaderName = "Idempotency-Key";

    public IModelBinder? GetBinder(ModelBinderProviderContext context) =>
        context.BindingInfo.BinderModelName == HeaderName && context.Metadata.ModelType == typeof(string)
            ? new IdempotencyKeyBinder()
            : null;

    private sealed class IdempotencyKeyBinder : IModelBinder
    {
        public Task BindModelAsync(ModelBindingContext bindingContext)
        {
            if (!bindingContext.HttpContext.Request.Headers.TryGetValue(HeaderName, out var values))
            {
                if (bindingContext.ModelMetadata.IsBindingRequired)
                {
                    bindingContext.ModelState.TryAddModelError(
                        HeaderName,
                        new RequestFault(RequestFault.FaultKind.MissingHeader, "Required header '" + HeaderName + "' is not present."),
                        bindingContext.ModelMetadata);
                }

                bindingContext.Result = ModelBindingResult.Failed();
                return Task.CompletedTask;
            }

            // A header sent with no value is present (Kestrel may hand it over as no values at all). Spring joins
            // repeated header values with a comma.
            string key = string.Join(',', values.ToArray());
            if (key.Length is < 1 or > 255)
            {
                string operation = bindingContext.ActionContext.ActionDescriptor is ControllerActionDescriptor descriptor
                    ? char.ToLowerInvariant(descriptor.ActionName[0]) + descriptor.ActionName[1..]
                    : "operation";
                bindingContext.ModelState.TryAddModelError(
                    HeaderName,
                    new RequestFault(RequestFault.FaultKind.Constraint, operation + ".idempotencyKey: size must be between 1 and 255"),
                    bindingContext.ModelMetadata);
                bindingContext.Result = ModelBindingResult.Failed();
                return Task.CompletedTask;
            }

            bindingContext.Result = ModelBindingResult.Success(key);
            return Task.CompletedTask;
        }
    }
}

/// <summary>Reads a JSON body with <see cref="WebJson"/>. An empty body, a JSON null and bad JSON are all "unreadable".</summary>
internal sealed class PaymentsJsonInputFormatter : InputFormatter
{
    internal PaymentsJsonInputFormatter()
    {
        SupportedMediaTypes.Add("application/json");
    }

    public override async Task<InputFormatterResult> ReadRequestBodyAsync(InputFormatterContext context)
    {
        using var buffer = new MemoryStream();
        await context.HttpContext.Request.Body.CopyToAsync(buffer, context.HttpContext.RequestAborted);
        string key = context.ModelName;
        try
        {
            object? model = buffer.Length == 0
                ? null
                : JsonSerializer.Deserialize(buffer.ToArray(), context.ModelType, WebJson.Options);
            if (model is not null)
            {
                return await InputFormatterResult.SuccessAsync(model);
            }
        }
        catch (JsonException)
        {
        }

        context.ModelState.TryAddModelError(
            key,
            new RequestFault(RequestFault.FaultKind.Unreadable, "Failed to read request"),
            context.Metadata);
        return await InputFormatterResult.FailureAsync();
    }
}

/// <summary>
/// Turns the model errors of a request into the 400 problem. With several errors the one Spring MVC would meet first
/// wins: path value, header, body, and last the size rule of the header. A body that breaks the contract (a required
/// member missing, a pattern or range broken) is "Invalid request content.".
/// </summary>
internal sealed class InvalidRequestFilter : IActionFilter
{
    private const string InvalidContent = "Invalid request content.";

    public void OnActionExecuting(ActionExecutingContext context)
    {
        if (context.ModelState.IsValid)
        {
            return;
        }

        List<RequestFault> faults = context.ModelState.Values
            .SelectMany(entry => entry.Errors)
            .Select(error => error.Exception as RequestFault
                ?? new RequestFault(RequestFault.FaultKind.Invalid, InvalidContent))
            .ToList();
        string detail = faults.MinBy(fault => fault.Kind)!.Message;
        context.Result = Problem.Validation(detail).ToResult();
    }

    public void OnActionExecuted(ActionExecutedContext context)
    {
    }
}
