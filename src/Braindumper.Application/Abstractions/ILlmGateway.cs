using Braindumper.Domain.Common;

namespace Braindumper.Application.Abstractions;

public enum LlmStage
{
    Decompose = 0,
    Enrich = 1,
    ActionPlanning = 2,
    ProfileSynthesis = 3
}

public sealed record LlmCompletionRequest(
    LlmStage Stage,
    string SystemPrompt,
    string UserPrompt,
    string? JsonSchemaName = null,
    string? JsonSchema = null,
    float Temperature = 0.2f);

public interface ILlmGateway
{
    Task<Result<T>> CompleteStructuredJsonAsync<T>(
        LlmCompletionRequest request,
        CancellationToken cancellationToken = default)
        where T : class;

    Task<Result<string>> CompleteTextAsync(
        LlmCompletionRequest request,
        CancellationToken cancellationToken = default);

    Task<Result<float[]>> GenerateEmbeddingAsync(
        string text,
        CancellationToken cancellationToken = default);

    Task<bool> IsAvailableAsync(LlmStage stage, CancellationToken cancellationToken = default);
}
