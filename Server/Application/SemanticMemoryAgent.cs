using OllamaSharp;
using Domain;
using OllamaSharp.Models.Chat;
using Server.Infrastructure;

namespace Server.Application;

public class SemanticMemoryAgent
{
    private readonly IOllamaApiClient _ollama;

    public SemanticMemoryAgent(IOllamaApiClient ollama, IStorageRouter router)
    {
        _ollama = ollama;
        SystemTools.Router = router;
    }

    public async Task ProcessDumpAsync(BrainDumpRequest request, CancellationToken ct = default)
    {
        const string systemPrompt = @"
Jesteś systemem operacyjnym mózgu użytkownika. Otrzymujesz rozmyty, zaszumiony strumień świadomości (Brain Dump).
Twoim zadaniem jest wyodrębnienie niezależnych intencji i wywołanie odpowiednich narzędzi (Tools), aby zapisać je na dysku.
Ignoruj emocjonalne wypełniacze. Jeśli wpis dotyczy kilku różnych spraw (np. zakupy i naprawa auta), WYWOŁAJ KILKA NARZĘDZI w jednej sesji.";

        var chat = new Chat(_ollama, systemPrompt);

        Console.WriteLine($"\n[AGENT] Rozpoczynam analizę strumienia z {request.Timestamp:HH:mm:ss}...");

        var prompt = $"Strumień: {request.RawInput}";

        // OllamaSharp automatycznie generuje te klasy na podstawie atrybutu [OllamaTool]
        var tools = new Tool[] 
        { 
            new SaveActionItemTool(),
            new SaveStudyNoteTool(), 
            new SaveMaintenanceTaskTool() 
        };

        // Podpinamy nasłuchiwanie na eventy, aby widzieć w konsoli, co robi LLM (opcjonalnie)
        chat.OnToolCall += (_, call) => Console.WriteLine($"\n[LLM WIDZI NARZĘDZIE] -> Model wywołuje: {call.Function?.Name}");
        
        // Chat.SendAsync przejmuje kontrolę. Jeśli wywołuje tool, robi to transparentnie w tle.
        await foreach (var token in chat.SendAsync(prompt, tools).WithCancellation(ct))
        {
            // Możemy wyświetlać bezpośrednią odpowiedź tekstową modelu (jeśli coś mówi poza narzędziami)
            Console.Write(token);
        }

        Console.WriteLine("\n[AGENT] Przetwarzanie i kompilacja zakończona pomyślnie.");
    }
}