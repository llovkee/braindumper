using Braindumper.Application.Options;
using Braindumper.Domain.Common;

namespace Braindumper.Infrastructure.Vault;

internal sealed record ResolvedVaultPath(string RelativePath, string FullPath);

internal sealed class VaultPathGuard
{
    private const string SystemDirectoryName = ".system";
    private static readonly StringComparison PathComparison =
        OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    private readonly string _rootPath;
    private readonly string _rulesSubdirectory;

    public VaultPathGuard(VaultOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        _rootPath = string.IsNullOrWhiteSpace(options.RootPath)
            ? string.Empty
            : Path.GetFullPath(options.RootPath.Trim());
        _rulesSubdirectory = string.IsNullOrWhiteSpace(options.RulesSubdirectory)
            ? ".system/rules"
            : options.RulesSubdirectory.Trim();
    }

    public Result<ResolvedVaultPath> ResolveSafePath(string relativePath) =>
        ResolveInternal(relativePath, allowSystemDirectory: false);

    public Result<ResolvedVaultPath> ResolveSafeDirectory(string? relativeDirectory)
    {
        if (string.IsNullOrEmpty(_rootPath))
        {
            return Result<ResolvedVaultPath>.Failure(
                Error.Validation("vault.root_not_configured", "Ścieżka główna Vault (RootPath) musi być skonfigurowana."));
        }

        if (string.IsNullOrWhiteSpace(relativeDirectory))
        {
            return Result<ResolvedVaultPath>.Success(new ResolvedVaultPath(string.Empty, _rootPath));
        }

        return ResolveInternal(relativeDirectory, allowSystemDirectory: false);
    }

    public Result<ResolvedVaultPath> ResolveSystemRuleExportPath(string ruleFileName)
    {
        if (string.IsNullOrWhiteSpace(ruleFileName))
        {
            return Result<ResolvedVaultPath>.Failure(
                Error.Validation("vault.empty_rule_filename", "Nazwa pliku eksportu reguły nie może być pusta."));
        }

        string trimmed = ruleFileName.Trim();
        if (trimmed.Contains('/', StringComparison.Ordinal)
            || trimmed.Contains('\\', StringComparison.Ordinal)
            || trimmed.Contains('\0', StringComparison.Ordinal)
            || trimmed.Contains("..", StringComparison.Ordinal)
            || trimmed.Contains(':', StringComparison.Ordinal)
            || !trimmed.EndsWith(".md", StringComparison.OrdinalIgnoreCase))
        {
            return Result<ResolvedVaultPath>.Failure(
                Error.Forbidden("vault.invalid_rule_filename", "Nazwa pliku reguły musi być prostą nazwą '.md' bez separatorów ścieżki."));
        }

        string combinedRelative = $"{_rulesSubdirectory.TrimEnd('/', '\\')}/{trimmed}";
        Result<ResolvedVaultPath> resolved = ResolveInternal(combinedRelative, allowSystemDirectory: true);
        if (resolved.IsFailure)
        {
            return resolved;
        }

        if (!IsInsideDirectory(resolved.Value.RelativePath, _rulesSubdirectory))
        {
            return Result<ResolvedVaultPath>.Failure(
                Error.Forbidden("vault.rule_export_outside_rules_dir", "Plik eksportu reguły musi pozostać w katalogu reguł."));
        }

        return resolved;
    }

    public static bool IsSystemPath(string relativePath)
    {
        string normalized = relativePath.Replace('\\', '/').TrimStart('/');
        string firstSegment = normalized.Split('/', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? string.Empty;
        return string.Equals(firstSegment, SystemDirectoryName, StringComparison.OrdinalIgnoreCase);
    }

    private Result<ResolvedVaultPath> ResolveInternal(string relativePath, bool allowSystemDirectory)
    {
        if (string.IsNullOrEmpty(_rootPath))
        {
            return Result<ResolvedVaultPath>.Failure(
                Error.Validation("vault.root_not_configured", "Ścieżka główna Vault (RootPath) musi być skonfigurowana."));
        }

        Result<string> normalizedResult = NormalizeAndValidateRelativeSegments(relativePath);
        if (normalizedResult.IsFailure)
        {
            return Result<ResolvedVaultPath>.Failure(normalizedResult.Error);
        }

        string cleanRelative = normalizedResult.Value;
        if (!allowSystemDirectory && IsSystemPath(cleanRelative))
        {
            return Result<ResolvedVaultPath>.Failure(
                Error.Forbidden("vault.system_path_forbidden", "Dostęp do katalogu '.system/' jest zastrzeżony dla operacji systemowych."));
        }

        string candidateFullPath = Path.GetFullPath(Path.Combine(_rootPath, cleanRelative));
        if (!IsStrictlyInsideRoot(candidateFullPath))
        {
            return Result<ResolvedVaultPath>.Failure(
                Error.Forbidden("vault.path_traversal", "Ścieżka wychodzi poza katalog główny Vault."));
        }

        Result symlinkCheck = VerifyNoEscapingSymlink(candidateFullPath);
        if (symlinkCheck.IsFailure)
        {
            return Result<ResolvedVaultPath>.Failure(symlinkCheck.Error);
        }

        return Result<ResolvedVaultPath>.Success(new ResolvedVaultPath(cleanRelative, candidateFullPath));
    }

    private static Result<string> NormalizeAndValidateRelativeSegments(string relativePath)
    {
        if (string.IsNullOrWhiteSpace(relativePath))
        {
            return Result<string>.Failure(
                Error.Validation("vault.empty_path", "Względna ścieżka w Vault nie może być pusta."));
        }

        string trimmed = relativePath.Trim();
        if (trimmed.Contains('\0', StringComparison.Ordinal)
            || trimmed.StartsWith('/')
            || trimmed.StartsWith('\\')
            || trimmed.StartsWith('~')
            || trimmed.Contains(':', StringComparison.Ordinal)
            || Path.IsPathRooted(trimmed))
        {
            return Result<string>.Failure(
                Error.Forbidden("vault.path_traversal", "Ścieżka w Vault musi być względna i bez odniesień do katalogu głównego lub dysku."));
        }

        string[] segments = trimmed.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length == 0 || segments.Any(segment => segment is "." or ".."))
        {
            return Result<string>.Failure(
                Error.Forbidden("vault.path_traversal", "Ścieżka w Vault nie może zawierać segmentów '.' ani '..'."));
        }

        return Result<string>.Success(string.Join('/', segments));
    }

    private bool IsStrictlyInsideRoot(string fullPath)
    {
        string rootWithSeparator = _rootPath.EndsWith(Path.DirectorySeparatorChar)
            ? _rootPath
            : _rootPath + Path.DirectorySeparatorChar;

        return fullPath.StartsWith(rootWithSeparator, PathComparison);
    }

    private Result VerifyNoEscapingSymlink(string candidateFullPath)
    {
        string? current = candidateFullPath;
        while (!string.IsNullOrEmpty(current) && current.Length > _rootPath.Length)
        {
            FileSystemInfo? info = Directory.Exists(current)
                ? new DirectoryInfo(current)
                : File.Exists(current)
                    ? new FileInfo(current)
                    : null;

            if (info?.LinkTarget is not null)
            {
                FileSystemInfo? finalTarget = info.ResolveLinkTarget(returnFinalTarget: true);
                if (finalTarget is null || !IsStrictlyInsideRoot(Path.GetFullPath(finalTarget.FullName)))
                {
                    return Result.Failure(
                        Error.Forbidden("vault.symlink_escape", "Dowiązania symboliczne wskazujące poza katalog główny Vault są zabronione."));
                }
            }

            current = Path.GetDirectoryName(current);
        }

        return Result.Success();
    }

    private static bool IsInsideDirectory(string normalizedRelativePath, string configuredDirectory)
    {
        string cleanDir = string.Join(
            '/',
            configuredDirectory.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries));
        return normalizedRelativePath.StartsWith($"{cleanDir}/", StringComparison.OrdinalIgnoreCase);
    }
}
