using Braindumper.Domain.Common;

namespace Braindumper.Domain.Thoughts;

public sealed class ThoughtDump
{
    private ThoughtDump(
        Guid id,
        string? clientGeneratedId,
        string rawContent,
        DateTimeOffset capturedAt,
        string sourceChannel,
        EnergyLevel? optionalSelfReportedState,
        DumpStatus status,
        int retryCount,
        string? errorMessage,
        DateTimeOffset? processedAt)
    {
        Id = id;
        ClientGeneratedId = clientGeneratedId;
        RawContent = rawContent;
        CapturedAt = capturedAt;
        SourceChannel = sourceChannel;
        OptionalSelfReportedState = optionalSelfReportedState;
        Status = status;
        RetryCount = retryCount;
        ErrorMessage = errorMessage;
        ProcessedAt = processedAt;
    }

    public Guid Id { get; }

    public string? ClientGeneratedId { get; }

    public string RawContent { get; }

    public DateTimeOffset CapturedAt { get; }

    public string SourceChannel { get; }

    public EnergyLevel? OptionalSelfReportedState { get; }

    public DumpStatus Status { get; private set; }

    public int RetryCount { get; private set; }

    public string? ErrorMessage { get; private set; }

    public DateTimeOffset? ProcessedAt { get; private set; }

    public static Result<ThoughtDump> Create(
        string rawContent,
        DateTimeOffset capturedAt,
        string? sourceChannel = null,
        EnergyLevel? optionalSelfReportedState = null,
        string? clientGeneratedId = null,
        Guid? id = null)
    {
        if (string.IsNullOrWhiteSpace(rawContent))
        {
            return Result<ThoughtDump>.Failure(
                Error.Validation("thought_dump.empty_content", "Treść zrzutu myśli nie może być pusta."));
        }

        string normalizedChannel = string.IsNullOrWhiteSpace(sourceChannel) ? "pwa" : sourceChannel.Trim();
        string? normalizedClientId = string.IsNullOrWhiteSpace(clientGeneratedId) ? null : clientGeneratedId.Trim();

        return Result<ThoughtDump>.Success(new ThoughtDump(
            id: id ?? Guid.NewGuid(),
            clientGeneratedId: normalizedClientId,
            rawContent: rawContent.Trim(),
            capturedAt: capturedAt,
            sourceChannel: normalizedChannel,
            optionalSelfReportedState: optionalSelfReportedState,
            status: DumpStatus.Queued,
            retryCount: 0,
            errorMessage: null,
            processedAt: null));
    }

    public static ThoughtDump Rehydrate(
        Guid id,
        string? clientGeneratedId,
        string rawContent,
        DateTimeOffset capturedAt,
        string sourceChannel,
        EnergyLevel? optionalSelfReportedState,
        DumpStatus status,
        int retryCount,
        string? errorMessage,
        DateTimeOffset? processedAt) =>
        new(
            id,
            clientGeneratedId,
            rawContent,
            capturedAt,
            sourceChannel,
            optionalSelfReportedState,
            status,
            retryCount,
            errorMessage,
            processedAt);

    public Result MarkProcessing()
    {
        if (Status == DumpStatus.Processed)
        {
            return Result.Failure(
                Error.Conflict("thought_dump.already_processed", "Przetworzony zrzut nie może zostać ponownie przetworzony."));
        }

        Status = DumpStatus.Processing;
        ErrorMessage = null;
        return Result.Success();
    }

    public Result MarkProcessed(DateTimeOffset processedAt)
    {
        Status = DumpStatus.Processed;
        ProcessedAt = processedAt;
        ErrorMessage = null;
        return Result.Success();
    }

    public Result MarkFailed(string errorMessage)
    {
        if (string.IsNullOrWhiteSpace(errorMessage))
        {
            return Result.Failure(
                Error.Validation("thought_dump.empty_error", "Przyczyna błędu nie może być pusta."));
        }

        Status = DumpStatus.Failed;
        RetryCount++;
        ErrorMessage = errorMessage.Trim();
        return Result.Success();
    }

    public Result RequeueForRetry()
    {
        if (Status == DumpStatus.Processed)
        {
            return Result.Failure(
                Error.Conflict("thought_dump.already_processed", "Przetworzony zrzut nie może wrócić do kolejki."));
        }

        Status = DumpStatus.Queued;
        return Result.Success();
    }
}
