using System.Collections.Concurrent;
using Server.Application;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;

namespace Server.Infrastructure;

public class FileSkillRegistry(IVaultFileSystem vault) : ISkillRegistry
{
    private readonly IDeserializer _yamlDeserializer = new DeserializerBuilder()
        .WithNamingConvention(CamelCaseNamingConvention.Instance)
        .IgnoreUnmatchedProperties()
        .Build();
    private ConcurrentDictionary<string, SkillDefinition> _skills = new(StringComparer.OrdinalIgnoreCase);
    private string _corePrompt = string.Empty;

    public IReadOnlyList<SkillDefinition> GetAllSkills() => _skills.Values.ToList();

    public SkillDefinition GetSkillOrDefault(string name)
    {
        if (!string.IsNullOrWhiteSpace(name) && _skills.TryGetValue(name.Trim(), out var skill))
        {
            return skill;
        }

        if (_skills.TryGetValue("default", out var defaultSkill))
        {
            return defaultSkill;
        }

        return new SkillDefinition(
            "fallback",
            "Domyślny zapis do inbox.md",
            "Zapisz treść użytkownika do pliku inbox.md.",
            ".system/skills/default.md");
    }

    public string GetCorePrompt() => _corePrompt;

    public void Reload()
    {
        var rawCore = vault.ReadFile(".system/core_prompt.md", 500);
        _corePrompt = rawCore.StartsWith("Plik nie istnieje:", StringComparison.Ordinal)
            ? string.Empty
            : rawCore;

        var listing = vault.ListFiles(".system/skills", includeSystem: true);
        if (listing.StartsWith("Katalog", StringComparison.Ordinal))
        {
            _skills.Clear();
            return;
        }

        var updated = new ConcurrentDictionary<string, SkillDefinition>(StringComparer.OrdinalIgnoreCase);
        var markdownFiles = listing
            .Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries)
            .Where(path => path.EndsWith(".md", StringComparison.OrdinalIgnoreCase));

        foreach (var relativePath in markdownFiles)
        {
            var content = vault.ReadFile(relativePath, 500);
            if (content.StartsWith("Plik nie istnieje:", StringComparison.Ordinal)) continue;

            var parsed = ParseSkillFile(relativePath, content);
            updated[parsed.Name] = parsed;
        }

        _skills = updated;
    }

    private SkillDefinition ParseSkillFile(string relativePath, string content)
    {
        var fallbackName = Path.GetFileNameWithoutExtension(relativePath);
        var normalized = content.Replace("\r\n", "\n");

        if (!normalized.StartsWith("---\n", StringComparison.Ordinal))
        {
            return new SkillDefinition(fallbackName, "Brak opisu.", normalized.Trim(), relativePath);
        }

        var endMarkerIndex = normalized.IndexOf("\n---\n", 4, StringComparison.Ordinal);
        if (endMarkerIndex == -1)
        {
            return new SkillDefinition(fallbackName, "Brak opisu.", normalized.Trim(), relativePath);
        }

        var yamlBlock = normalized.Substring(4, endMarkerIndex - 4);
        var markdownBody = normalized.Substring(endMarkerIndex + 5).Trim();

        try
        {
            var header = _yamlDeserializer.Deserialize<SkillFrontmatter>(yamlBlock);
            var name = string.IsNullOrWhiteSpace(header?.Name) ? fallbackName : header.Name.Trim();
            var description = string.IsNullOrWhiteSpace(header?.Description) ? "Brak opisu." : header.Description.Trim();

            return new SkillDefinition(name, description, markdownBody, relativePath);
        }
        catch
        {
            return new SkillDefinition(fallbackName, "Błąd parsowania nagłówka YAML.", markdownBody, relativePath);
        }
    }

    private sealed class SkillFrontmatter
    {
        public string? Name { get; set; }
        public string? Description { get; set; }
    }
}