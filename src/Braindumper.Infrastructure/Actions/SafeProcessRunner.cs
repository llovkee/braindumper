using System.ComponentModel;
using System.Diagnostics;
using System.Text;

namespace Braindumper.Infrastructure.Actions;

public sealed class SafeProcessRunner : IProcessRunner
{
    public async Task<ProcessRunResult> RunAsync(ProcessRunRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.FileName);

        ProcessStartInfo startInfo = BuildStartInfo(request);
        using Process process = new() { StartInfo = startInfo };

        if (!TryStartProcess(process, out bool notFound, out string? startError))
        {
            return new ProcessRunResult(
                Started: false,
                ExecutableNotFound: notFound,
                TimedOut: false,
                ExitCode: null,
                StandardOutput: string.Empty,
                StandardError: startError ?? string.Empty);
        }

        using CancellationTokenSource timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(request.Timeout);

        Task<string> stdoutTask = ReadBoundedAsync(process.StandardOutput, request.MaxOutputChars, timeoutCts.Token);
        Task<string> stderrTask = ReadBoundedAsync(process.StandardError, request.MaxOutputChars, timeoutCts.Token);

        bool timedOut = false;
        try
        {
            await process.WaitForExitAsync(timeoutCts.Token);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            TryKillProcessTree(process);
            throw;
        }
        catch (OperationCanceledException)
        {
            timedOut = true;
            TryKillProcessTree(process);
        }

        string stdout = await CollectOutputSafeAsync(stdoutTask);
        string stderr = await CollectOutputSafeAsync(stderrTask);
        int? exitCode = timedOut ? null : process.ExitCode;

        return new ProcessRunResult(
            Started: true,
            ExecutableNotFound: false,
            TimedOut: timedOut,
            ExitCode: exitCode,
            StandardOutput: stdout,
            StandardError: stderr);
    }

    private static ProcessStartInfo BuildStartInfo(ProcessRunRequest request)
    {
        ProcessStartInfo startInfo = new()
        {
            FileName = request.FileName,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };

        if (!string.IsNullOrWhiteSpace(request.WorkingDirectory))
        {
            startInfo.WorkingDirectory = request.WorkingDirectory;
        }

        foreach (string argument in request.Arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        return startInfo;
    }

    private static bool TryStartProcess(Process process, out bool notFound, out string? errorMessage)
    {
        try
        {
            bool started = process.Start();
            notFound = false;
            errorMessage = started ? null : "Process failed to start.";
            return started;
        }
        catch (Win32Exception ex)
        {
            // NativeErrorCode 2 (ENOENT / ERROR_FILE_NOT_FOUND) indicates missing binary.
            notFound = ex.NativeErrorCode == 2;
            errorMessage = ex.Message;
            return false;
        }
        catch (FileNotFoundException ex)
        {
            notFound = true;
            errorMessage = ex.Message;
            return false;
        }
    }

    private static async Task<string> ReadBoundedAsync(
        StreamReader reader,
        int maxChars,
        CancellationToken cancellationToken)
    {
        int limit = Math.Max(256, maxChars);
        StringBuilder builder = new();
        char[] buffer = new char[512];

        while (builder.Length < limit)
        {
            int toRead = Math.Min(buffer.Length, limit - builder.Length);
            int read = await reader.ReadAsync(buffer.AsMemory(0, toRead), cancellationToken);
            if (read == 0)
            {
                break;
            }

            builder.Append(buffer, 0, read);
        }

        return builder.ToString().Trim();
    }

    private static async Task<string> CollectOutputSafeAsync(Task<string> outputTask)
    {
        try
        {
            return await outputTask;
        }
        catch (OperationCanceledException)
        {
            return string.Empty;
        }
        catch (IOException)
        {
            return string.Empty;
        }
    }

    private static void TryKillProcessTree(Process process)
    {
        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }
        catch (InvalidOperationException)
        {
            // Process already exited between HasExited check and Kill.
        }
        catch (Win32Exception)
        {
            // Process terminated or cannot be killed further.
        }
    }
}
