using System.Text;
using OllamaSharp;
using Domain;
using OllamaSharp.Models.Chat;
using Server.Infrastructure;

namespace Server.Application;

public class SemanticMemoryAgent
{
    private readonly IOllamaApiClient _ollama;
    private readonly ISkillRegistry _skillRegistry;

    public SemanticMemoryAgent(
        IOllamaApiClient ollama,
        IVaultFileSystem vault,
        ISkillRegistry skillRegistry)
    {
        _ollama = ollama;
        _skillRegistry = skillRegistry;

        UnixVaultTools.Vault = vault;
        UnixVaultTools.SkillRegistry = skillRegistry;
    }

    public async Task ProcessDumpAsync(BrainDumpRequest request, CancellationToken ct = default)
    {
        Console.WriteLine($"\n[AGENT] Otrzymano zrzut ({request.Timestamp:HH:mm:ss}).");

        // Etap 1: Wybór skilla na podstawie samych opisów
        var selectedSkill = await RouteToSkillAsync(request.RawInput, ct);
        Console.WriteLine($"[RUTER] Wybrano skill: {selectedSkill.Name}");

        // Etap 2: Budowa docelowego kontekstu i egzekucja z narzędziami
        var executionPrompt = BuildExecutionPrompt(selectedSkill, request.Timestamp);
        var executionChat = new Chat(_ollama, executionPrompt);

        var tools = new object[]
        {
            new ListFilesTool(),
            new SearchTextTool(),
            new ReadFileTool(),
            new AppendToFileTool(),
            new WriteFileTool()
        };

        executionChat.OnToolCall += (_, call) =>
            Console.WriteLine($"[TOOL] Wywołanie: {call.Function?.Name}");

        await foreach (var token in executionChat.SendAsync(request.RawInput, tools).WithCancellation(ct))
        {
            Console.Write(token);
        }

        Console.WriteLine("\n[AGENT] Zakończono przetwarzanie.");
    }

    private async Task<SkillDefinition> RouteToSkillAsync(string rawInput, CancellationToken ct)
    {
        var skills = _skillRegistry.GetAllSkills();
        if (skills.Count <= 1)
        {
            return _skillRegistry.GetSkillOrDefault("default");
        }

        var catalogBuilder = new StringBuilder();
        foreach (var skill in skills)
        {
            catalogBuilder.AppendLine($"- {skill.Name}: {skill.Description}");
        }

        var routerSystemPrompt = $"""
            Jesteś klasyfikatorem intencji. Wybierz jeden skill z listy, który najlepiej pasuje do wejścia użytkownika.
            Zwróć wyłącznie samą nazwę skilla, bez kropek, cudzysłowów ani wyjaśnień.

            Dostępne skille:
            {catalogBuilder}
            """;

        var routerChat = new Chat(_ollama, routerSystemPrompt);
        var responseBuilder = new StringBuilder();

        await foreach (var token in routerChat.SendAsync(rawInput).WithCancellation(ct))
        {
            responseBuilder.Append(token);
        }

        var rawSkillName = responseBuilder.ToString()
            .Trim()
            .Trim('"', '\'', '`', '.');

        return _skillRegistry.GetSkillOrDefault(rawSkillName);
    }

    private string BuildExecutionPrompt(SkillDefinition activeSkill, DateTime timestamp)
    {
        return $"""
            {_skillRegistry.GetCorePrompt()}

            --- AKTYWNY SKILL: {activeSkill.Name} ---
            {activeSkill.Instructions}

            Aktualny czas zrzutu (ISO 8601): {timestamp:O}
            """;
    }
}