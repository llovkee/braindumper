namespace Server.Infrastructure;

public interface IVaultFileSystem
{
    string ListFiles(string relativeDirectory = "", bool includeSystem = false);
    string SearchText(string pattern);
    string ReadFile(string relativePath, int maxLines = 100);
    Task AppendToFileAsync(string relativePath, string content, CancellationToken ct = default);
    Task WriteFileAsync(string relativePath, string content, CancellationToken ct = default);
}