using System.Text.Json;
using System.Text.RegularExpressions;
using Braindumper.Domain.Common;

namespace Braindumper.Infrastructure.Actions;

public sealed record ScriptManifest(IReadOnlyList<ScriptManifestEntry> Scripts);

public sealed record ScriptManifestEntry(
    string Name,
    string ScriptPath,
    string? Executable = null,
    string? Description = null,
    IReadOnlyList<ScriptParameterSpec>? AllowedParameters = null,
    int? TimeoutSeconds = null);

public sealed record ScriptParameterSpec(
    string Name,
    string? Flag = null,
    bool Required = false,
    string? Pattern = null,
    int MaxLength = 256);

internal sealed record LocalScriptActionPayload(
    string ScriptName,
    Dictionary<string, string>? Arguments = null);

internal sealed record ValidatedScriptInvocation(
    string ScriptName,
    string FileName,
    IReadOnlyList<string> Arguments,
    string WorkingDirectory,
    int TimeoutSeconds);

internal static partial class ScriptManifestValidator
{
    private static readonly TimeSpan RegexTimeout = TimeSpan.FromMilliseconds(200);

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public static Result<string> ResolveSafeVaultPath(string vaultRootPath, string relativePath, string errorCode)
    {
        if (string.IsNullOrWhiteSpace(vaultRootPath))
        {
            return Result<string>.Failure(
                Error.Validation("local_script.vault_root_missing", "Ścieżka główna Vault (RootPath) musi być skonfigurowana."));
        }

        string vaultRoot = Path.GetFullPath(vaultRootPath);
        string resolved = Path.GetFullPath(Path.Combine(vaultRoot, relativePath));
        if (!IsWithinDirectory(resolved, vaultRoot))
        {
            return Result<string>.Failure(
                Error.Forbidden(errorCode, "Ścieżka skryptu lub manifestu wychodzi poza dozwolony katalog główny."));
        }

        return Result<string>.Success(resolved);
    }

    public static async Task<Result<ScriptManifest>> LoadManifestAsync(
        string manifestFullPath,
        CancellationToken cancellationToken)
    {
        if (!File.Exists(manifestFullPath))
        {
            return Result<ScriptManifest>.Failure(
                Error.NotFound("local_script.manifest_missing", $"Nie znaleziono manifestu skryptów w '{manifestFullPath}'."));
        }

        try
        {
            string json = await File.ReadAllTextAsync(manifestFullPath, cancellationToken);
            ScriptManifest? manifest = JsonSerializer.Deserialize<ScriptManifest>(json, JsonOptions);
            if (manifest is null || manifest.Scripts is null)
            {
                return Result<ScriptManifest>.Failure(
                    Error.Validation("local_script.manifest_invalid", "Manifest skryptów musi zawierać tablicę scripts."));
            }

            return Result<ScriptManifest>.Success(manifest);
        }
        catch (JsonException ex)
        {
            return Result<ScriptManifest>.Failure(
                Error.Validation("local_script.manifest_invalid_json", $"Manifest skryptów zawiera nieprawidłowy JSON: {ex.Message}"));
        }
    }

    public static Result<string> ValidateScriptName(string? rawName)
    {
        if (string.IsNullOrWhiteSpace(rawName))
        {
            return Result<string>.Failure(
                Error.Validation("local_script.missing_name", "Nazwa skryptu (ScriptName) jest wymagana."));
        }

        string trimmed = rawName.Trim();
        if (trimmed.Contains("..", StringComparison.Ordinal)
            || trimmed.Contains('/', StringComparison.Ordinal)
            || trimmed.Contains('\\', StringComparison.Ordinal)
            || trimmed.Contains(':', StringComparison.Ordinal)
            || trimmed.Contains('\0', StringComparison.Ordinal)
            || !SafeScriptNameRegex().IsMatch(trimmed))
        {
            return Result<string>.Failure(
                Error.Forbidden("local_script.invalid_name", $"Nazwa skryptu '{trimmed}' jest nieprawidłowa lub zawiera niedozwolone znaki."));
        }

        return Result<string>.Success(trimmed);
    }

    public static Result<IReadOnlyList<string>> BuildValidatedArguments(
        ScriptManifestEntry entry,
        string resolvedScriptPath,
        Dictionary<string, string>? providedArguments)
    {
        Dictionary<string, ScriptParameterSpec> allowedMap = BuildAllowedParameterMap(entry.AllowedParameters);
        Dictionary<string, string> input = providedArguments is null
            ? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            : new Dictionary<string, string>(providedArguments, StringComparer.OrdinalIgnoreCase);

        foreach (string providedKey in input.Keys)
        {
            if (!allowedMap.ContainsKey(providedKey))
            {
                return Result<IReadOnlyList<string>>.Failure(
                    Error.Forbidden("local_script.disallowed_parameter", $"Parametr '{providedKey}' nie jest dozwolony dla skryptu '{entry.Name}'."));
            }
        }

        List<string> args = [];
        if (!string.IsNullOrWhiteSpace(entry.Executable))
        {
            args.Add(resolvedScriptPath);
        }

        foreach (ScriptParameterSpec spec in entry.AllowedParameters ?? [])
        {
            Result appendResult = AppendValidatedParameter(args, spec, input);
            if (appendResult.IsFailure)
            {
                return Result<IReadOnlyList<string>>.Failure(appendResult.Error);
            }
        }

        return Result<IReadOnlyList<string>>.Success(args);
    }

    public static bool IsWithinDirectory(string candidatePath, string rootDirectory)
    {
        string normalizedRoot = rootDirectory.EndsWith(Path.DirectorySeparatorChar)
            ? rootDirectory
            : rootDirectory + Path.DirectorySeparatorChar;

        return candidatePath.StartsWith(normalizedRoot, StringComparison.Ordinal);
    }

    private static Dictionary<string, ScriptParameterSpec> BuildAllowedParameterMap(
        IReadOnlyList<ScriptParameterSpec>? specs)
    {
        Dictionary<string, ScriptParameterSpec> map = new(StringComparer.OrdinalIgnoreCase);
        if (specs is null)
        {
            return map;
        }

        foreach (ScriptParameterSpec spec in specs)
        {
            if (!string.IsNullOrWhiteSpace(spec.Name))
            {
                map[spec.Name.Trim()] = spec;
            }
        }

        return map;
    }

    private static Result AppendValidatedParameter(
        List<string> args,
        ScriptParameterSpec spec,
        Dictionary<string, string> input)
    {
        if (!input.TryGetValue(spec.Name, out string? rawValue))
        {
            if (spec.Required)
            {
                return Result.Failure(
                    Error.Validation("local_script.missing_parameter", $"Brak wymaganego parametru '{spec.Name}'."));
            }

            return Result.Success();
        }

        string value = rawValue ?? string.Empty;
        if (value.Contains('\0', StringComparison.Ordinal)
            || value.Contains('\r', StringComparison.Ordinal)
            || value.Contains('\n', StringComparison.Ordinal))
        {
            return Result.Failure(
                Error.Forbidden("local_script.unsafe_parameter_value", $"Parametr '{spec.Name}' zawiera niedozwolone znaki sterujące."));
        }

        int maxLength = spec.MaxLength > 0 ? spec.MaxLength : 256;
        if (value.Length > maxLength)
        {
            return Result.Failure(
                Error.Validation("local_script.parameter_too_long", $"Parametr '{spec.Name}' przekracza maksymalną długość {maxLength}."));
        }

        if (!string.IsNullOrWhiteSpace(spec.Pattern)
            && !Regex.IsMatch(value, spec.Pattern, RegexOptions.CultureInvariant, RegexTimeout))
        {
            return Result.Failure(
                Error.Validation("local_script.parameter_pattern_mismatch", $"Parametr '{spec.Name}' nie pasuje do dozwolonego wzorca."));
        }

        if (!string.IsNullOrWhiteSpace(spec.Flag))
        {
            args.Add(spec.Flag.Trim());
        }

        args.Add(value);
        return Result.Success();
    }

    [GeneratedRegex("^[a-zA-Z0-9][a-zA-Z0-9._-]{0,63}$", RegexOptions.CultureInvariant)]
    private static partial Regex SafeScriptNameRegex();
}
