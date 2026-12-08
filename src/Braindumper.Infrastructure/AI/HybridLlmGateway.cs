using System.ClientModel;
using Braindumper.Application.Abstractions;
using Braindumper.Application.Options;
using Braindumper.Domain.Common;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Braindumper.Infrastructure.AI;

public sealed class HybridLlmGateway : ILlmGateway
{
    private readonly ILlmClientFactory _clientFactory;
    private readonly AiOptions _options;
    private readonly ILogger<HybridLlmGateway> _logger;

    public HybridLlmGateway(
        ILlmClientFactory clientFactory,
        IOptions<AiOptions> options,
        ILogger<HybridLlmGateway> logger)
    {
        ArgumentNullException.ThrowIfNull(clientFactory);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(logger);

        _clientFactory = clientFactory;
        _options = options.Value;
        _logger = logger;
    }

    public async Task<Result<T>> CompleteStructuredJsonAsync<T>(
        LlmCompletionRequest request,
        CancellationToken cancellationToken = default)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(request);

        ChatOptions chatOptions = LlmPromptBuilder.BuildChatOptions(request, forceJson: true);
        IReadOnlyList<ChatMessage> initialMessages = LlmPromptBuilder.BuildInitialMessages(request, enforceJsonNotice: true);

        Result<string> completionResult = await CompleteWithFallbackAsync(
            request.Stage,
            initialMessages,
            chatOptions,
            cancellationToken);

        if (completionResult.IsFailure)
        {
            return Result<T>.Failure(completionResult.Error);
        }

        Result<T> parsed = LlmJsonExtractor.TryDeserialize<T>(completionResult.Value);
        if (parsed.IsSuccess)
        {
            return parsed;
        }

        return await TryRepairJsonAsync<T>(request, chatOptions, completionResult.Value, parsed.Error, cancellationToken);
    }

    public async Task<Result<string>> CompleteTextAsync(
        LlmCompletionRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        ChatOptions chatOptions = LlmPromptBuilder.BuildChatOptions(request, forceJson: false);
        IReadOnlyList<ChatMessage> messages = LlmPromptBuilder.BuildInitialMessages(request, enforceJsonNotice: false);
        return await CompleteWithFallbackAsync(request.Stage, messages, chatOptions, cancellationToken);
    }

    public async Task<Result<float[]>> GenerateEmbeddingAsync(
        string text,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return Result<float[]>.Failure(Error.Validation("llm.empty_embedding_input", "Tekst do embeddingu nie może być pusty."));
        }

        LlmProviderKind primaryProvider = _clientFactory.ResolveEmbeddingProvider();
        Result<float[]> primaryResult = await TryGenerateEmbeddingAsync(primaryProvider, text, cancellationToken);
        if (primaryResult.IsSuccess || primaryProvider == LlmProviderKind.Ollama)
        {
            return primaryResult;
        }

        AiLog.EmbeddingFallbackToOllama(_logger, primaryProvider, primaryResult.Error.Code);
        return await TryGenerateEmbeddingAsync(LlmProviderKind.Ollama, text, cancellationToken);
    }

    public async Task<bool> IsAvailableAsync(LlmStage stage, CancellationToken cancellationToken = default)
    {
        LlmProviderKind primary = _clientFactory.ResolveProviderForStage(stage);
        if (await _clientFactory.ProbeAvailabilityAsync(primary, cancellationToken))
        {
            return true;
        }

        return primary == LlmProviderKind.OpenAI
            && await _clientFactory.ProbeAvailabilityAsync(LlmProviderKind.Ollama, cancellationToken);
    }

    private async Task<Result<T>> TryRepairJsonAsync<T>(
        LlmCompletionRequest request,
        ChatOptions chatOptions,
        string initialInvalidPayload,
        Error initialError,
        CancellationToken cancellationToken)
        where T : class
    {
        int maxRepairs = Math.Clamp(_options.MaxJsonRepairAttempts, 0, 3);
        string currentPayload = initialInvalidPayload;
        Error lastError = initialError;

        for (int attempt = 1; attempt <= maxRepairs; attempt++)
        {
            AiLog.JsonRepairAttempt(_logger, request.Stage, lastError.Message, attempt, maxRepairs);

            IReadOnlyList<ChatMessage> repairMessages = LlmPromptBuilder.BuildRepairMessages(request, currentPayload, lastError.Message);
            Result<string> repairResult = await CompleteWithFallbackAsync(request.Stage, repairMessages, chatOptions, cancellationToken);
            if (repairResult.IsFailure)
            {
                return Result<T>.Failure(repairResult.Error);
            }

            currentPayload = repairResult.Value;
            Result<T> parsed = LlmJsonExtractor.TryDeserialize<T>(currentPayload);
            if (parsed.IsSuccess)
            {
                return parsed;
            }

            lastError = parsed.Error;
        }

        return Result<T>.Failure(Error.ExternalFailure(
            "llm.json_parse_failed",
            $"Model nie zwrócił poprawnego JSON po {maxRepairs} próbach naprawy: {lastError.Message}"));
    }

    private async Task<Result<string>> CompleteWithFallbackAsync(
        LlmStage stage,
        IReadOnlyList<ChatMessage> messages,
        ChatOptions chatOptions,
        CancellationToken cancellationToken)
    {
        LlmProviderKind primaryProvider = _clientFactory.ResolveProviderForStage(stage);
        Result<string> primaryResult = await TryCompleteWithProviderAsync(primaryProvider, messages, chatOptions, cancellationToken);
        if (primaryResult.IsSuccess || primaryProvider == LlmProviderKind.Ollama)
        {
            return primaryResult;
        }

        AiLog.ChatFallbackToOllama(_logger, primaryProvider, stage, primaryResult.Error.Code);
        return await TryCompleteWithProviderAsync(LlmProviderKind.Ollama, messages, chatOptions, cancellationToken);
    }

    private async Task<Result<string>> TryCompleteWithProviderAsync(
        LlmProviderKind provider,
        IReadOnlyList<ChatMessage> messages,
        ChatOptions chatOptions,
        CancellationToken cancellationToken)
    {
        using IChatClient? client = _clientFactory.CreateChatClient(provider);
        if (client is null)
        {
            return Result<string>.Failure(Error.ExternalFailure(
                "llm.provider_unavailable",
                $"Dostawca LLM '{provider}' nie jest skonfigurowany lub jest niedostępny."));
        }

        using CancellationTokenSource timeoutCts = CreateLinkedTimeoutCts(cancellationToken);
        try
        {
            ChatResponse response = await client.GetResponseAsync(messages, chatOptions, timeoutCts.Token);
            string text = response.Text ?? string.Empty;
            return string.IsNullOrWhiteSpace(text)
                ? Result<string>.Failure(Error.ExternalFailure("llm.empty_response", $"Dostawca '{provider}' zwrócił pustą odpowiedź."))
                : Result<string>.Success(text);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            return Result<string>.Failure(Error.ExternalFailure("llm.timeout", $"Przekroczono czas oczekiwania na odpowiedź dostawcy '{provider}'."));
        }
        catch (Exception ex) when (ex is HttpRequestException or ClientResultException or TimeoutException or InvalidOperationException)
        {
            AiLog.ChatProviderError(_logger, provider, ex);
            return Result<string>.Failure(Error.ExternalFailure("llm.provider_error", $"Błąd dostawcy '{provider}': {ex.Message}"));
        }
    }

    private async Task<Result<float[]>> TryGenerateEmbeddingAsync(
        LlmProviderKind provider,
        string text,
        CancellationToken cancellationToken)
    {
        using IEmbeddingGenerator<string, Embedding<float>>? generator = _clientFactory.CreateEmbeddingGenerator(provider);
        if (generator is null)
        {
            return Result<float[]>.Failure(Error.ExternalFailure(
                "llm.embedding_provider_unavailable",
                $"Dostawca embeddingów '{provider}' nie jest skonfigurowany lub jest niedostępny."));
        }

        using CancellationTokenSource timeoutCts = CreateLinkedTimeoutCts(cancellationToken);
        try
        {
            ReadOnlyMemory<float> vector = await generator.GenerateVectorAsync(text, options: null, timeoutCts.Token);
            return vector.IsEmpty
                ? Result<float[]>.Failure(Error.ExternalFailure("llm.empty_embedding", $"Dostawca '{provider}' zwrócił pusty wektor."))
                : Result<float[]>.Success(vector.ToArray());
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            return Result<float[]>.Failure(Error.ExternalFailure("llm.embedding_timeout", $"Przekroczono czas oczekiwania na embedding od '{provider}'."));
        }
        catch (Exception ex) when (ex is HttpRequestException or ClientResultException or TimeoutException or InvalidOperationException)
        {
            AiLog.EmbeddingProviderError(_logger, provider, ex);
            return Result<float[]>.Failure(Error.ExternalFailure("llm.embedding_error", $"Błąd dostawcy embeddingów '{provider}': {ex.Message}"));
        }
    }

    private CancellationTokenSource CreateLinkedTimeoutCts(CancellationToken cancellationToken)
    {
        CancellationTokenSource cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cts.CancelAfter(TimeSpan.FromSeconds(Math.Clamp(_options.RequestTimeoutSeconds, 5, 600)));
        return cts;
    }
}
