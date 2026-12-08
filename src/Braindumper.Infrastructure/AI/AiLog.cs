using Braindumper.Application.Abstractions;
using Microsoft.Extensions.Logging;

namespace Braindumper.Infrastructure.AI;

internal static partial class AiLog
{
    [LoggerMessage(
        EventId = 1001,
        Level = LogLevel.Debug,
        Message = "Ollama availability probe failed for endpoint {Endpoint}.")]
    public static partial void OllamaProbeFailed(ILogger logger, string endpoint, Exception exception);

    [LoggerMessage(
        EventId = 1002,
        Level = LogLevel.Warning,
        Message = "JSON parse failed on stage {Stage} ({Error}). Attempting repair {Attempt}/{MaxAttempts}.")]
    public static partial void JsonRepairAttempt(
        ILogger logger,
        LlmStage stage,
        string error,
        int attempt,
        int maxAttempts);

    [LoggerMessage(
        EventId = 1003,
        Level = LogLevel.Warning,
        Message = "Embedding provider {PrimaryProvider} failed ({ErrorCode}). Falling back to local Ollama.")]
    public static partial void EmbeddingFallbackToOllama(
        ILogger logger,
        LlmProviderKind primaryProvider,
        string errorCode);

    [LoggerMessage(
        EventId = 1004,
        Level = LogLevel.Warning,
        Message = "Primary LLM provider {PrimaryProvider} failed for stage {Stage} ({ErrorCode}). Falling back to local Ollama.")]
    public static partial void ChatFallbackToOllama(
        ILogger logger,
        LlmProviderKind primaryProvider,
        LlmStage stage,
        string errorCode);

    [LoggerMessage(
        EventId = 1005,
        Level = LogLevel.Warning,
        Message = "LLM chat request failed for provider {Provider}.")]
    public static partial void ChatProviderError(ILogger logger, LlmProviderKind provider, Exception exception);

    [LoggerMessage(
        EventId = 1006,
        Level = LogLevel.Warning,
        Message = "Embedding generation failed for provider {Provider}.")]
    public static partial void EmbeddingProviderError(ILogger logger, LlmProviderKind provider, Exception exception);
}
