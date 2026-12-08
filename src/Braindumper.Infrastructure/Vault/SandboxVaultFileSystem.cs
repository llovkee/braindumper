using System.Collections.Concurrent;
using Braindumper.Application.Abstractions;
using Braindumper.Application.Options;
using Braindumper.Domain.Common;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Braindumper.Infrastructure.Vault;

public sealed class SandboxVaultFileSystem : IVaultFileSystem, IDisposable
{
    private readonly VaultPathGuard _pathGuard;
    private readonly VaultAtomicFileOperations _fileOps;
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _pathLocks = new(StringComparer.Ordinal);
    private bool _disposed;

    public SandboxVaultFileSystem(
        IOptions<VaultOptions> options,
        ILogger<SandboxVaultFileSystem>? logger = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        _pathGuard = new VaultPathGuard(options.Value);
        _fileOps = new VaultAtomicFileOperations(logger ?? NullLogger<SandboxVaultFileSystem>.Instance);
    }

    public static string ComputeContentHash(string content) =>
        VaultAtomicFileOperations.ComputeContentHash(content);

    public Result<string> ResolveSafePath(string relativePath) =>
        _pathGuard.ResolveSafePath(relativePath).Map(resolved => resolved.FullPath);

    public async Task<Result<VaultNote>> ReadNoteAsync(
        string relativePath,
        CancellationToken cancellationToken = default)
    {
        Result<ResolvedVaultPath> resolved = _pathGuard.ResolveSafePath(relativePath);
        if (resolved.IsFailure)
        {
            return Result<VaultNote>.Failure(resolved.Error);
        }

        SemaphoreSlim gate = GetPathLock(resolved.Value.FullPath);
        await gate.WaitAsync(cancellationToken);
        try
        {
            if (!File.Exists(resolved.Value.FullPath))
            {
                return Result<VaultNote>.Failure(
                    Error.NotFound("vault.note_not_found", $"Notatka '{resolved.Value.RelativePath}' nie istnieje."));
            }

            string content = await File.ReadAllTextAsync(
                resolved.Value.FullPath,
                VaultAtomicFileOperations.Utf8NoBom,
                cancellationToken);
            DateTimeOffset lastModified = new(File.GetLastWriteTimeUtc(resolved.Value.FullPath), TimeSpan.Zero);
            return Result<VaultNote>.Success(
                new VaultNote(resolved.Value.RelativePath, content, ComputeContentHash(content), lastModified));
        }
        finally
        {
            gate.Release();
        }
    }

    public async Task<Result<VaultNote>> WriteNoteAtomicAsync(
        string relativePath,
        string content,
        string? expectedExistingHash = null,
        CancellationToken cancellationToken = default)
    {
        if (content is null)
        {
            return Result<VaultNote>.Failure(
                Error.Validation("vault.null_content", "Treść notatki nie może być pusta (null)."));
        }

        Result<ResolvedVaultPath> resolved = _pathGuard.ResolveSafePath(relativePath);
        if (resolved.IsFailure)
        {
            return Result<VaultNote>.Failure(resolved.Error);
        }

        SemaphoreSlim gate = GetPathLock(resolved.Value.FullPath);
        await gate.WaitAsync(cancellationToken);
        try
        {
            Result conflictCheck = await VaultAtomicFileOperations.VerifyExpectedHashAsync(
                resolved.Value,
                expectedExistingHash,
                cancellationToken);
            if (conflictCheck.IsFailure)
            {
                return Result<VaultNote>.Failure(conflictCheck.Error);
            }

            return await _fileOps.WriteAtomicAsync(resolved.Value, content, cancellationToken);
        }
        finally
        {
            gate.Release();
        }
    }

    public async Task<Result<VaultNote>> AppendToNoteAtomicAsync(
        string relativePath,
        string sectionMarkdown,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(sectionMarkdown))
        {
            return Result<VaultNote>.Failure(
                Error.Validation("vault.empty_section", "Dopisywana sekcja Markdown nie może być pusta."));
        }

        Result<ResolvedVaultPath> resolved = _pathGuard.ResolveSafePath(relativePath);
        if (resolved.IsFailure)
        {
            return Result<VaultNote>.Failure(resolved.Error);
        }

        SemaphoreSlim gate = GetPathLock(resolved.Value.FullPath);
        await gate.WaitAsync(cancellationToken);
        try
        {
            string combined = await VaultAtomicFileOperations.BuildAppendedContentAsync(
                resolved.Value.FullPath,
                sectionMarkdown,
                cancellationToken);
            return await _fileOps.WriteAtomicAsync(resolved.Value, combined, cancellationToken);
        }
        finally
        {
            gate.Release();
        }
    }

    public async Task<Result<IReadOnlyList<VaultNoteSummary>>> ListNotesAsync(
        string? relativeDirectory = null,
        CancellationToken cancellationToken = default)
    {
        Result<ResolvedVaultPath> resolvedDir = _pathGuard.ResolveSafeDirectory(relativeDirectory);
        if (resolvedDir.IsFailure)
        {
            return Result<IReadOnlyList<VaultNoteSummary>>.Failure(resolvedDir.Error);
        }

        if (!Directory.Exists(resolvedDir.Value.FullPath))
        {
            return Result<IReadOnlyList<VaultNoteSummary>>.Success([]);
        }

        Result<ResolvedVaultPath> rootResult = _pathGuard.ResolveSafeDirectory(null);
        if (rootResult.IsFailure)
        {
            return Result<IReadOnlyList<VaultNoteSummary>>.Failure(rootResult.Error);
        }

        List<VaultNoteSummary> summaries = [];
        foreach (string filePath in Directory.EnumerateFiles(resolvedDir.Value.FullPath, "*.md", SearchOption.AllDirectories))
        {
            cancellationToken.ThrowIfCancellationRequested();
            string relative = Path.GetRelativePath(rootResult.Value.FullPath, filePath).Replace('\\', '/');
            if (VaultPathGuard.IsSystemPath(relative))
            {
                continue;
            }

            string title = await VaultAtomicFileOperations.ExtractTitleAsync(filePath, cancellationToken);
            DateTimeOffset lastModified = new(File.GetLastWriteTimeUtc(filePath), TimeSpan.Zero);
            summaries.Add(new VaultNoteSummary(relative, title, lastModified));
        }

        summaries.Sort(static (left, right) =>
            StringComparer.OrdinalIgnoreCase.Compare(left.RelativePath, right.RelativePath));

        return Result<IReadOnlyList<VaultNoteSummary>>.Success(summaries);
    }

    public Task<Result<bool>> ExistsAsync(string relativePath, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Result<ResolvedVaultPath> resolved = _pathGuard.ResolveSafePath(relativePath);
        return Task.FromResult(resolved.Map(path => File.Exists(path.FullPath)));
    }

    public async Task<Result> WriteSystemRuleExportAsync(
        string ruleFileName,
        string markdownContent,
        CancellationToken cancellationToken = default)
    {
        if (markdownContent is null)
        {
            return Result.Failure(
                Error.Validation("vault.null_content", "Treść eksportowanej reguły nie może być pusta (null)."));
        }

        Result<ResolvedVaultPath> resolved = _pathGuard.ResolveSystemRuleExportPath(ruleFileName);
        if (resolved.IsFailure)
        {
            return Result.Failure(resolved.Error);
        }

        SemaphoreSlim gate = GetPathLock(resolved.Value.FullPath);
        await gate.WaitAsync(cancellationToken);
        try
        {
            Result<VaultNote> writeResult = await _fileOps.WriteAtomicAsync(resolved.Value, markdownContent, cancellationToken);
            return writeResult.IsSuccess ? Result.Success() : Result.Failure(writeResult.Error);
        }
        finally
        {
            gate.Release();
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        foreach (SemaphoreSlim semaphore in _pathLocks.Values)
        {
            semaphore.Dispose();
        }

        _pathLocks.Clear();
    }

    private SemaphoreSlim GetPathLock(string canonicalFullPath)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        return _pathLocks.GetOrAdd(canonicalFullPath, static _ => new SemaphoreSlim(1, 1));
    }
}
