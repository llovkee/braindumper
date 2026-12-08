using System.Text.Json;
using System.Text.Json.Serialization;
using Braindumper.Domain.Common;

namespace Braindumper.Infrastructure.AI;

internal static class LlmJsonExtractor
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        AllowTrailingCommas = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        Converters = { new JsonStringEnumConverter() }
    };

    public static Result<T> TryDeserialize<T>(string? rawResponse)
        where T : class
    {
        if (string.IsNullOrWhiteSpace(rawResponse))
        {
            return Result<T>.Failure(Error.ExternalFailure("llm.empty_response", "Model zwrócił pustą odpowiedź."));
        }

        string candidate = ExtractJsonPayload(rawResponse);
        if (string.IsNullOrWhiteSpace(candidate))
        {
            return Result<T>.Failure(Error.ExternalFailure("llm.no_json_found", "Odpowiedź modelu nie zawiera obiektu ani tablicy JSON."));
        }

        try
        {
            T? parsed = JsonSerializer.Deserialize<T>(candidate, SerializerOptions);
            if (parsed is null)
            {
                return Result<T>.Failure(Error.ExternalFailure("llm.null_json", "Deserializacja JSON z modelu zwróciła wartość null."));
            }

            return Result<T>.Success(parsed);
        }
        catch (JsonException ex)
        {
            return Result<T>.Failure(Error.ExternalFailure("llm.invalid_json", $"Nieprawidłowy JSON z modelu: {ex.Message}"));
        }
    }

    private static string ExtractJsonPayload(string raw)
    {
        string trimmed = raw.Trim().TrimStart('\uFEFF');
        trimmed = StripMarkdownFence(trimmed);

        if (trimmed.StartsWith('{') || trimmed.StartsWith('['))
        {
            string? balanced = SliceBalancedJson(trimmed, 0);
            return balanced ?? trimmed;
        }

        int objectStart = trimmed.IndexOf('{');
        int arrayStart = trimmed.IndexOf('[');
        int startIndex = SelectFirstStart(objectStart, arrayStart);

        if (startIndex < 0)
        {
            return string.Empty;
        }

        return SliceBalancedJson(trimmed, startIndex) ?? trimmed[startIndex..];
    }

    private static string StripMarkdownFence(string input)
    {
        if (!input.StartsWith("```", StringComparison.Ordinal))
        {
            return input;
        }

        int firstNewline = input.IndexOf('\n');
        if (firstNewline < 0)
        {
            return input;
        }

        string body = input[(firstNewline + 1)..];
        int closingFence = body.LastIndexOf("```", StringComparison.Ordinal);
        return closingFence >= 0 ? body[..closingFence].Trim() : body.Trim();
    }

    private static int SelectFirstStart(int objectStart, int arrayStart)
    {
        if (objectStart < 0)
        {
            return arrayStart;
        }

        if (arrayStart < 0)
        {
            return objectStart;
        }

        return Math.Min(objectStart, arrayStart);
    }

    private static string? SliceBalancedJson(string text, int startIndex)
    {
        char openChar = text[startIndex];
        char closeChar = openChar == '{' ? '}' : ']';
        int depth = 0;
        bool inString = false;
        bool escaped = false;

        for (int index = startIndex; index < text.Length; index++)
        {
            char ch = text[index];
            if (inString)
            {
                if (escaped)
                {
                    escaped = false;
                }
                else if (ch == '\\')
                {
                    escaped = true;
                }
                else if (ch == '"')
                {
                    inString = false;
                }

                continue;
            }

            if (ch == '"')
            {
                inString = true;
            }
            else if (ch == openChar)
            {
                depth++;
            }
            else if (ch == closeChar)
            {
                depth--;
                if (depth == 0)
                {
                    return text[startIndex..(index + 1)];
                }
            }
        }

        return null;
    }
}
