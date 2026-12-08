using Braindumper.Domain.Common;

namespace Braindumper.UnitTests.Domain;

public sealed class ResultTests
{
    [Fact]
    public void Success_ShouldExposeValueAndNoError()
    {
        Result<int> result = Result.Success(42);

        Assert.True(result.IsSuccess);
        Assert.False(result.IsFailure);
        Assert.Equal(42, result.Value);
        Assert.Equal(Error.None, result.Error);
    }

    [Fact]
    public void Failure_ShouldExposeErrorAndThrowOnValueAccess()
    {
        Error error = Error.Validation("test.invalid", "Invalid input.");
        Result<int> result = Result.Failure<int>(error);

        Assert.False(result.IsSuccess);
        Assert.True(result.IsFailure);
        Assert.Equal(error, result.Error);
        Assert.Throws<InvalidOperationException>(() => _ = result.Value);
    }

    [Fact]
    public void MapAndBind_ShouldTransformSuccessAndShortCircuitFailure()
    {
        Result<int> doubled = Result.Success(21).Map(x => x * 2);
        Assert.True(doubled.IsSuccess);
        Assert.Equal(42, doubled.Value);

        Result<string> bound = doubled.Bind(x => Result.Success($"value:{x}"));
        Assert.True(bound.IsSuccess);
        Assert.Equal("value:42", bound.Value);

        Error failure = Error.NotFound("item.missing", "Not found.");
        Result<string> shortCircuited = Result.Failure<int>(failure)
            .Map(x => x * 2)
            .Bind(x => Result.Success(x.ToString(System.Globalization.CultureInfo.InvariantCulture)));

        Assert.True(shortCircuited.IsFailure);
        Assert.Equal(failure, shortCircuited.Error);
    }

    [Fact]
    public void Match_ShouldInvokeAppropriateBranch()
    {
        string successText = Result.Success("ok").Match(v => $"S:{v}", e => $"F:{e.Code}");
        string failureText = Result.Failure<string>(Error.Forbidden("auth.denied", "Denied"))
            .Match(v => $"S:{v}", e => $"F:{e.Code}");

        Assert.Equal("S:ok", successText);
        Assert.Equal("F:auth.denied", failureText);
    }

    [Fact]
    public void NonGenericFailure_ShouldRejectErrorNone()
    {
        Assert.Throws<ArgumentException>(() => Result.Failure(Error.None));
    }
}
