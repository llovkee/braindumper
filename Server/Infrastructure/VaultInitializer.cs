namespace Server.Infrastructure;

public static class VaultInitializer
{
    public static async Task EnsureInitializedAsync(IVaultFileSystem vault, CancellationToken ct = default)
    {
        await CreateIfMissingAsync(vault, "inbox.md", "# Inbox\n\n", ct);

        await CreateIfMissingAsync(vault, ".system/core_prompt.md", """
            Jesteś orkiestratorem wiedzy w systemie opartym o pliki Markdown.
            Operujesz wyłącznie wewnątrz katalogu Vault za pomocą dostarczonych narzędzi.
            Przed zapisem sprawdź strukturę katalogów lub wyszukaj istniejące notatki, aby unikać duplikatów.
            Ignoruj emocjonalne wypełniacze i zapisuj czyste informacje.
            """, ct);

        await CreateIfMissingAsync(vault, ".system/skills/default.md", """
            ---
            name: default
            description: Domyślny zapis ogólnych myśli, zadań i luźnych notatek do pliku inbox.md lub tematycznego katalogu.
            ---
            Sformatuj myśl użytkownika jako zwięzły punkt listy Markdown lub zadanie `- [ ]`.
            Jeśli istnieje pasujący plik tematyczny w Vault, dopisz treść do niego.
            W przeciwnym razie dopisz treść do pliku `inbox.md`.
            """, ct);

        await CreateIfMissingAsync(vault, ".system/skills/meta_config.md", """
            ---
            name: meta_config
            description: Użyj wyłącznie, gdy użytkownik jawnie wydaje polecenie zmiany zachowania systemu lub utworzenia nowej reguły.
            ---
            Użytkownik definiuje nową regułę organizacji wiedzy.
            Utwórz nowy plik w katalogu `.system/skills/<nazwa_skilla>.md` za pomocą narzędzia `WriteFile`.
            Zachowaj format nagłówka YAML Frontmatter z polami `name` oraz `description`.
            """, ct);
    }

    private static async Task CreateIfMissingAsync(
        IVaultFileSystem vault,
        string relativePath,
        string defaultContent,
        CancellationToken ct)
    {
        var existing = vault.ReadFile(relativePath, 1);
        if (existing.StartsWith("Plik nie istnieje:", StringComparison.Ordinal))
        {
            await vault.WriteFileAsync(relativePath, defaultContent.Trim() + Environment.NewLine, ct);
        }
    }
}