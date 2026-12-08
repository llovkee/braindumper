namespace Braindumper.Infrastructure.Actions;

public sealed record ProcessRunRequest(
    string FileName,
    IReadOnlyList<string> Arguments,
    TimeSpan Timeout,
    string? WorkingDirectory = null,
    int MaxOutputChars = 8192);

public sealed record ProcessRunResult(
    bool Started,
    bool ExecutableNotFound,
    bool TimedOut,
    int? ExitCode,
    string StandardOutput,
    string StandardError);

public interface IProcessRunner
{
    Task<ProcessRunResult> RunAsync(ProcessRunRequest request, CancellationToken cancellationToken = default);
}
