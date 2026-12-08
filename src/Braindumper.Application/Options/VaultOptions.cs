namespace Braindumper.Application.Options;

public sealed class VaultOptions
{
    public const string SectionName = "Vault";

    public string RootPath { get; set; } = string.Empty;

    public string RulesSubdirectory { get; set; } = ".system/rules";

    public string ScriptsSubdirectory { get; set; } = ".system/scripts";

    public string CalendarSubdirectory { get; set; } = ".system/calendar";

    public string DefaultInboxPath { get; set; } = "inbox.md";
}
