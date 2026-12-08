using System.Text.Json;
using Braindumper.Application.Abstractions;
using Braindumper.Application.Options;
using Braindumper.Domain.Actions;
using Braindumper.Domain.Common;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Braindumper.Infrastructure.Actions;

public sealed class LocalScriptPlugin : IActionPlugin
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly LocalScriptPluginOptions _scriptOptions;
    private readonly VaultOptions _vaultOptions;
    private readonly IProcessRunner _processRunner;
    private readonly ILogger<LocalScriptPlugin> _logger;

    public LocalScriptPlugin(
        IOptions<ActionPluginsOptions> pluginOptions,
        IOptions<VaultOptions> vaultOptions,
        ILogger<LocalScriptPlugin> logger,
        IProcessRunner? processRunner = null)
    {
        ArgumentNullException.ThrowIfNull(pluginOptions);
        ArgumentNullException.ThrowIfNull(vaultOptions);
        ArgumentNullException.ThrowIfNull(logger);

        _scriptOptions = pluginOptions.Value.LocalScripts;
        _vaultOptions = vaultOptions.Value;
        _logger = logger;
        _processRunner = processRunner ?? new SafeProcessRunner();
    }

    public ActionType ActionType => ActionType.RunLocalScript;

    public AutonomyLevel DefaultAutonomy => AutonomyLevel.RequireApproval;

    public async Task<ActionValidationResult> ValidateAsync(
        ActionProposal proposal,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(proposal);

        Result<ValidatedScriptInvocation> resolved = await ResolveInvocationAsync(proposal, cancellationToken);
        return resolved.IsSuccess
            ? ActionValidationResult.Valid()
            : ActionValidationResult.Invalid(resolved.Error.Message);
    }

    public async Task<Result<ActionExecutionResult>> ExecuteAsync(
        ActionProposal proposal,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(proposal);

        Result<ValidatedScriptInvocation> resolved = await ResolveInvocationAsync(proposal, cancellationToken);
        if (resolved.IsFailure)
        {
            return Result<ActionExecutionResult>.Failure(resolved.Error);
        }

        ValidatedScriptInvocation invocation = resolved.Value;
        ProcessRunRequest request = new(
            FileName: invocation.FileName,
            Arguments: invocation.Arguments,
            Timeout: TimeSpan.FromSeconds(invocation.TimeoutSeconds),
            WorkingDirectory: invocation.WorkingDirectory);

        ProcessRunResult runResult = await _processRunner.RunAsync(request, cancellationToken);
        if (runResult.TimedOut)
        {
            ActionsLog.LocalScriptTimedOut(_logger, invocation.ScriptName, invocation.TimeoutSeconds);
            return Result<ActionExecutionResult>.Failure(Error.ExternalFailure(
                "local_script.timeout",
                $"Skrypt '{invocation.ScriptName}' przekroczył limit czasu {invocation.TimeoutSeconds}s."));
        }

        if (!runResult.Started)
        {
            return Result<ActionExecutionResult>.Failure(Error.ExternalFailure(
                "local_script.start_failed",
                $"Nie udało się uruchomić skryptu '{invocation.ScriptName}': {runResult.StandardError}"));
        }

        if (runResult.ExitCode != 0)
        {
            return Result<ActionExecutionResult>.Failure(Error.ExternalFailure(
                "local_script.nonzero_exit",
                $"Skrypt '{invocation.ScriptName}' zakończył się kodem {runResult.ExitCode}: {runResult.StandardError}"));
        }

        string outputJson = JsonSerializer.Serialize(new
        {
            scriptName = invocation.ScriptName,
            exitCode = runResult.ExitCode,
            stdout = runResult.StandardOutput,
            stderr = runResult.StandardError
        });

        return Result<ActionExecutionResult>.Success(new ActionExecutionResult(
            true,
            $"Wykonano skrypt '{invocation.ScriptName}'.",
            outputJson));
    }

    private async Task<Result<ValidatedScriptInvocation>> ResolveInvocationAsync(
        ActionProposal proposal,
        CancellationToken cancellationToken)
    {
        if (!_scriptOptions.Enabled)
        {
            return Result<ValidatedScriptInvocation>.Failure(
                Error.Forbidden("local_script.disabled", "Wtyczka lokalnych skryptów jest wyłączona w konfiguracji."));
        }

        if (proposal.ActionType != ActionType.RunLocalScript)
        {
            return Result<ValidatedScriptInvocation>.Failure(
                Error.Validation("local_script.wrong_action_type", $"Oczekiwano RunLocalScript, otrzymano {proposal.ActionType}."));
        }

        Result<LocalScriptActionPayload> payloadResult = ParsePayload(proposal.PayloadJson);
        if (payloadResult.IsFailure)
        {
            return Result<ValidatedScriptInvocation>.Failure(payloadResult.Error);
        }

        Result<string> nameResult = ScriptManifestValidator.ValidateScriptName(payloadResult.Value.ScriptName);
        if (nameResult.IsFailure)
        {
            return Result<ValidatedScriptInvocation>.Failure(nameResult.Error);
        }

        Result<(ScriptManifestEntry Entry, string ScriptsDir)> manifestLookup = await FindAllowlistedEntryAsync(
            nameResult.Value,
            cancellationToken);
        if (manifestLookup.IsFailure)
        {
            return Result<ValidatedScriptInvocation>.Failure(manifestLookup.Error);
        }

        return BuildInvocation(manifestLookup.Value.Entry, manifestLookup.Value.ScriptsDir, payloadResult.Value.Arguments);
    }

    private async Task<Result<(ScriptManifestEntry Entry, string ScriptsDir)>> FindAllowlistedEntryAsync(
        string scriptName,
        CancellationToken cancellationToken)
    {
        Result<string> manifestPathResult = ScriptManifestValidator.ResolveSafeVaultPath(
            _vaultOptions.RootPath,
            _scriptOptions.ManifestRelativePath,
            "local_script.manifest_path_traversal");
        if (manifestPathResult.IsFailure)
        {
            return Result<(ScriptManifestEntry, string)>.Failure(manifestPathResult.Error);
        }

        Result<ScriptManifest> manifestResult = await ScriptManifestValidator.LoadManifestAsync(
            manifestPathResult.Value,
            cancellationToken);
        if (manifestResult.IsFailure)
        {
            return Result<(ScriptManifestEntry, string)>.Failure(manifestResult.Error);
        }

        ScriptManifestEntry? entry = manifestResult.Value.Scripts.FirstOrDefault(
            s => string.Equals(s.Name, scriptName, StringComparison.Ordinal));
        if (entry is null)
        {
            return Result<(ScriptManifestEntry, string)>.Failure(
                Error.Forbidden("local_script.not_allowlisted", $"Skrypt '{scriptName}' nie znajduje się w pliku manifest.json."));
        }

        string scriptsDirectory = Path.GetDirectoryName(manifestPathResult.Value)!;
        return Result<(ScriptManifestEntry, string)>.Success((entry, scriptsDirectory));
    }

    private Result<ValidatedScriptInvocation> BuildInvocation(
        ScriptManifestEntry entry,
        string scriptsDirectory,
        Dictionary<string, string>? providedArguments)
    {
        string resolvedScriptPath = Path.GetFullPath(Path.Combine(scriptsDirectory, entry.ScriptPath));
        if (!ScriptManifestValidator.IsWithinDirectory(resolvedScriptPath, scriptsDirectory))
        {
            return Result<ValidatedScriptInvocation>.Failure(
                Error.Forbidden("local_script.path_traversal", $"Ścieżka skryptu '{entry.Name}' wychodzi poza katalog skryptów."));
        }

        if (!File.Exists(resolvedScriptPath))
        {
            return Result<ValidatedScriptInvocation>.Failure(
                Error.NotFound("local_script.file_missing", $"Plik skryptu '{entry.Name}' nie istnieje."));
        }

        Result<IReadOnlyList<string>> argsResult = ScriptManifestValidator.BuildValidatedArguments(
            entry,
            resolvedScriptPath,
            providedArguments);
        if (argsResult.IsFailure)
        {
            return Result<ValidatedScriptInvocation>.Failure(argsResult.Error);
        }

        string executable = string.IsNullOrWhiteSpace(entry.Executable) ? resolvedScriptPath : entry.Executable.Trim();
        int maxTimeout = Math.Clamp(_scriptOptions.TimeoutSeconds, 1, 300);
        int effectiveTimeout = entry.TimeoutSeconds.HasValue
            ? Math.Clamp(entry.TimeoutSeconds.Value, 1, maxTimeout)
            : maxTimeout;

        return Result<ValidatedScriptInvocation>.Success(new ValidatedScriptInvocation(
            entry.Name,
            executable,
            argsResult.Value,
            scriptsDirectory,
            effectiveTimeout));
    }

    private static Result<LocalScriptActionPayload> ParsePayload(string payloadJson)
    {
        try
        {
            LocalScriptActionPayload? payload = JsonSerializer.Deserialize<LocalScriptActionPayload>(payloadJson, JsonOptions);
            if (payload is null)
            {
                return Result<LocalScriptActionPayload>.Failure(
                    Error.Validation("local_script.empty_payload", "Ładunek lokalnego skryptu nie może być pusty."));
            }

            return Result<LocalScriptActionPayload>.Success(payload);
        }
        catch (JsonException ex)
        {
            return Result<LocalScriptActionPayload>.Failure(
                Error.Validation("local_script.invalid_json", $"Nieprawidłowy JSON ładunku skryptu: {ex.Message}"));
        }
    }
}
