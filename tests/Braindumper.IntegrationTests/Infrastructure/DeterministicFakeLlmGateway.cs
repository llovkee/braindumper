using Braindumper.Application.Abstractions;
using Braindumper.Application.Pipeline;
using Braindumper.Domain.Common;

namespace Braindumper.IntegrationTests.Infrastructure;

public sealed class DeterministicFakeLlmGateway : ILlmGateway
{
    public Task<Result<T>> CompleteStructuredJsonAsync<T>(
        LlmCompletionRequest request,
        CancellationToken cancellationToken = default)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(request);
        cancellationToken.ThrowIfCancellationRequested();

        object? response = request.Stage switch
        {
            LlmStage.Decompose when typeof(T) == typeof(DecomposeLlmResponse) =>
                FakeLlmScenarioFixtures.BuildDecomposeResponse(request.UserPrompt),
            LlmStage.Enrich when typeof(T) == typeof(EnrichAtomLlmResponse) =>
                FakeLlmScenarioFixtures.BuildEnrichResponse(request.UserPrompt),
            LlmStage.ActionPlanning when typeof(T) == typeof(ActionPlanLlmResponse) =>
                FakeLlmScenarioFixtures.BuildActionPlanResponse(request.UserPrompt),
            _ => null
        };

        return response is T typed
            ? Task.FromResult(Result<T>.Success(typed))
            : Task.FromResult(Result<T>.Failure(
                Error.Unexpected("fake_llm.unsupported_request", $"Unsupported stage {request.Stage} / type {typeof(T).Name}.")));
    }

    public Task<Result<string>> CompleteTextAsync(
        LlmCompletionRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(Result<string>.Success("Deterministic fake LLM response."));
    }

    public Task<Result<float[]>> GenerateEmbeddingAsync(
        string text,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(Result<float[]>.Success(ComputeDeterministicEmbedding(text)));
    }

    public Task<bool> IsAvailableAsync(LlmStage stage, CancellationToken cancellationToken = default) =>
        Task.FromResult(true);

    private static float[] ComputeDeterministicEmbedding(string text)
    {
        float[] vector = new float[8];
        if (string.IsNullOrWhiteSpace(text))
        {
            vector[0] = 1.0f;
            return vector;
        }

        string lower = text.ToLowerInvariant();
        foreach (char ch in lower)
        {
            if (char.IsLetterOrDigit(ch))
            {
                vector[ch % vector.Length] += 1.0f;
            }
        }

        float magnitude = MathF.Sqrt(vector.Sum(v => v * v));
        if (magnitude > 0f)
        {
            for (int i = 0; i < vector.Length; i++)
            {
                vector[i] /= magnitude;
            }
        }
        else
        {
            vector[0] = 1.0f;
        }

        return vector;
    }
}
