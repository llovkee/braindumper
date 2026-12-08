using Braindumper.Application.Abstractions;
using Braindumper.Application.Options;
using Braindumper.Application.Pipeline;
using Braindumper.Domain.Common;
using Braindumper.Domain.Thoughts;
using Braindumper.Infrastructure.Vault;
using Microsoft.Extensions.Options;

namespace Braindumper.UnitTests.Infrastructure.Storage;

public sealed class SandboxVaultFileSystemTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 8, 12, 0, 0, TimeSpan.Zero);

    private readonly string _vaultRoot;
    private readonly SandboxVaultFileSystem _vault;

    public SandboxVaultFileSystemTests()
    {
        _vaultRoot = Path.Combine(Path.GetTempPath(), $"braindumper-vault-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_vaultRoot);
        _vault = new SandboxVaultFileSystem(Options.Create(new VaultOptions { RootPath = _vaultRoot }));
    }

    public void Dispose()
    {
        _vault.Dispose();
        if (Directory.Exists(_vaultRoot))
        {
            Directory.Delete(_vaultRoot, recursive: true);
        }
    }

    [Theory]
    [InlineData("../outside.md")]
    [InlineData("notes/../../escape.md")]
    [InlineData("/etc/passwd")]
    [InlineData("\\Windows\\system.ini")]
    [InlineData("~/secret.md")]
    [InlineData("C:evil.md")]
    [InlineData("notes/./hidden.md")]
    [InlineData("notes\0evil.md")]
    public async Task ResolveAndOperations_ShouldRejectPathTraversal(string unsafePath)
    {
        Result<string> resolveResult = _vault.ResolveSafePath(unsafePath);
        Result<VaultNote> writeResult = await _vault.WriteNoteAtomicAsync(unsafePath, "payload");
        Result<VaultNote> readResult = await _vault.ReadNoteAsync(unsafePath);

        Assert.True(resolveResult.IsFailure);
        Assert.Equal(ErrorType.Forbidden, resolveResult.Error.Type);
        Assert.True(writeResult.IsFailure);
        Assert.Equal(ErrorType.Forbidden, writeResult.Error.Type);
        Assert.True(readResult.IsFailure);
        Assert.Equal(ErrorType.Forbidden, readResult.Error.Type);
    }

    [Fact]
    public async Task SystemDirectory_ShouldBlockDirectWritesButAllowDedicatedRuleExport()
    {
        Result<VaultNote> directWrite = await _vault.WriteNoteAtomicAsync(".system/rules/focus.md", "# hacked");
        Result<VaultNote> directRead = await _vault.ReadNoteAsync(".system/rules/focus.md");
        Result<bool> directExists = await _vault.ExistsAsync(".system/scripts/run.sh");

        Assert.True(directWrite.IsFailure);
        Assert.Equal("vault.system_path_forbidden", directWrite.Error.Code);
        Assert.True(directRead.IsFailure);
        Assert.True(directExists.IsFailure);

        Result ruleExport = await _vault.WriteSystemRuleExportAsync("focus-rule.md", "# Focus Rule\n");
        Result traversalRuleExport = await _vault.WriteSystemRuleExportAsync("../escape.md", "# Nope");
        Result nonMarkdownRuleExport = await _vault.WriteSystemRuleExportAsync("script.sh", "echo nope");

        Assert.True(ruleExport.IsSuccess);
        Assert.True(File.Exists(Path.Combine(_vaultRoot, ".system", "rules", "focus-rule.md")));
        Assert.True(traversalRuleExport.IsFailure);
        Assert.Equal(ErrorType.Forbidden, traversalRuleExport.Error.Type);
        Assert.True(nonMarkdownRuleExport.IsFailure);

        await _vault.WriteNoteAtomicAsync("inbox.md", "# Inbox\nHello");
        Result<IReadOnlyList<VaultNoteSummary>> listed = await _vault.ListNotesAsync();

        Assert.True(listed.IsSuccess);
        VaultNoteSummary onlyNote = Assert.Single(listed.Value);
        Assert.Equal("inbox.md", onlyNote.RelativePath);
    }

    [Fact]
    public async Task WriteNoteAtomicAsync_ShouldDetectSha256ConflictAfterManualEdit()
    {
        Result<VaultNote> initial = await _vault.WriteNoteAtomicAsync("zadania/faktura.md", "# Faktura\nWersja 1");
        Assert.True(initial.IsSuccess);
        string staleHash = initial.Value.ContentHash;

        // Simulate manual edit in Obsidian outside SandboxVaultFileSystem
        string fullPath = Path.Combine(_vaultRoot, "zadania", "faktura.md");
        await File.WriteAllTextAsync(fullPath, "# Faktura\nReczna notatka uzytkownika");

        Result<VaultNote> conflictingWrite = await _vault.WriteNoteAtomicAsync(
            "zadania/faktura.md",
            "# Faktura\nProba nadpisania",
            expectedExistingHash: staleHash);

        Assert.True(conflictingWrite.IsFailure);
        Assert.Equal(ErrorType.Conflict, conflictingWrite.Error.Type);
        Assert.Equal("vault.hash_mismatch", conflictingWrite.Error.Code);

        Result<VaultNote> current = await _vault.ReadNoteAsync("zadania/faktura.md");
        Assert.True(current.IsSuccess);
        Assert.Contains("Reczna notatka uzytkownika", current.Value.Content, StringComparison.Ordinal);

        Result<VaultNote> validWrite = await _vault.WriteNoteAtomicAsync(
            "zadania/faktura.md",
            "# Faktura\nZaktualizowane bezpiecznie",
            expectedExistingHash: current.Value.ContentHash);

        Assert.True(validWrite.IsSuccess);
        Assert.Equal(SandboxVaultFileSystem.ComputeContentHash("# Faktura\nZaktualizowane bezpiecznie"), validWrite.Value.ContentHash);
    }

    [Fact]
    public async Task ConcurrentAppendAtomicAsync_ShouldSerializePerPathWithoutDataLossOrLeftoverTmpFiles()
    {
        const int writerCount = 24;
        Task<Result<VaultNote>>[] tasks = Enumerable.Range(0, writerCount)
            .Select(i => _vault.AppendToNoteAtomicAsync("inbox.md", $"<!-- atom:{i} -->\nEntry {i}"))
            .ToArray();

        Result<VaultNote>[] results = await Task.WhenAll(tasks);

        Assert.All(results, result => Assert.True(result.IsSuccess));

        Result<VaultNote> finalNote = await _vault.ReadNoteAsync("inbox.md");
        Assert.True(finalNote.IsSuccess);

        for (int i = 0; i < writerCount; i++)
        {
            Assert.Contains($"<!-- atom:{i} -->", finalNote.Value.Content, StringComparison.Ordinal);
        }

        string[] leftoverTmp = Directory.GetFiles(_vaultRoot, "*.tmp", SearchOption.AllDirectories);
        Assert.Empty(leftoverTmp);
    }

    [Fact]
    public async Task WriteNoteAtomicAsync_ShouldRejectSymlinkEscapingVaultRoot()
    {
        string outsideDir = Path.Combine(Path.GetTempPath(), $"braindumper-outside-{Guid.NewGuid():N}");
        Directory.CreateDirectory(outsideDir);
        try
        {
            string symlinkPath = Path.Combine(_vaultRoot, "escape-link");
            Directory.CreateSymbolicLink(symlinkPath, outsideDir);

            Result<VaultNote> writeResult = await _vault.WriteNoteAtomicAsync("escape-link/pwn.md", "secret");

            Assert.True(writeResult.IsFailure);
            Assert.Equal(ErrorType.Forbidden, writeResult.Error.Type);
            Assert.Equal("vault.symlink_escape", writeResult.Error.Code);
        }
        finally
        {
            if (Directory.Exists(outsideDir))
            {
                Directory.Delete(outsideDir, recursive: true);
            }
        }
    }

    [Fact]
    public void VaultAtomFormatter_ShouldEmitYamlFrontmatterAnchorMetadataAndWikilinks()
    {
        CognitiveMetadata metadata = CognitiveMetadata.Create(
            emotionalValence: -0.6,
            arousal: 0.75,
            activationFriction: ActivationFriction.High,
            requiredEnergy: EnergyLevel.Low,
            urgency: UrgencyLevel.Soon,
            dueAt: Now.AddDays(2),
            microStep: "Otwórz aplikację banku",
            mnemonicCue: "Prąd co miesiąc 10-tego").Value;

        ThoughtAtom atom = ThoughtAtom.Create(
            sourceDumpId: Guid.NewGuid(),
            kind: AtomKind.Task,
            title: "Zapłacić fakturę: prąd",
            normalizedContent: "Przelew za energię elektryczną przed terminem.",
            metadata: metadata,
            createdAt: Now,
            tags: ["finanse", "dom"]).Value;

        string markdown = VaultAtomFormatter.FormatStandaloneNote(atom, ["Budżet domowy", "Rachunki|2026"]);

        Assert.StartsWith("---\n", markdown, StringComparison.Ordinal);
        Assert.Contains("emotional_valence: -0.6", markdown, StringComparison.Ordinal);
        Assert.Contains("arousal: 0.75", markdown, StringComparison.Ordinal);
        Assert.Contains("activation_friction: high", markdown, StringComparison.Ordinal);
        Assert.Contains($"<!-- atom:{atom.Id:D} -->", markdown, StringComparison.Ordinal);
        Assert.Contains("# Zapłacić fakturę: prąd", markdown, StringComparison.Ordinal);
        Assert.Contains("> **Mikrokrok:** Otwórz aplikację banku", markdown, StringComparison.Ordinal);
        Assert.Contains("> **Skojarzenie:** Prąd co miesiąc 10-tego", markdown, StringComparison.Ordinal);
        Assert.Contains("## Powiązania", markdown, StringComparison.Ordinal);
        Assert.Contains("[[Budżet domowy]]", markdown, StringComparison.Ordinal);
        Assert.Contains("[[Rachunki-2026]]", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void VaultAtomFormatter_ResolveRelativePath_ShouldTransliteratePolishDiacriticsAndUsePolishFolders()
    {
        ThoughtAtom taskAtom = ThoughtAtom.Create(
            sourceDumpId: Guid.NewGuid(),
            kind: AtomKind.Task,
            title: "Zapłata rachunku za prąd",
            normalizedContent: "Opłacić rachunek za energię elektryczną.",
            metadata: CognitiveMetadata.Neutral,
            createdAt: Now).Value;

        string taskPath = VaultAtomFormatter.ResolveRelativePath(taskAtom);
        string shortId = taskAtom.Id.ToString("N")[..8];

        Assert.Equal($"zadania/zaplata-rachunku-za-prad-{shortId}.md", taskPath);

        ThoughtAtom reflectionAtom = ThoughtAtom.Create(
            sourceDumpId: Guid.NewGuid(),
            kind: AtomKind.Reflection,
            title: "Żółć i gęślą jaźń",
            normalizedContent: "Krótka obserwacja z dnia.",
            metadata: CognitiveMetadata.Neutral,
            createdAt: Now).Value;

        string journalPath = VaultAtomFormatter.ResolveRelativePath(reflectionAtom);
        Assert.Equal("dziennik/2026-12-08.md", journalPath);

        string journalSection = VaultAtomFormatter.FormatJournalSection(reflectionAtom);
        Assert.Contains("## 12:00 UTC - Żółć i gęślą jaźń", journalSection, StringComparison.Ordinal);
    }
}
