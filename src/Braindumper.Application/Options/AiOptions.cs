namespace Braindumper.Application.Options;

public sealed class AiOptions
{
    public const string SectionName = "Ai";

    public string DefaultProvider { get; set; } = "Ollama";

    public AiProvidersOptions Providers { get; } = new();

    public AiRoutingOptions Routing { get; } = new();

    public int MaxJsonRepairAttempts { get; set; } = 1;

    public int RequestTimeoutSeconds { get; set; } = 90;
}

public sealed class AiProvidersOptions
{
    public OllamaProviderOptions Ollama { get; } = new();

    public OpenAiProviderOptions OpenAI { get; } = new();
}

public sealed class OllamaProviderOptions
{
    public string Endpoint { get; set; } = "http://localhost:11434";

    public string ChatModel { get; set; } = "gemma4:e4b";

    public string EmbeddingModel { get; set; } = "nomic-embed-text";
}

public sealed class OpenAiProviderOptions
{
    public bool Enabled { get; set; }

    public string Model { get; set; } = "gpt-4o-mini";

    public string EmbeddingModel { get; set; } = "text-embedding-3-small";

    public string ApiKeyEnv { get; set; } = "BRAINDUMPER_OPENAI_KEY";
}

public sealed class AiRoutingOptions
{
    public string Decompose { get; set; } = "Ollama";

    public string Enrich { get; set; } = "Ollama";

    public string ActionPlanning { get; set; } = "Ollama";

    public string ProfileSynthesis { get; set; } = "Ollama";
}
