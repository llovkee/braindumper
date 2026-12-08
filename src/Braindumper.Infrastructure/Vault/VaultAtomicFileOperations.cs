using System.Security.Cryptography;
using System.Text;
using Braindumper.Application.Abstractions;
using Braindumper.Domain.Common;
using Microsoft.Extensions.Logging;

namespace Braindumper.Infrastructure.Vault;

internal sealed class VaultAtomicFileOperations
{
    internal static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    private static readonly Action<ILogger, string, Exception?> LogTempCleanupFailed =
        LoggerMessage.Define<string>(
            LogLevel.Warning,
            new EventId(2001, nameof(SandboxVaultFileSystem)),
            "Failed to delete temporary vault file '{TempPath}' after write error.");

    private readonly ILogger _logger;

    public VaultAtomicFileOperations(ILogger logger)
    {
        _logger = logger;
    }

    public static string ComputeContentHash(string content)
    {
        ArgumentNullException.ThrowIfNull(content);
        byte[] hash = SHA256.HashData(Utf8NoBom.GetBytes(content));
        return Convert.ToHexStringLower(hash);
    }

    public static async Task<Result> VerifyExpectedHashAsync(
        ResolvedVaultPath target,
        string? expectedExistingHash,
        CancellationToken cancellationToken)
    {
        if (expectedExistingHash is null)
        {
            return Result.Success();
        }

        if (!File.Exists(target.FullPath))
        {
            return Result.Failure(
                Error.Conflict("vault.hash_mismatch", $"Nie znaleziono oczekiwanej notatki '{target.RelativePath}'."));
        }

        string existingContent = await File.ReadAllTextAsync(target.FullPath, Utf8NoBom, cancellationToken);
        string actualHash = ComputeContentHash(existingContent);

        if (!string.Equals(actualHash, expectedExistingHash.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            return Result.Failure(
                Error.Conflict(
                    "vault.hash_mismatch",
                    $"Notatka '{target.RelativePath}' została zmodyfikowana zewnętrznie (niezgodność SHA-256)."));
        }

        return Result.Success();
    }

    public async Task<Result<VaultNote>> WriteAtomicAsync(
        ResolvedVaultPath target,
        string content,
        CancellationToken cancellationToken)
    {
        string? directory = Path.GetDirectoryName(target.FullPath);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        string tempPath = $"{target.FullPath}.{Guid.NewGuid():N}.tmp";
        try
        {
            await File.WriteAllTextAsync(tempPath, content, Utf8NoBom, cancellationToken);
            File.Move(tempPath, target.FullPath, overwrite: true);

            DateTimeOffset lastModified = new(File.GetLastWriteTimeUtc(target.FullPath), TimeSpan.Zero);
            return Result<VaultNote>.Success(
                new VaultNote(target.RelativePath, content, ComputeContentHash(content), lastModified));
        }
        catch (OperationCanceledException)
        {
            TryDeleteTempFile(tempPath);
            throw;
        }
        catch (IOException ex)
        {
            TryDeleteTempFile(tempPath);
            return Result<VaultNote>.Failure(
                Error.Unexpected("vault.io_error", $"Błąd zapisu atomowego dla '{target.RelativePath}': {ex.Message}"));
        }
    }

    public static async Task<string> BuildAppendedContentAsync(
        string fullPath,
        string sectionMarkdown,
        CancellationToken cancellationToken)
    {
        if (!File.Exists(fullPath))
        {
            return sectionMarkdown;
        }

        string existing = await File.ReadAllTextAsync(fullPath, Utf8NoBom, cancellationToken);
        if (string.IsNullOrWhiteSpace(existing))
        {
            return sectionMarkdown;
        }

        string separator = existing.EndsWith("\n\n", StringComparison.Ordinal)
            ? string.Empty
            : existing.EndsWith('\n')
                ? "\n"
                : "\n\n";

        return $"{existing}{separator}{sectionMarkdown}";
    }

    public static async Task<string> ExtractTitleAsync(string filePath, CancellationToken cancellationToken)
    {
        await foreach (string line in File.ReadLinesAsync(filePath, Utf8NoBom, cancellationToken))
        {
            string trimmed = line.Trim();
            if (trimmed.StartsWith("# ", StringComparison.Ordinal))
            {
                return trimmed[2..].Trim();
            }
        }

        return Path.GetFileNameWithoutExtension(filePath);
    }

    private void TryDeleteTempFile(string tempPath)
    {
        try
        {
            if (File.Exists(tempPath))
            {
                File.Delete(tempPath);
            }
        }
        catch (IOException ex)
        {
            LogTempCleanupFailed(_logger, tempPath, ex);
        }
    }
}
