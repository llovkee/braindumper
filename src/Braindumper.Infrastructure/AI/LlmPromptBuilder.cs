using System.Text.Json;
using Braindumper.Application.Abstractions;
using Microsoft.Extensions.AI;

namespace Braindumper.Infrastructure.AI;

internal static class LlmPromptBuilder
{
    public static ChatOptions BuildChatOptions(LlmCompletionRequest request, bool forceJson) => new()
    {
        Temperature = request.Temperature,
        ResponseFormat = forceJson ? BuildJsonResponseFormat(request) : ChatResponseFormat.Text
    };

    public static IReadOnlyList<ChatMessage> BuildInitialMessages(LlmCompletionRequest request, bool enforceJsonNotice)
    {
        string systemPrompt = enforceJsonNotice
            ? $"{request.SystemPrompt}\n\nRespond with strictly valid JSON only. Do not include markdown fences or explanatory prose."
            : request.SystemPrompt;

        return
        [
            new ChatMessage(ChatRole.System, systemPrompt),
            new ChatMessage(ChatRole.User, request.UserPrompt)
        ];
    }

    public static IReadOnlyList<ChatMessage> BuildRepairMessages(
        LlmCompletionRequest request,
        string invalidPayload,
        string parseError)
    {
        string schemaHint = string.IsNullOrWhiteSpace(request.JsonSchema)
            ? string.Empty
            : $"\nExpected JSON schema:\n{request.JsonSchema}";

        string repairPrompt =
            $"Your previous response could not be parsed as valid JSON.\nError: {parseError}{schemaHint}\n\n" +
            $"Previous invalid output:\n{invalidPayload}\n\n" +
            "Return ONLY a single repaired, strictly valid JSON value with no markdown fences or extra text.";

        return
        [
            new ChatMessage(ChatRole.System, "You repair malformed JSON into strictly valid JSON matching the requested schema."),
            new ChatMessage(ChatRole.User, repairPrompt)
        ];
    }

    private static ChatResponseFormatJson BuildJsonResponseFormat(LlmCompletionRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.JsonSchema))
        {
            return ChatResponseFormat.Json;
        }

        try
        {
            using JsonDocument schemaDoc = JsonDocument.Parse(request.JsonSchema);
            return ChatResponseFormat.ForJsonSchema(
                schemaDoc.RootElement.Clone(),
                schemaName: request.JsonSchemaName);
        }
        catch (JsonException)
        {
            return ChatResponseFormat.Json;
        }
    }
}
