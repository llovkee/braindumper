using Braindumper.Domain.Common;

namespace Braindumper.Domain.Thoughts;

public sealed record VaultLocation
{
    private VaultLocation(string relativePath, string? anchorId, string? contentHash)
    {
        RelativePath = relativePath;
        AnchorId = anchorId;
        ContentHash = contentHash;
    }

    public string RelativePath { get; }

    public string? AnchorId { get; }

    public string? ContentHash { get; }

    public static Result<VaultLocation> Create(
        string relativePath,
        string? anchorId = null,
        string? contentHash = null)
    {
        if (string.IsNullOrWhiteSpace(relativePath))
        {
            return Result<VaultLocation>.Failure(
                Error.Validation("vault_location.empty_path", "Względna ścieżka w Vault nie może być pusta."));
        }

        string normalized = relativePath.Trim().Replace('\\', '/');
        if (normalized.StartsWith('/') || normalized.Contains('\0', StringComparison.Ordinal))
        {
            return Result<VaultLocation>.Failure(
                Error.Validation("vault_location.invalid_path", "Ścieżka w Vault musi być względna i nie może zaczynać się od '/'."));
        }

        string[] segments = normalized.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length == 0 || segments.Any(segment => segment is "." or ".."))
        {
            return Result<VaultLocation>.Failure(
                Error.Validation("vault_location.traversal_forbidden", "Ścieżka w Vault nie może zawierać segmentów '.' ani '..'."));
        }

        string cleanPath = string.Join('/', segments);
        string? cleanAnchor = string.IsNullOrWhiteSpace(anchorId) ? null : anchorId.Trim();
        string? cleanHash = string.IsNullOrWhiteSpace(contentHash) ? null : contentHash.Trim();

        return Result<VaultLocation>.Success(new VaultLocation(cleanPath, cleanAnchor, cleanHash));
    }
}
