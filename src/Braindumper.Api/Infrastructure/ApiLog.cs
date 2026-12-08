namespace Braindumper.Api.Infrastructure;

internal static class ApiLog
{
    private static readonly Action<ILogger, string, string, Exception?> LogUnhandledException =
        LoggerMessage.Define<string, string>(
            LogLevel.Error,
            new EventId(3001, nameof(UnhandledRequestException)),
            "Unhandled exception while processing {Method} {Path}.");

    private static readonly Action<ILogger, string, string, string, Exception?> LogBadHttpRequest =
        LoggerMessage.Define<string, string, string>(
            LogLevel.Warning,
            new EventId(3002, nameof(BadHttpRequest)),
            "Malformed HTTP request for {Method} {Path}: {Message}");

    private static readonly Action<ILogger, int, Exception?> LogDefaultRulesSeeded =
        LoggerMessage.Define<int>(
            LogLevel.Information,
            new EventId(3003, nameof(DefaultRulesSeeded)),
            "Startup initialization completed. Seeded {SeededCount} default adaptation rule(s).");

    private static readonly Action<ILogger, string, string, string, Exception?> LogDefaultRuleSeedFailed =
        LoggerMessage.Define<string, string, string>(
            LogLevel.Warning,
            new EventId(3004, nameof(DefaultRuleSeedFailed)),
            "Failed to seed default adaptation rule '{RuleName}': {ErrorCode} - {ErrorMessage}");

    public static void UnhandledRequestException(ILogger logger, string method, string path, Exception exception) =>
        LogUnhandledException(logger, method, path, exception);

    public static void BadHttpRequest(ILogger logger, string method, string path, string message) =>
        LogBadHttpRequest(logger, method, path, message, null);

    public static void DefaultRulesSeeded(ILogger logger, int seededCount) =>
        LogDefaultRulesSeeded(logger, seededCount, null);

    public static void DefaultRuleSeedFailed(ILogger logger, string ruleName, string errorCode, string errorMessage) =>
        LogDefaultRuleSeedFailed(logger, ruleName, errorCode, errorMessage, null);
}
