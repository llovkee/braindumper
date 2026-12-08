using System.Text.Json;
using Braindumper.Application.Abstractions;
using Braindumper.Application.Options;
using Braindumper.Domain.Actions;
using Braindumper.Domain.Common;
using Braindumper.Infrastructure.Actions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace Braindumper.UnitTests.Infrastructure.Actions;

public sealed class OsNotificationAndRegistryTests
{
    private static readonly DateTimeOffset FixedNow = new(2026, 12, 8, 17, 0, 0, TimeSpan.Zero);
    private static readonly string[] ExpectedNotifySendArgs =
        ["--app-name", "Braindumper", "--urgency", "low", "--", "Gentle reminder", "Take a 2-minute stretch"];

    [Fact]
    public async Task OsNotificationPlugin_ShouldFallbackCleanlyWhenNotifySendIsMissingAndDispatchWebPush()
    {
        IProcessRunner processRunner = Substitute.For<IProcessRunner>();
        processRunner
            .RunAsync(Arg.Any<ProcessRunRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new ProcessRunResult(
                Started: false,
                ExecutableNotFound: true,
                TimedOut: false,
                ExitCode: null,
                StandardOutput: string.Empty,
                StandardError: "No such file or directory")));

        IWebPushDispatcher webPush = Substitute.For<IWebPushDispatcher>();
        webPush
            .DispatchAsync(Arg.Any<WebPushNotification>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new WebPushDispatchSummary(true, 1, 1, 0)));

        OsNotificationPlugin plugin = new(
            Options.Create(new ActionPluginsOptions { EnableOsNotifications = true }),
            webPush,
            NullLogger<OsNotificationPlugin>.Instance,
            processRunner);

        ActionProposal proposal = ActionProposal.Create(
            ActionType.SendNotification,
            AutonomyLevel.Auto,
            "{\"title\":\"Gentle reminder\",\"body\":\"Take a 2-minute stretch\",\"urgency\":\"low\"}",
            "Send reminder",
            "Low-friction nudge.",
            FixedNow).Value;

        Result<ActionExecutionResult> result = await plugin.ExecuteAsync(proposal);

        Assert.True(result.IsSuccess);
        await processRunner.Received(1).RunAsync(
            Arg.Is<ProcessRunRequest>(r =>
                r.FileName == "notify-send"
                && r.Arguments.SequenceEqual(ExpectedNotifySendArgs)),
            Arg.Any<CancellationToken>());
        await webPush.Received(1).DispatchAsync(
            Arg.Is<WebPushNotification>(n => n.Title == "Gentle reminder" && n.Urgency == "low"),
            Arg.Any<CancellationToken>());

        using JsonDocument outputDoc = JsonDocument.Parse(result.Value.OutputJson!);
        Assert.Equal("fallback_headless_no_binary", outputDoc.RootElement.GetProperty("osNotificationStatus").GetString());
    }

    [Fact]
    public void ActionPluginRegistry_ShouldResolveRegisteredPluginsAndRejectDuplicates()
    {
        IActionPlugin pluginA = Substitute.For<IActionPlugin>();
        pluginA.ActionType.Returns(ActionType.SendNotification);

        IActionPlugin pluginB = Substitute.For<IActionPlugin>();
        pluginB.ActionType.Returns(ActionType.CallWebhook);

        ActionPluginRegistry registry = new([pluginA, pluginB]);

        Assert.Same(pluginA, registry.GetPlugin(ActionType.SendNotification));
        Assert.Same(pluginB, registry.GetPlugin(ActionType.CallWebhook));
        Assert.Null(registry.GetPlugin(ActionType.CreateCalendarEvent));
        Assert.Equal(2, registry.GetAllPlugins().Count);

        IActionPlugin duplicate = Substitute.For<IActionPlugin>();
        duplicate.ActionType.Returns(ActionType.SendNotification);
        Assert.Throws<InvalidOperationException>(() => new ActionPluginRegistry([pluginA, duplicate]));
    }
}
