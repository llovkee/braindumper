using Braindumper.Domain.Common;

namespace Braindumper.Api.Infrastructure;

internal static class ApiResultMapper
{
    public static IResult ToProblem(Error error)
    {
        ArgumentNullException.ThrowIfNull(error);

        (int statusCode, string title) = error.Type switch
        {
            ErrorType.Validation => (StatusCodes.Status400BadRequest, "Błąd walidacji"),
            ErrorType.NotFound => (StatusCodes.Status404NotFound, "Nie znaleziono"),
            ErrorType.Conflict => (StatusCodes.Status409Conflict, "Konflikt"),
            ErrorType.Forbidden => (StatusCodes.Status403Forbidden, "Brak uprawnień"),
            ErrorType.ExternalFailure => (StatusCodes.Status502BadGateway, "Błąd usługi zewnętrznej"),
            _ => (StatusCodes.Status500InternalServerError, "Błąd serwera")
        };

        return Results.Problem(
            title: title,
            detail: error.Message,
            statusCode: statusCode,
            type: $"https://braindumper.local/errors/{error.Code}",
            extensions: new Dictionary<string, object?>
            {
                ["errorCode"] = error.Code
            });
    }

    public static IResult ToResult<T>(Result<T> result, Func<T, IResult> onSuccess)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(onSuccess);

        return result.IsSuccess ? onSuccess(result.Value) : ToProblem(result.Error);
    }

    public static IResult ToResult(Result result, Func<IResult> onSuccess)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(onSuccess);

        return result.IsSuccess ? onSuccess() : ToProblem(result.Error);
    }
}
