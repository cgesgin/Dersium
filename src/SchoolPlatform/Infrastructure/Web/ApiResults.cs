using Microsoft.AspNetCore.Http.HttpResults;

namespace SchoolPlatform.Infrastructure.Web;

/// <summary>
/// Consistent JSON errors: RFC 7807 problem details with a machine-readable <c>code</c> and a
/// Turkish, user-facing <c>detail</c>. Field errors use the standard validation problem shape.
/// </summary>
public static class ApiResults
{
    public static ProblemHttpResult Problem(int statusCode, string code, string detail) =>
        TypedResults.Problem(
            statusCode: statusCode,
            title: code,
            detail: detail,
            extensions: new Dictionary<string, object?> { ["code"] = code });

    public static ValidationProblem Validation(IDictionary<string, string[]> errors) =>
        TypedResults.ValidationProblem(errors, detail: "Lütfen işaretli alanları düzeltin.");

    public static ValidationProblem EmptyBody() =>
        Validation(new Dictionary<string, string[]> { ["request"] = ["İstek gövdesi boş olamaz."] });

    public static ProblemHttpResult Forbidden(string detail = "Bu işlem için yetkiniz yok.") =>
        Problem(StatusCodes.Status403Forbidden, "forbidden", detail);

    public static ProblemHttpResult NotFound(string detail = "Kayıt bulunamadı.") =>
        Problem(StatusCodes.Status404NotFound, "not_found", detail);

    /// <summary>Adds "Cache-Control: no-store" to every response of an endpoint group.</summary>
    public static TBuilder NoStore<TBuilder>(this TBuilder builder)
        where TBuilder : IEndpointConventionBuilder =>
        builder.AddEndpointFilter(static async (context, next) =>
        {
            context.HttpContext.Response.Headers.CacheControl = "no-store";
            return await next(context).ConfigureAwait(false);
        });
}
