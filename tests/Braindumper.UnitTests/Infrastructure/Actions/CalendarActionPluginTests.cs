using System.Net;
using System.Text;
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

public sealed class CalendarActionPluginTests : IDisposable
{
    private static readonly DateTimeOffset FixedNow = new(2026, 12, 8, 15, 30, 0, TimeSpan.Zero);
    private readonly string _tempVaultRoot;

    public CalendarActionPluginTests()
    {
        _tempVaultRoot = Path.Combine(Path.GetTempPath(), $"braindumper-cal-tests-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempVaultRoot);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempVaultRoot))
        {
            Directory.Delete(_tempVaultRoot, recursive: true);
        }
    }

    [Fact]
    public async Task ExecuteAsync_ShouldGenerateValidRfc5545IcsWithEscapingUtcTimestampsAndFolding()
    {
        using StubHttpMessageHandler handler = new((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.Created)));
        using HttpClient httpClient = new(handler);
        IHttpClientFactory httpClientFactory = Substitute.For<IHttpClientFactory>();
        httpClientFactory.CreateClient(Arg.Any<string>()).Returns(httpClient);

        IClock clock = Substitute.For<IClock>();
        clock.UtcNow.Returns(FixedNow);

        ActionPluginsOptions pluginOptions = new();
        VaultOptions vaultOptions = new() { RootPath = _tempVaultRoot };

        CalendarActionPlugin plugin = new(
            Options.Create(pluginOptions),
            Options.Create(vaultOptions),
            httpClientFactory,
            clock,
            NullLogger<CalendarActionPlugin>.Instance);

        string longDescription = "Line 1, with comma; semicolon\\backslash\nLine 2 with extra text to force RFC 5545 line folding beyond seventy-five octets easily.";
        string payloadJson = JsonSerializer.Serialize(new
        {
            title = "Dentysta; kontrola, pilne",
            startUtc = "2026-12-10T11:00:00+02:00",
            endUtc = "2026-12-10T12:00:00+02:00",
            description = longDescription,
            location = "Gabinet\\Pokoj 4, Krakow",
            uid = "visit-42@braindumper.local"
        });

        ActionProposal proposal = CreateApprovedCalendarProposal(payloadJson);

        Result<ActionExecutionResult> result = await plugin.ExecuteAsync(proposal);

        Assert.True(result.IsSuccess);
        Assert.Empty(handler.CapturedRequests);

        using JsonDocument outputDoc = JsonDocument.Parse(result.Value.OutputJson!);
        string icsPath = outputDoc.RootElement.GetProperty("icsPath").GetString()!;
        Assert.True(File.Exists(icsPath));

        string rawIcs = await File.ReadAllTextAsync(icsPath, Encoding.UTF8);
        Assert.Contains("\r\n", rawIcs, StringComparison.Ordinal);

        string[] rawLines = rawIcs.Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        foreach (string line in rawLines)
        {
            Assert.True(Encoding.UTF8.GetByteCount(line) <= 75, $"RFC 5545 line exceeded 75 octets: {line}");
        }

        string unfolded = rawIcs.Replace("\r\n ", string.Empty, StringComparison.Ordinal);
        Assert.Contains("BEGIN:VCALENDAR\r\n", unfolded, StringComparison.Ordinal);
        Assert.Contains("VERSION:2.0\r\n", unfolded, StringComparison.Ordinal);
        Assert.Contains("BEGIN:VEVENT\r\n", unfolded, StringComparison.Ordinal);
        Assert.Contains("UID:visit-42@braindumper.local\r\n", unfolded, StringComparison.Ordinal);
        Assert.Contains("DTSTAMP:20261208T153000Z\r\n", unfolded, StringComparison.Ordinal);
        Assert.Contains("DTSTART:20261210T090000Z\r\n", unfolded, StringComparison.Ordinal);
        Assert.Contains("DTEND:20261210T100000Z\r\n", unfolded, StringComparison.Ordinal);
        Assert.Contains("SUMMARY:Dentysta\\; kontrola\\, pilne\r\n", unfolded, StringComparison.Ordinal);
        Assert.Contains("DESCRIPTION:Line 1\\, with comma\\; semicolon\\\\backslash\\nLine 2", unfolded, StringComparison.Ordinal);
        Assert.Contains("LOCATION:Gabinet\\\\Pokoj 4\\, Krakow\r\n", unfolded, StringComparison.Ordinal);
        Assert.Contains("END:VEVENT\r\n", unfolded, StringComparison.Ordinal);
        Assert.Contains("END:VCALENDAR\r\n", unfolded, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ExecuteAsync_ShouldUploadVeventViaCalDavPutWithBasicAuth()
    {
        string passwordEnvVar = $"BRAINDUMPER_TEST_CALDAV_PW_{Guid.NewGuid():N}";
        Environment.SetEnvironmentVariable(passwordEnvVar, "s3cr3t-pass");
        try
        {
            using StubHttpMessageHandler handler = new((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.Created)));
            using HttpClient httpClient = new(handler);
            IHttpClientFactory httpClientFactory = Substitute.For<IHttpClientFactory>();
            httpClientFactory.CreateClient(CalendarActionPlugin.CalDavHttpClientName).Returns(httpClient);

            IClock clock = Substitute.For<IClock>();
            clock.UtcNow.Returns(FixedNow);

            ActionPluginsOptions pluginOptions = new();
            pluginOptions.Calendar.CalDavEndpoint = "https://caldav.example.test/calendars/user/personal";
            pluginOptions.Calendar.CalDavUsername = "alice";
            pluginOptions.Calendar.CalDavPasswordEnv = passwordEnvVar;

            VaultOptions vaultOptions = new() { RootPath = _tempVaultRoot };

            CalendarActionPlugin plugin = new(
                Options.Create(pluginOptions),
                Options.Create(vaultOptions),
                httpClientFactory,
                clock,
                NullLogger<CalendarActionPlugin>.Instance);

            string payloadJson = JsonSerializer.Serialize(new
            {
                title = "Deep Work Block",
                startUtc = "2026-12-11T08:00:00Z",
                durationMinutes = 45,
                uid = "evt-caldav-1"
            });

            ActionProposal proposal = CreateApprovedCalendarProposal(payloadJson);

            Result<ActionExecutionResult> result = await plugin.ExecuteAsync(proposal);

            Assert.True(result.IsSuccess);
            CapturedHttpRequest captured = Assert.Single(handler.CapturedRequests);
            Assert.Equal(HttpMethod.Put, captured.Method);
            Assert.Equal("https://caldav.example.test/calendars/user/personal/evt-caldav-1.ics", captured.RequestUri?.AbsoluteUri);
            Assert.Equal("text/calendar", captured.ContentType);

            string expectedBasic = "Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes("alice:s3cr3t-pass"));
            Assert.Equal(expectedBasic, captured.Headers["Authorization"]);
            Assert.Contains("BEGIN:VEVENT", captured.Body, StringComparison.Ordinal);
            Assert.Contains("DTSTART:20261211T080000Z", captured.Body, StringComparison.Ordinal);
            Assert.Contains("DTEND:20261211T084500Z", captured.Body, StringComparison.Ordinal);
        }
        finally
        {
            Environment.SetEnvironmentVariable(passwordEnvVar, null);
        }
    }

    [Fact]
    public async Task ExecuteAsync_ShouldBlockPathTraversalInCalendarOutputSubdirectory()
    {
        IHttpClientFactory httpClientFactory = Substitute.For<IHttpClientFactory>();
        IClock clock = Substitute.For<IClock>();
        clock.UtcNow.Returns(FixedNow);

        ActionPluginsOptions pluginOptions = new();
        pluginOptions.Calendar.IcsOutputSubdirectory = "../../outside-vault";
        VaultOptions vaultOptions = new() { RootPath = _tempVaultRoot };

        CalendarActionPlugin plugin = new(
            Options.Create(pluginOptions),
            Options.Create(vaultOptions),
            httpClientFactory,
            clock,
            NullLogger<CalendarActionPlugin>.Instance);

        ActionProposal proposal = CreateApprovedCalendarProposal(
            "{\"title\":\"Escape attempt\",\"startUtc\":\"2026-12-11T08:00:00Z\"}");

        Result<ActionExecutionResult> result = await plugin.ExecuteAsync(proposal);

        Assert.True(result.IsFailure);
        Assert.Equal(ErrorType.Forbidden, result.Error.Type);
        Assert.Equal("calendar.path_traversal", result.Error.Code);
    }

    private static ActionProposal CreateApprovedCalendarProposal(string payloadJson) =>
        ActionProposal.Create(
            ActionType.CreateCalendarEvent,
            AutonomyLevel.Auto,
            payloadJson,
            "Create calendar event",
            "Scheduled reminder.",
            FixedNow).Value;
}
