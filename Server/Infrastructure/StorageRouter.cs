namespace Server.Infrastructure;

public interface IStorageRouter
{
    Task SaveActionItemAsync(string task, string context, CancellationToken ct = default);
    Task SaveStudyNoteAsync(string subject, string topic, string mnemonicSuggestion, CancellationToken ct = default);
    Task SaveMaintenanceTaskAsync(string component, string issueDescription, string suggestedAction, CancellationToken ct = default);
}

public class LocalMarkdownStorageRouter : IStorageRouter
{
    private readonly string _vaultPath = Path.Combine(Environment.CurrentDirectory, "vault");

    public LocalMarkdownStorageRouter()
    {
        Directory.CreateDirectory(_vaultPath);
        // Tworzenie podkatalogów (inbox, uni, garage) pominięte dla zwięzłości
    }

    public async Task SaveActionItemAsync(string task, string context, CancellationToken ct = default)
    {
        Console.WriteLine($"[TOOL] Zapisuję ActionItem: {task} | Kontekst: {context}");
        // Docelowo: File.AppendAllTextAsync("~/vault/inbox/daily_chores.md", $"- [ ] **{task}**: {context}\n", ct);
        await Task.CompletedTask;
    }

    public async Task SaveStudyNoteAsync(string subject, string topic, string mnemonicSuggestion, CancellationToken ct = default)
    {
        Console.WriteLine($"[TOOL] Zapisuję Notatkę: [{subject}] {topic} | Mnemotechnika: {mnemonicSuggestion}");
        // Docelowo: File.WriteAllTextAsync($"~/vault/uni/{topic}.md", $"# {topic}\n## Mnemotechnika\n> {mnemonicSuggestion}", ct);
        await Task.CompletedTask;
    }

    public async Task SaveMaintenanceTaskAsync(string component, string issueDescription, string suggestedAction, CancellationToken ct = default)
    {
        Console.WriteLine($"[TOOL] Zapisuję Log Serwisowy: {component} | Problem: {issueDescription}");
        // Docelowo: Append to markdown table w ~/vault/garage/backlog.md
        await Task.CompletedTask;
    }
}