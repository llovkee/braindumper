using System.Text.Json;
using Braindumper.Application.Abstractions;
using Braindumper.Application.Options;
using Braindumper.Domain.Actions;
using Braindumper.Domain.Common;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Braindumper.Infrastructure.Actions;

public sealed class CalendarActionPlugin : IActionPlugin
{
    public const string CalDavHttpClientName = CalDavEventUploader.HttpClientName;
    private const int DefaultDurationMinutes = 30;
    private const int MaxDurationMinutes = 1440;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly CalendarPluginOptions _calendarOptions;
    private readonly VaultOptions _vaultOptions;
    private readonly CalDavEventUploader _calDavUploader;
    private readonly IClock _clock;

    public CalendarActionPlugin(
        IOptions<ActionPluginsOptions> pluginOptions,
        IOptions<VaultOptions> vaultOptions,
        IHttpClientFactory httpClientFactory,
        IClock clock,
        ILogger<CalendarActionPlugin> logger)
    {
        ArgumentNullException.ThrowIfNull(pluginOptions);
        ArgumentNullException.ThrowIfNull(vaultOptions);
        ArgumentNullException.ThrowIfNull(httpClientFactory);
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentNullException.ThrowIfNull(logger);

        _calendarOptions = pluginOptions.Value.Calendar;
        _vaultOptions = vaultOptions.Value;
        _calDavUploader = new CalDavEventUploader(httpClientFactory, logger);
        _clock = clock;
    }

    public ActionType ActionType => ActionType.CreateCalendarEvent;

    public AutonomyLevel DefaultAutonomy => AutonomyLevel.RequireApproval;

    public Task<ActionValidationResult> ValidateAsync(ActionProposal proposal, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(proposal);

        Result<CalendarEventPayload> parsed = ParseAndValidatePayload(proposal);
        ActionValidationResult result = parsed.IsSuccess
            ? ActionValidationResult.Valid()
            : ActionValidationResult.Invalid(parsed.Error.Message);

        return Task.FromResult(result);
    }

    public async Task<Result<ActionExecutionResult>> ExecuteAsync(
        ActionProposal proposal,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(proposal);

        Result<CalendarEventPayload> parsed = ParseAndValidatePayload(proposal);
        if (parsed.IsFailure)
        {
            return Result<ActionExecutionResult>.Failure(parsed.Error);
        }

        Result<string> outputDirResult = ResolveSafeExportDirectory();
        if (outputDirResult.IsFailure)
        {
            return Result<ActionExecutionResult>.Failure(outputDirResult.Error);
        }

        CalendarEventSpec spec = BuildSpec(parsed.Value);
        string icsContent = IcsEventBuilder.Build(spec);
        string filePath = await IcsEventBuilder.WriteAtomicallyAsync(outputDirResult.Value, spec, icsContent, cancellationToken);

        string? calDavUrl = null;
        if (!string.IsNullOrWhiteSpace(_calendarOptions.CalDavEndpoint))
        {
            Result<string> uploadResult = await _calDavUploader.UploadAsync(
                _calendarOptions,
                spec.Uid,
                icsContent,
                cancellationToken);

            if (uploadResult.IsFailure)
            {
                return Result<ActionExecutionResult>.Failure(uploadResult.Error);
            }

            calDavUrl = uploadResult.Value;
        }

        return BuildSuccessResult(spec, filePath, calDavUrl);
    }

    private CalendarEventSpec BuildSpec(CalendarEventPayload payload)
    {
        DateTimeOffset startUtc = payload.StartUtc.ToUniversalTime();
        DateTimeOffset endUtc = payload.EndUtc?.ToUniversalTime()
            ?? startUtc.AddMinutes(payload.DurationMinutes ?? DefaultDurationMinutes);

        string uid = string.IsNullOrWhiteSpace(payload.Uid)
            ? $"{Guid.NewGuid():N}@braindumper.local"
            : payload.Uid.Trim();

        return new CalendarEventSpec(
            Uid: uid,
            Summary: payload.Title.Trim(),
            StartUtc: startUtc,
            EndUtc: endUtc,
            StampUtc: _clock.UtcNow.ToUniversalTime(),
            Description: payload.Description,
            Location: payload.Location);
    }

    private Result<string> ResolveSafeExportDirectory()
    {
        if (string.IsNullOrWhiteSpace(_vaultOptions.RootPath))
        {
            return Result<string>.Failure(
                Error.Validation("calendar.vault_root_missing", "Vault RootPath must be configured for calendar exports."));
        }

        string subDirectory = string.IsNullOrWhiteSpace(_calendarOptions.IcsOutputSubdirectory)
            ? _vaultOptions.CalendarSubdirectory
            : _calendarOptions.IcsOutputSubdirectory;

        string vaultRoot = Path.GetFullPath(_vaultOptions.RootPath);
        string targetDir = Path.GetFullPath(Path.Combine(vaultRoot, subDirectory));

        string rootWithSeparator = vaultRoot.EndsWith(Path.DirectorySeparatorChar)
            ? vaultRoot
            : vaultRoot + Path.DirectorySeparatorChar;

        if (!string.Equals(targetDir, vaultRoot, StringComparison.Ordinal)
            && !targetDir.StartsWith(rootWithSeparator, StringComparison.Ordinal))
        {
            return Result<string>.Failure(
                Error.Forbidden("calendar.path_traversal", "Calendar export subdirectory escapes the vault root."));
        }

        return Result<string>.Success(targetDir);
    }

    private static Result<ActionExecutionResult> BuildSuccessResult(
        CalendarEventSpec spec,
        string filePath,
        string? calDavUrl)
    {
        string outputJson = JsonSerializer.Serialize(new
        {
            uid = spec.Uid,
            icsPath = filePath,
            calDavSynced = calDavUrl is not null,
            calDavUrl
        });

        string summary = calDavUrl is not null
            ? $"Created calendar event '{spec.Summary}' (.ics saved and synced via CalDAV)."
            : $"Created calendar event '{spec.Summary}' (.ics saved to {Path.GetFileName(filePath)}).";

        return Result<ActionExecutionResult>.Success(new ActionExecutionResult(true, summary, outputJson));
    }

    private static Result<CalendarEventPayload> ParseAndValidatePayload(ActionProposal proposal)
    {
        if (proposal.ActionType != ActionType.CreateCalendarEvent)
        {
            return Result<CalendarEventPayload>.Failure(
                Error.Validation("calendar.wrong_action_type", $"Expected CreateCalendarEvent but got {proposal.ActionType}."));
        }

        CalendarEventPayload? payload;
        try
        {
            payload = JsonSerializer.Deserialize<CalendarEventPayload>(proposal.PayloadJson, JsonOptions);
        }
        catch (JsonException ex)
        {
            return Result<CalendarEventPayload>.Failure(
                Error.Validation("calendar.invalid_json", $"Calendar payload is invalid JSON: {ex.Message}"));
        }

        if (payload is null || string.IsNullOrWhiteSpace(payload.Title))
        {
            return Result<CalendarEventPayload>.Failure(
                Error.Validation("calendar.missing_title", "Calendar event requires a non-empty title."));
        }

        if (payload.StartUtc == default)
        {
            return Result<CalendarEventPayload>.Failure(
                Error.Validation("calendar.missing_start", "Calendar event requires a valid startUtc timestamp."));
        }

        if (payload.EndUtc.HasValue && payload.EndUtc.Value <= payload.StartUtc)
        {
            return Result<CalendarEventPayload>.Failure(
                Error.Validation("calendar.invalid_range", "Calendar event endUtc must be after startUtc."));
        }

        if (payload.DurationMinutes.HasValue
            && (payload.DurationMinutes.Value <= 0 || payload.DurationMinutes.Value > MaxDurationMinutes))
        {
            return Result<CalendarEventPayload>.Failure(
                Error.Validation("calendar.invalid_duration", $"Calendar event durationMinutes must be between 1 and {MaxDurationMinutes}."));
        }

        return Result<CalendarEventPayload>.Success(payload);
    }

    private sealed record CalendarEventPayload(
        string Title,
        DateTimeOffset StartUtc,
        DateTimeOffset? EndUtc = null,
        int? DurationMinutes = null,
        string? Description = null,
        string? Location = null,
        string? Uid = null);
}
