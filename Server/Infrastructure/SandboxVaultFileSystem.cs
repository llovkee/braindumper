namespace Server.Infrastructure;
using System.Text;
using System.Text.RegularExpressions;

public class SandboxVaultFileSystem : IVaultFileSystem
{
    private readonly string _rootPath;
    private readonly string _rootPathWithSeparator;

    public SandboxVaultFileSystem()
    {
        var userHome = Directory.GetCurrentDirectory();
        _rootPath = Path.GetFullPath(Path.Combine(userHome, "vault"));
        _rootPathWithSeparator = _rootPath.EndsWith(Path.DirectorySeparatorChar)
            ? _rootPath
            : _rootPath + Path.DirectorySeparatorChar;

        Directory.CreateDirectory(_rootPath);
    }

    public string ListFiles(string relativeDirectory = "", bool includeSystem = false)
    {
        var targetDir = ResolveSafePath(relativeDirectory);
        if (!Directory.Exists(targetDir))
        {
            return $"Katalog nie istnieje: {relativeDirectory}";
        }

        var entries = Directory.EnumerateFileSystemEntries(targetDir, "*", SearchOption.AllDirectories)
            .Select(path => Path.GetRelativePath(_rootPath, path))
            .Where(rel => includeSystem || !rel.StartsWith(".system", StringComparison.OrdinalIgnoreCase))
            .OrderBy(rel => rel)
            .ToList();

        return entries.Count == 0
            ? "Katalog jest pusty."
            : string.Join(Environment.NewLine, entries);
    }

    public string SearchText(string pattern)
    {
        if (string.IsNullOrWhiteSpace(pattern))
        {
            return "Wzorzec wyszukiwania jest pusty.";
        }

        var regex = new Regex(pattern, RegexOptions.IgnoreCase | RegexOptions.Compiled);
        var results = new List<string>();

        var files = Directory.EnumerateFiles(_rootPath, "*.md", SearchOption.AllDirectories)
            .Where(f => !Path.GetRelativePath(_rootPath, f).StartsWith(".system", StringComparison.OrdinalIgnoreCase));

        foreach (var file in files)
        {
            var relPath = Path.GetRelativePath(_rootPath, file);
            var lines = File.ReadLines(file);
            int lineNumber = 0;

            foreach (var line in lines)
            {
                lineNumber++;
                if (regex.IsMatch(line))
                {
                    results.Add($"{relPath}:{lineNumber}: {line.Trim()}");
                    if (results.Count >= 50) return string.Join(Environment.NewLine, results);
                }
            }
        }

        return results.Count == 0
            ? "Brak dopasowań."
            : string.Join(Environment.NewLine, results);
    }

    public string ReadFile(string relativePath, int maxLines = 100)
    {
        var fullPath = ResolveSafePath(relativePath);
        if (!File.Exists(fullPath))
        {
            return $"Plik nie istnieje: {relativePath}";
        }

        var lines = File.ReadLines(fullPath).Take(maxLines);
        return string.Join(Environment.NewLine, lines);
    }

    public async Task AppendToFileAsync(string relativePath, string content, CancellationToken ct = default)
    {
        var fullPath = ResolveSafePath(relativePath);
        EnsureParentDirectory(fullPath);

        var formattedContent = content.EndsWith(Environment.NewLine)
            ? content
            : content + Environment.NewLine;

        await File.AppendAllTextAsync(fullPath, formattedContent, Encoding.UTF8, ct);
    }

    public async Task WriteFileAsync(string relativePath, string content, CancellationToken ct = default)
    {
        var fullPath = ResolveSafePath(relativePath);
        EnsureParentDirectory(fullPath);

        await File.WriteAllTextAsync(fullPath, content, Encoding.UTF8, ct);
    }

    private string ResolveSafePath(string relativePath)
    {
        var cleaned = relativePath.TrimStart('~', '/', '\\');
        var combined = Path.GetFullPath(Path.Combine(_rootPath, cleaned));

        if (!combined.Equals(_rootPath, StringComparison.Ordinal) &&
            !combined.StartsWith(_rootPathWithSeparator, StringComparison.Ordinal))
        {
            throw new UnauthorizedAccessException($"Odmowa dostępu poza katalog Vault: {relativePath}");
        }

        return combined;
    }

    private static void EnsureParentDirectory(string fullPath)
    {
        var dir = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }
    }
}