using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;

namespace Catalog.Api.Infrastructure;

internal sealed class ApiProblem(int status, string code, string detail) : Exception(detail)
{
    public int Status { get; } = status;
    public string Code { get; } = code;
    private const string ValidationCode = "validation_error";
    private const string UnsupportedMediaTypeCode = "unsupported_media_type";

    public static string? BindingCode(int? status) => status switch
    {
        400 => ValidationCode,
        415 => UnsupportedMediaTypeCode,
        _ => null
    };

    public static ApiProblem Invalid(string detail) => new(400, ValidationCode, detail);
    public static ApiProblem UnsupportedMediaType() => new(415, UnsupportedMediaTypeCode, "Send a JSON request.");
    public static ApiProblem Missing(string detail) => new(404, "not_found", detail);
    public static ApiProblem Conflict(string code, string detail) => new(409, code, detail);
    public static ApiProblem CatalogBusy() => new(503, "catalog_busy", "The catalog is busy. Try again.");
    public static ApiProblem AccountsBusy() => new(503, "accounts_busy", "Accounts are busy. Try again.");
}

internal sealed class ApiExceptionHandler(IProblemDetailsService problems) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext context, Exception exception, CancellationToken cancellationToken)
    {
        var handled = exception switch
        {
            ApiProblem problem => problem,
            BadHttpRequestException { StatusCode: 400 } => ApiProblem.Invalid("The request could not be read."),
            BadHttpRequestException { StatusCode: 415 } => ApiProblem.UnsupportedMediaType(),
            _ => null
        };
        if (handled is null && SqlErrors.Contains(exception, -2, 1205, 1222))
        {
            handled = context.Request.Path.StartsWithSegments("/api/catalog")
                || context.Request.Path.StartsWithSegments("/api/categories")
                || context.Request.Path.StartsWithSegments("/api/products")
                ? ApiProblem.CatalogBusy()
                : ApiProblem.AccountsBusy();
        }

        if (handled is null)
        {
            return false;
        }

        context.Response.StatusCode = handled.Status;
        context.Response.Headers.CacheControl = "no-store";
        var details = new ProblemDetails { Status = handled.Status, Detail = handled.Message };
        details.Extensions["code"] = handled.Code;
        if (!await problems.TryWriteAsync(new ProblemDetailsContext { HttpContext = context, ProblemDetails = details }))
        {
            await context.Response.WriteAsJsonAsync(details, options: null,
                contentType: "application/problem+json", cancellationToken: cancellationToken);
        }
        return true;
    }
}

internal static class SqlErrors
{
    public static bool Contains(Exception exception, params int[] numbers)
    {
        for (Exception? cause = exception; cause is not null; cause = cause.InnerException)
        {
            if (cause is SqlException sql && sql.Errors.Cast<SqlError>().Any(error => numbers.Contains(error.Number)))
            {
                return true;
            }
        }

        return false;
    }
}
