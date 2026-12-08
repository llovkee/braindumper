using Braindumper.Application.Abstractions;
using Microsoft.Extensions.AI;

namespace Braindumper.Infrastructure.AI;

public enum LlmProviderKind
{
    Ollama = 0,
    OpenAI = 1
}

public interface ILlmClientFactory
{
    LlmProviderKind ResolveProviderForStage(LlmStage stage);

    LlmProviderKind ResolveEmbeddingProvider();

    IChatClient? CreateChatClient(LlmProviderKind provider);

    IEmbeddingGenerator<string, Embedding<float>>? CreateEmbeddingGenerator(LlmProviderKind provider);

    bool IsProviderConfigured(LlmProviderKind provider);

    Task<bool> ProbeAvailabilityAsync(LlmProviderKind provider, CancellationToken cancellationToken = default);
}
