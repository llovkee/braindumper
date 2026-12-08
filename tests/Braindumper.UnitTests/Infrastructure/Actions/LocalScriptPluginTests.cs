using System.Text.Json;
using Braindumper.Application.Abstractions;
using Braindumper.Application.Options;
using Braindumper.Domain.Actions;
using Braindumper.Domain.Common;
using Braindumper.Infrastructure.Actions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Braindumper.UnitTests.Infrastructure.Actions;

public sealed class LocalScriptPluginTests : IDisposable
{
    private static readonly DateTimeOffset FixedNow = new(2026, 12, 8, 16, 30, 0, TimeSpan.Zero);
    private readonly string _tempVaultRoot;
    private readonly string _scriptsDir;

    public LocalScriptPluginTests()
    {
        _tempVaultRoot = Path.Combine(Path.GetTempPath(), $"braindumper-scripts-tests-{Guid.NewGuid():N}");
        _scriptsDir = Path.Combine(_tempVaultRoot, ".system", "scripts");
        Directory.CreateDirectory(_scriptsDir);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempVaultRoot))
        {
            Directory.Delete(_tempVaultRoot, recursive: true);
        }
    }

    [Fact]
    public async Task ExecuteAsync_ShouldBlockScriptNotDeclaredInManifest()
    {
        await WriteManifestAsync(new ScriptManifest(
        [
            new ScriptManifestEntry("hello", "hello.sh", Executable: "/bin/sh")
        ]));
        await File.WriteAllTextAsync(Path.Combine(_scriptsDir, "hello.sh"), "echo ok\n");

        LocalScriptPlugin plugin = CreatePlugin(timeoutSeconds: 5);
        ActionProposal proposal = CreateScriptProposal("{\"scriptName\":\"unlisted-script\"}");

        ActionValidationResult validation = await plugin.ValidateAsync(proposal);
        Result<ActionExecutionResult> execution = await plugin.ExecuteAsync(proposal);

        Assert.False(validation.IsValid);
        Assert.True(execution.IsFailure);
        Assert.Equal(ErrorType.Forbidden, execution.Error.Type);
        Assert.Equal("local_script.not_allowlisted", execution.Error.Code);
    }

    [Theory]
    [InlineData("../escape")]
    [InlineData("../../etc/passwd")]
    [InlineData("sub/script")]
    [InlineData("sub\\script")]
    public async Task ExecuteAsync_ShouldBlockPathTraversalInScriptName(string maliciousName)
    {
        await WriteManifestAsync(new ScriptManifest([]));

        LocalScriptPlugin plugin = CreatePlugin(timeoutSeconds: 5);
        string payload = JsonSerializer.Serialize(new { scriptName = maliciousName });
        ActionProposal proposal = CreateScriptProposal(payload);

        Result<ActionExecutionResult> execution = await plugin.ExecuteAsync(proposal);

        Assert.True(execution.IsFailure);
        Assert.Equal(ErrorType.Forbidden, execution.Error.Type);
        Assert.Equal("local_script.invalid_name", execution.Error.Code);
    }

    [Fact]
    public async Task ExecuteAsync_ShouldRunAllowlistedScriptWithoutShellAndValidateParameters()
    {
        await File.WriteAllTextAsync(
            Path.Combine(_scriptsDir, "greet.sh"),
            "printf 'flag=%s;val=%s' \"$1\" \"$2\"\n");

        await WriteManifestAsync(new ScriptManifest(
        [
            new ScriptManifestEntry(
                Name: "greet",
                ScriptPath: "greet.sh",
                Executable: "/bin/sh",
                AllowedParameters:
                [
                    new ScriptParameterSpec("target", Flag: "--target", Required: true, Pattern: "^[a-zA-Z0-9_-]{1,32}$", MaxLength: 32)
                ],
                TimeoutSeconds: 5)
        ]));

        LocalScriptPlugin plugin = CreatePlugin(timeoutSeconds: 5);

        ActionProposal invalidParamProposal = CreateScriptProposal(
            "{\"scriptName\":\"greet\",\"arguments\":{\"target\":\"foo;rm -rf /\"}}");
        Result<ActionExecutionResult> rejected = await plugin.ExecuteAsync(invalidParamProposal);
        Assert.True(rejected.IsFailure);
        Assert.Equal("local_script.parameter_pattern_mismatch", rejected.Error.Code);

        ActionProposal validProposal = CreateScriptProposal(
            "{\"scriptName\":\"greet\",\"arguments\":{\"target\":\"daily-note\"}}");
        Result<ActionExecutionResult> executed = await plugin.ExecuteAsync(validProposal);

        Assert.True(executed.IsSuccess);
        using JsonDocument outputDoc = JsonDocument.Parse(executed.Value.OutputJson!);
        Assert.Equal("flag=--target;val=daily-note", outputDoc.RootElement.GetProperty("stdout").GetString());
    }

    [Fact]
    public async Task ExecuteAsync_ShouldEnforceHardTimeoutAndKillSlowScript()
    {
        await File.WriteAllTextAsync(
            Path.Combine(_scriptsDir, "slow.sh"),
            "sleep 10\necho done\n");

        await WriteManifestAsync(new ScriptManifest(
        [
            new ScriptManifestEntry(
                Name: "slow-job",
                ScriptPath: "slow.sh",
                Executable: "/bin/sh",
                TimeoutSeconds: 1)
        ]));

        LocalScriptPlugin plugin = CreatePlugin(timeoutSeconds: 1);
        ActionProposal proposal = CreateScriptProposal("{\"scriptName\":\"slow-job\"}");

        Result<ActionExecutionResult> result = await plugin.ExecuteAsync(proposal);

        Assert.True(result.IsFailure);
        Assert.Equal(ErrorType.ExternalFailure, result.Error.Type);
        Assert.Equal("local_script.timeout", result.Error.Code);
    }

    private LocalScriptPlugin CreatePlugin(int timeoutSeconds)
    {
        ActionPluginsOptions pluginOptions = new();
        pluginOptions.LocalScripts.Enabled = true;
        pluginOptions.LocalScripts.TimeoutSeconds = timeoutSeconds;

        VaultOptions vaultOptions = new() { RootPath = _tempVaultRoot };

        return new LocalScriptPlugin(
            Options.Create(pluginOptions),
            Options.Create(vaultOptions),
            NullLogger<LocalScriptPlugin>.Instance);
    }

    private async Task WriteManifestAsync(ScriptManifest manifest)
    {
        string json = JsonSerializer.Serialize(manifest);
        await File.WriteAllTextAsync(Path.Combine(_scriptsDir, "manifest.json"), json);
    }

    private static ActionProposal CreateScriptProposal(string payloadJson) =>
        ActionProposal.Create(
            ActionType.RunLocalScript,
            AutonomyLevel.Auto,
            payloadJson,
            "Run local script",
            "User-approved script.",
            FixedNow).Value;
}
