using System.ClientModel;
using Braindumper.Application.Abstractions;
using Braindumper.Application.Options;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OllamaSharp;
using OpenAI;

namespace Braindumper.Infrastructure.AI;

public sealed class HybridLlmClientFactory : ILlmClientFactory
{
    public const string OllamaHttpClientName = "Braindumper.Ollama";
    public const string OpenAiEndpointEnvVar = "BRAINDUMPER_OPENAI_ENDPOINT";

    private readonly AiOptions _options;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger<HybridLlmClientFactory> _logger;

    public HybridLlmClientFactory(
        IOptions<AiOptions> options,
        IHttpClientFactory httpClientFactory,
        ILogger<HybridLlmClientFactory> logger)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(httpClientFactory);
        ArgumentNullException.ThrowIfNull(logger);

        _options = options.Value;
        _httpClientFactory = httpClientFactory;
        _logger = logger;
    }

    public LlmProviderKind ResolveProviderForStage(LlmStage stage)
    {
        string? configuredProvider = stage switch
        {
            LlmStage.Decompose => _options.Routing.Decompose,
            LlmStage.Enrich => _options.Routing.Enrich,
            LlmStage.ActionPlanning => _options.Routing.ActionPlanning,
            LlmStage.ProfileSynthesis => _options.Routing.ProfileSynthesis,
            _ => _options.DefaultProvider
        };

        return ParseProvider(string.IsNullOrWhiteSpace(configuredProvider)
            ? _options.DefaultProvider
            : configuredProvider);
    }

    public LlmProviderKind ResolveEmbeddingProvider() => ParseProvider(_options.DefaultProvider);

    public bool IsProviderConfigured(LlmProviderKind provider) => provider switch
    {
        LlmProviderKind.Ollama => IsOllamaConfigured(),
        LlmProviderKind.OpenAI => IsOpenAiConfigured(),
        _ => false
    };

    public IChatClient? CreateChatClient(LlmProviderKind provider) => provider switch
    {
        LlmProviderKind.Ollama => CreateOllamaClient(_options.Providers.Ollama.ChatModel),
        LlmProviderKind.OpenAI => CreateOpenAiChatClient(),
        _ => null
    };

    public IEmbeddingGenerator<string, Embedding<float>>? CreateEmbeddingGenerator(LlmProviderKind provider) => provider switch
    {
        LlmProviderKind.Ollama => CreateOllamaClient(_options.Providers.Ollama.EmbeddingModel),
        LlmProviderKind.OpenAI => CreateOpenAiEmbeddingGenerator(),
        _ => null
    };

    public async Task<bool> ProbeAvailabilityAsync(LlmProviderKind provider, CancellationToken cancellationToken = default)
    {
        if (provider == LlmProviderKind.OpenAI)
        {
            return IsOpenAiConfigured();
        }

        if (!IsOllamaConfigured())
        {
            return false;
        }

        try
        {
            using OllamaApiClient? client = CreateOllamaClient(_options.Providers.Ollama.ChatModel);
            if (client is null)
            {
                return false;
            }

            return await client.IsRunningAsync(cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or InvalidOperationException)
        {
            AiLog.OllamaProbeFailed(_logger, _options.Providers.Ollama.Endpoint, ex);
            return false;
        }
    }

    private static LlmProviderKind ParseProvider(string? providerName)
    {
        if (string.Equals(providerName?.Trim(), "OpenAI", StringComparison.OrdinalIgnoreCase))
        {
            return LlmProviderKind.OpenAI;
        }

        return LlmProviderKind.Ollama;
    }

    private bool IsOllamaConfigured()
    {
        OllamaProviderOptions ollama = _options.Providers.Ollama;
        return TryParseHttpUri(ollama.Endpoint, out _)
            && !string.IsNullOrWhiteSpace(ollama.ChatModel);
    }

    private bool IsOpenAiConfigured()
    {
        OpenAiProviderOptions openAi = _options.Providers.OpenAI;
        if (!openAi.Enabled || string.IsNullOrWhiteSpace(openAi.Model) || string.IsNullOrWhiteSpace(openAi.ApiKeyEnv))
        {
            return false;
        }

        string? apiKey = Environment.GetEnvironmentVariable(openAi.ApiKeyEnv);
        return !string.IsNullOrWhiteSpace(apiKey);
    }

    private OllamaApiClient? CreateOllamaClient(string modelName)
    {
        OllamaProviderOptions ollama = _options.Providers.Ollama;
        if (!TryParseHttpUri(ollama.Endpoint, out Uri? endpointUri) || string.IsNullOrWhiteSpace(modelName))
        {
            return null;
        }

        HttpClient httpClient = _httpClientFactory.CreateClient(OllamaHttpClientName);
        httpClient.BaseAddress = endpointUri;
        httpClient.Timeout = TimeSpan.FromSeconds(Math.Clamp(_options.RequestTimeoutSeconds, 5, 600));
        return new OllamaApiClient(httpClient, modelName.Trim());
    }

    private IChatClient? CreateOpenAiChatClient()
    {
        OpenAIClient? client = CreateOpenAiClient();
        if (client is null)
        {
            return null;
        }

        return client.GetChatClient(_options.Providers.OpenAI.Model.Trim()).AsIChatClient();
    }

    private IEmbeddingGenerator<string, Embedding<float>>? CreateOpenAiEmbeddingGenerator()
    {
        OpenAiProviderOptions openAi = _options.Providers.OpenAI;
        if (string.IsNullOrWhiteSpace(openAi.EmbeddingModel))
        {
            return null;
        }

        OpenAIClient? client = CreateOpenAiClient();
        if (client is null)
        {
            return null;
        }

        return client.GetEmbeddingClient(openAi.EmbeddingModel.Trim()).AsIEmbeddingGenerator();
    }

    private OpenAIClient? CreateOpenAiClient()
    {
        if (!IsOpenAiConfigured())
        {
            return null;
        }

        string apiKey = Environment.GetEnvironmentVariable(_options.Providers.OpenAI.ApiKeyEnv)!.Trim();
        OpenAIClientOptions clientOptions = new()
        {
            NetworkTimeout = TimeSpan.FromSeconds(Math.Clamp(_options.RequestTimeoutSeconds, 5, 600))
        };

        string? customEndpoint = Environment.GetEnvironmentVariable(OpenAiEndpointEnvVar);
        if (TryParseHttpUri(customEndpoint, out Uri? customUri))
        {
            clientOptions.Endpoint = customUri;
        }

        return new OpenAIClient(new ApiKeyCredential(apiKey), clientOptions);
    }

    private static bool TryParseHttpUri(string? value, out Uri? uri)
    {
        if (Uri.TryCreate(value?.Trim(), UriKind.Absolute, out Uri? parsed)
            && (parsed.Scheme == Uri.UriSchemeHttp || parsed.Scheme == Uri.UriSchemeHttps))
        {
            uri = parsed;
            return true;
        }

        uri = null;
        return false;
    }
}
