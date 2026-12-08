using Braindumper.Application.Abstractions;
using Braindumper.Application.Options;
using Braindumper.Domain.Common;
using Braindumper.Infrastructure.AI;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace Braindumper.UnitTests.Infrastructure.Actions;

public sealed class HybridLlmGatewayTests
{
    private static readonly float[] ExpectedFallbackVector = [0.1f, 0.2f, 0.3f];

    private sealed record SampleAtomDto(string Title, string Kind);

    [Fact]
    public async Task CompleteStructuredJsonAsync_ShouldParseValidAndFencedJson()
    {
        IChatClient ollamaClient = Substitute.For<IChatClient>();
        ollamaClient
            .GetResponseAsync(
                Arg.Any<IEnumerable<ChatMessage>>(),
                Arg.Any<ChatOptions?>(),
                Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new ChatResponse(
                new ChatMessage(ChatRole.Assistant, "```json\n{\"title\":\"Kup mleko\",\"kind\":\"Task\"}\n```"))));

        ILlmClientFactory factory = Substitute.For<ILlmClientFactory>();
        factory.ResolveProviderForStage(LlmStage.Decompose).Returns(LlmProviderKind.Ollama);
        factory.CreateChatClient(LlmProviderKind.Ollama).Returns(ollamaClient);

        HybridLlmGateway gateway = new(factory, Options.Create(new AiOptions()), NullLogger<HybridLlmGateway>.Instance);
        LlmCompletionRequest request = new(LlmStage.Decompose, "Extract atom.", "Kup mleko jutro.");

        Result<SampleAtomDto> result = await gateway.CompleteStructuredJsonAsync<SampleAtomDto>(request);

        Assert.True(result.IsSuccess);
        Assert.Equal("Kup mleko", result.Value.Title);
        Assert.Equal("Task", result.Value.Kind);
    }

    [Fact]
    public async Task CompleteStructuredJsonAsync_ShouldAutomaticallyRepairMalformedJsonOnce()
    {
        int callCount = 0;
        IChatClient ollamaClient = Substitute.For<IChatClient>();
        ollamaClient
            .GetResponseAsync(
                Arg.Any<IEnumerable<ChatMessage>>(),
                Arg.Any<ChatOptions?>(),
                Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                callCount++;
                string responseText = callCount == 1
                    ? "{\"title\": \"Naprawic JSON\", \"kind\": " // truncated malformed JSON
                    : "{\"title\": \"Naprawic JSON\", \"kind\": \"Task\"}";
                return Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, responseText)));
            });

        ILlmClientFactory factory = Substitute.For<ILlmClientFactory>();
        factory.ResolveProviderForStage(LlmStage.Enrich).Returns(LlmProviderKind.Ollama);
        factory.CreateChatClient(LlmProviderKind.Ollama).Returns(ollamaClient);

        AiOptions aiOptions = new() { MaxJsonRepairAttempts = 1 };
        HybridLlmGateway gateway = new(factory, Options.Create(aiOptions), NullLogger<HybridLlmGateway>.Instance);
        LlmCompletionRequest request = new(LlmStage.Enrich, "Enrich atom.", "Naprawic JSON");

        Result<SampleAtomDto> result = await gateway.CompleteStructuredJsonAsync<SampleAtomDto>(request);

        Assert.True(result.IsSuccess);
        Assert.Equal(2, callCount);
        Assert.Equal("Naprawic JSON", result.Value.Title);
    }

    [Fact]
    public async Task CompleteStructuredJsonAsync_ShouldReturnFailureWhenRepairStillProducesInvalidJson()
    {
        IChatClient ollamaClient = Substitute.For<IChatClient>();
        ollamaClient
            .GetResponseAsync(
                Arg.Any<IEnumerable<ChatMessage>>(),
                Arg.Any<ChatOptions?>(),
                Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, "not valid json at all"))));

        ILlmClientFactory factory = Substitute.For<ILlmClientFactory>();
        factory.ResolveProviderForStage(LlmStage.Decompose).Returns(LlmProviderKind.Ollama);
        factory.CreateChatClient(LlmProviderKind.Ollama).Returns(ollamaClient);

        AiOptions aiOptions = new() { MaxJsonRepairAttempts = 1 };
        HybridLlmGateway gateway = new(factory, Options.Create(aiOptions), NullLogger<HybridLlmGateway>.Instance);

        Result<SampleAtomDto> result = await gateway.CompleteStructuredJsonAsync<SampleAtomDto>(
            new LlmCompletionRequest(LlmStage.Decompose, "System", "User"));

        Assert.True(result.IsFailure);
        Assert.Equal("llm.json_parse_failed", result.Error.Code);
        Assert.Equal(ErrorType.ExternalFailure, result.Error.Type);
    }

    [Fact]
    public async Task CompleteStructuredJsonAsync_ShouldFallbackFromOpenAiToOllamaOnNetworkFailure()
    {
        IChatClient openAiClient = Substitute.For<IChatClient>();
        openAiClient
            .GetResponseAsync(
                Arg.Any<IEnumerable<ChatMessage>>(),
                Arg.Any<ChatOptions?>(),
                Arg.Any<CancellationToken>())
            .Returns<Task<ChatResponse>>(_ => Task.FromException<ChatResponse>(new HttpRequestException("Offline")));

        IChatClient ollamaClient = Substitute.For<IChatClient>();
        ollamaClient
            .GetResponseAsync(
                Arg.Any<IEnumerable<ChatMessage>>(),
                Arg.Any<ChatOptions?>(),
                Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new ChatResponse(
                new ChatMessage(ChatRole.Assistant, "{\"title\":\"Local fallback\",\"kind\":\"Note\"}"))));

        ILlmClientFactory factory = Substitute.For<ILlmClientFactory>();
        factory.ResolveProviderForStage(LlmStage.ProfileSynthesis).Returns(LlmProviderKind.OpenAI);
        factory.CreateChatClient(LlmProviderKind.OpenAI).Returns(openAiClient);
        factory.CreateChatClient(LlmProviderKind.Ollama).Returns(ollamaClient);

        HybridLlmGateway gateway = new(factory, Options.Create(new AiOptions()), NullLogger<HybridLlmGateway>.Instance);
        LlmCompletionRequest request = new(LlmStage.ProfileSynthesis, "Synthesize profile.", "Events...");

        Result<SampleAtomDto> result = await gateway.CompleteStructuredJsonAsync<SampleAtomDto>(request);

        Assert.True(result.IsSuccess);
        Assert.Equal("Local fallback", result.Value.Title);
        await openAiClient.Received(1).GetResponseAsync(
            Arg.Any<IEnumerable<ChatMessage>>(),
            Arg.Any<ChatOptions?>(),
            Arg.Any<CancellationToken>());
        await ollamaClient.Received(1).GetResponseAsync(
            Arg.Any<IEnumerable<ChatMessage>>(),
            Arg.Any<ChatOptions?>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GenerateEmbeddingAsync_ShouldFallbackFromOpenAiToOllamaOnNetworkError()
    {
        IEmbeddingGenerator<string, Embedding<float>> openAiEmbeddings = Substitute.For<IEmbeddingGenerator<string, Embedding<float>>>();
        openAiEmbeddings
            .GenerateAsync(
                Arg.Any<IEnumerable<string>>(),
                Arg.Any<EmbeddingGenerationOptions?>(),
                Arg.Any<CancellationToken>())
            .Returns<Task<GeneratedEmbeddings<Embedding<float>>>>(_ =>
                Task.FromException<GeneratedEmbeddings<Embedding<float>>>(new HttpRequestException("No internet")));

        IEmbeddingGenerator<string, Embedding<float>> ollamaEmbeddings = Substitute.For<IEmbeddingGenerator<string, Embedding<float>>>();
        ollamaEmbeddings
            .GenerateAsync(
                Arg.Any<IEnumerable<string>>(),
                Arg.Any<EmbeddingGenerationOptions?>(),
                Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new GeneratedEmbeddings<Embedding<float>>([new Embedding<float>(ExpectedFallbackVector)])));

        ILlmClientFactory factory = Substitute.For<ILlmClientFactory>();
        factory.ResolveEmbeddingProvider().Returns(LlmProviderKind.OpenAI);
        factory.CreateEmbeddingGenerator(LlmProviderKind.OpenAI).Returns(openAiEmbeddings);
        factory.CreateEmbeddingGenerator(LlmProviderKind.Ollama).Returns(ollamaEmbeddings);

        HybridLlmGateway gateway = new(factory, Options.Create(new AiOptions()), NullLogger<HybridLlmGateway>.Instance);

        Result<float[]> result = await gateway.GenerateEmbeddingAsync("deep work block");

        Assert.True(result.IsSuccess);
        Assert.Equal([0.1f, 0.2f, 0.3f], result.Value);
    }
}
