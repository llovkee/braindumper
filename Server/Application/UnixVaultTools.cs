using OllamaSharp;
using Server.Infrastructure;

namespace Server.Application;

public static class UnixVaultTools
{
    public static IVaultFileSystem Vault { get; set; } = null!;
    public static ISkillRegistry SkillRegistry { get; set; } = null!;

    /// <summary>
    /// Zwraca drzewo katalogów i plików wewnątrz Vault.
    /// </summary>
    /// <param name="relativeDirectory">Ścieżka względna katalogu lub pusty ciąg dla katalogu głównego.</param>
    [OllamaTool]
    public static string ListFiles(string relativeDirectory)
    {
        try
        {
            var normalized = NormalizePath(relativeDirectory);
            return Vault.ListFiles(normalized, includeSystem: false);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[IO ERROR] ListFiles ({relativeDirectory}): {ex.Message}");
            return $"Błąd listowania katalogu {relativeDirectory}: {ex.Message}";
        }
    }

    /// <summary>
    /// Wyszukuje wzorzec regex we wszystkich plikach Markdown w Vault.
    /// </summary>
    /// <param name="pattern">Wyrażenie regularne lub słowo kluczowe do wyszukania.</param>
    [OllamaTool]
    public static string SearchText(string pattern)
    {
        try
        {
            return Vault.SearchText(pattern ?? string.Empty);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[IO ERROR] SearchText ({pattern}): {ex.Message}");
            return $"Błąd wyszukiwania wzorca '{pattern}': {ex.Message}";
        }
    }

    /// <summary>
    /// Odczytuje początkowe linie wskazanego pliku w Vault.
    /// </summary>
    /// <param name="relativePath">Ścieżka względna pliku Markdown.</param>
    /// <param name="maxLines">Maksymalna liczba linii do odczytu.</param>
    [OllamaTool]
    public static string ReadFile(string relativePath, int maxLines)
    {
        try
        {
            var normalized = NormalizePath(relativePath);
            var limit = maxLines <= 0 ? 100 : maxLines;
            return Vault.ReadFile(normalized, limit);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[IO ERROR] ReadFile ({relativePath}): {ex.Message}");
            return $"Błąd odczytu pliku {relativePath}: {ex.Message}";
        }
    }

    /// <summary>
    /// Dopisuje sformatowaną treść Markdown na koniec wskazanego pliku.
    /// </summary>
    /// <param name="relativePath">Ścieżka względna pliku docelowego.</param>
    /// <param name="content">Treść Markdown do dopisania.</param>
    [OllamaTool]
    public static string AppendToFile(string relativePath, string content)
    {
        var normalized = NormalizePath(relativePath);
        if (IsProtectedSystemPath(normalized))
        {
            return "Błąd: Brak uprawnień do modyfikacji chronionych plików systemowych.";
        }

        try
        {
            Vault.AppendToFileAsync(normalized, content ?? string.Empty).GetAwaiter().GetResult();
            Console.WriteLine($"[IO] Dopisano do pliku: {normalized}");
            return $"Dopisano treść do pliku: {normalized}";
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[IO ERROR] AppendToFile ({normalized}): {ex.Message}");
            return $"Błąd dopisywania do pliku {normalized}: {ex.Message}";
        }
    }

    /// <summary>
    /// Tworzy nowy plik lub nadpisuje istniejący w Vault. Służy też do zapisu nowych skilli w .system/skills/.
    /// </summary>
    /// <param name="relativePath">Ścieżka względna pliku.</param>
    /// <param name="content">Pełna zawartość pliku.</param>
    [OllamaTool]
    public static string WriteFile(string relativePath, string content)
    {
        var normalized = NormalizePath(relativePath);
        if (IsProtectedSystemPath(normalized))
        {
            return "Błąd: Brak uprawnień do zapisu w chronionej części .system.";
        }

        try
        {
            Vault.WriteFileAsync(normalized, content ?? string.Empty).GetAwaiter().GetResult();
            Console.WriteLine($"[IO] Zapisano plik: {normalized}");

            if (normalized.StartsWith(".system/skills/", StringComparison.OrdinalIgnoreCase))
            {
                SkillRegistry.Reload();
                Console.WriteLine($"[SYSTEM] Przeładowano rejestr skilli po zapisie: {normalized}");
                return $"Zapisano skill i przeładowano rejestr: {normalized}";
            }

            return $"Zapisano plik: {normalized}";
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[IO ERROR] WriteFile ({normalized}): {ex.Message}");
            return $"Błąd zapisu pliku {normalized}: {ex.Message}";
        }
    }

    private static bool IsProtectedSystemPath(string normalizedPath)
    {
        if (!normalizedPath.Equals(".system", StringComparison.OrdinalIgnoreCase) &&
            !normalizedPath.StartsWith(".system/", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return !normalizedPath.StartsWith(".system/skills/", StringComparison.OrdinalIgnoreCase);
    }

    private static string NormalizePath(string? path)
    {
        var normalized = (path ?? string.Empty).Replace('\\', '/').Trim();
        if (normalized.StartsWith("~/", StringComparison.Ordinal))
        {
            normalized = normalized[2..];
        }

        if (normalized.StartsWith("vault/", StringComparison.OrdinalIgnoreCase))
        {
            normalized = normalized[6..];
        }

        return normalized.TrimStart('/');
    }
}