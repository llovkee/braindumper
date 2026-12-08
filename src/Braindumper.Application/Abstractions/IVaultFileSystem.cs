using Braindumper.Domain.Common;

namespace Braindumper.Application.Abstractions;

public sealed record VaultNote(
    string RelativePath,
    string Content,
    string ContentHash,
    DateTimeOffset LastModifiedAt);

public sealed record VaultNoteSummary(
    string RelativePath,
    string Title,
    DateTimeOffset LastModifiedAt);

public interface IVaultFileSystem
{
    Task<Result<VaultNote>> ReadNoteAsync(string relativePath, CancellationToken cancellationToken = default);

    Task<Result<VaultNote>> WriteNoteAtomicAsync(
        string relativePath,
        string content,
        string? expectedExistingHash = null,
        CancellationToken cancellationToken = default);

    Task<Result<VaultNote>> AppendToNoteAtomicAsync(
        string relativePath,
        string sectionMarkdown,
        CancellationToken cancellationToken = default);

    Task<Result<IReadOnlyList<VaultNoteSummary>>> ListNotesAsync(
        string? relativeDirectory = null,
        CancellationToken cancellationToken = default);

    Task<Result<bool>> ExistsAsync(string relativePath, CancellationToken cancellationToken = default);

    Task<Result> WriteSystemRuleExportAsync(
        string ruleFileName,
        string markdownContent,
        CancellationToken cancellationToken = default);
}
