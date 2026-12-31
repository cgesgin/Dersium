using System.Diagnostics;
using System.Globalization;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.WebUtilities;
using SchoolPlatform.Infrastructure.Security;

namespace SchoolPlatform.Infrastructure.Web;

/// <summary>
/// Designed pages for errors a person sees in the browser. The status code stays the real one. APIs, files and
/// other clients keep getting problem details. 502/504 come from the reverse proxy, see deploy/nginx.
/// </summary>
public static partial class ErrorPages
{
    private const int DefaultRetrySeconds = 60;

    /// <summary>For <c>UseStatusCodePages</c>: responses with an error status and no body.</summary>
    public static async Task HandleStatusCodeAsync(StatusCodeContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var http = context.HttpContext;
        if (IsPageRequest(http.Request))
        {
            await RenderAsync(http, errorCode: null).ConfigureAwait(false);
            return;
        }

        await WriteProblemAsync(http).ConfigureAwait(false);
    }

    /// <summary>For <c>UseExceptionHandler</c>. The shown code is also in the log entry; details never reach the page.</summary>
    public static async Task HandleExceptionAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        // The exception handler cleared the headers that were set before the failure.
        SecurityHeadersMiddleware.Apply(context);
        if (!IsPageRequest(context.Request))
        {
            await WriteProblemAsync(context).ConfigureAwait(false);
            return;
        }

        var traceId = Activity.Current?.TraceId.ToHexString() ?? Guid.NewGuid().ToString("N");
        var code = $"{traceId[..4]}-{traceId[4..8]}".ToUpperInvariant();
        LogShown(
            context.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(ErrorPages)),
            code, traceId, context.Features.Get<IExceptionHandlerPathFeature>()?.Error);
        await RenderAsync(context, code).ConfigureAwait(false);
    }

    /// <summary>A browser opening an address: not an API call, a health probe or a missing file.</summary>
    public static bool IsPageRequest(HttpRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return !request.Path.StartsWithSegments("/api")
               && !request.Path.StartsWithSegments("/health")
               && Path.GetExtension(request.Path.Value) is null or "" or ".html" or ".htm"
               && request.Headers.Accept.ToString().Contains("text/html", StringComparison.OrdinalIgnoreCase);
    }

    private static async Task RenderAsync(HttpContext context, string? errorCode)
    {
        var status = context.Response.StatusCode;
        var file = status switch
        {
            StatusCodes.Status403Forbidden or StatusCodes.Status404NotFound or StatusCodes.Status429TooManyRequests => status,
            StatusCodes.Status502BadGateway or StatusCodes.Status503ServiceUnavailable or StatusCodes.Status504GatewayTimeout => 503,
            >= 500 => 500,
            _ => 400,
        };
        var retryAfter = int.TryParse(context.Response.Headers.RetryAfter, NumberStyles.None, CultureInfo.InvariantCulture, out var seconds) && seconds > 0
            ? seconds
            : DefaultRetrySeconds;
        var page = await HtmlPages.RenderAsync(context, $"errors/{file}.html", new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["status"] = status.ToString(CultureInfo.InvariantCulture),
            ["retry-after"] = retryAfter.ToString(CultureInfo.InvariantCulture),
            ["error-code"] = errorCode ?? "–",
        }).ConfigureAwait(false);
        await page.ExecuteAsync(context).ConfigureAwait(false);
    }

    private static async Task WriteProblemAsync(HttpContext context)
    {
        var problem = new ProblemDetailsContext { HttpContext = context };
        problem.ProblemDetails.Status = context.Response.StatusCode;
        if (await context.RequestServices.GetRequiredService<IProblemDetailsService>().TryWriteAsync(problem).ConfigureAwait(false))
        {
            return;
        }

        var status = context.Response.StatusCode;
        context.Response.ContentType = "text/plain; charset=utf-8";
        await context.Response.WriteAsync($"{status} {ReasonPhrases.GetReasonPhrase(status)}", context.RequestAborted).ConfigureAwait(false);
    }

    [LoggerMessage(EventId = 1100, Level = LogLevel.Error, Message = "Error page shown with code {ErrorCode} (trace {TraceId})")]
    private static partial void LogShown(ILogger logger, string errorCode, string traceId, Exception? exception);
}
