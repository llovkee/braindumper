using Braindumper.Domain.Actions;
using Braindumper.Domain.Thoughts;
using Microsoft.Extensions.Logging;

namespace Braindumper.Application.Pipeline;

internal static partial class PipelineLog
{
    [LoggerMessage(
        EventId = 3001,
        Level = LogLevel.Information,
        Message = "Processing thought dump {DumpId} (channel: {SourceChannel}).")]
    public static partial void DumpProcessingStarted(ILogger logger, Guid dumpId, string sourceChannel);

    [LoggerMessage(
        EventId = 3002,
        Level = LogLevel.Information,
        Message = "Processed thought dump {DumpId}: produced {AtomCount} atom(s) and {ProposalCount} proposal(s).")]
    public static partial void DumpProcessingCompleted(ILogger logger, Guid dumpId, int atomCount, int proposalCount);

    [LoggerMessage(
        EventId = 3003,
        Level = LogLevel.Warning,
        Message = "Thought dump {DumpId} processing failed ({ErrorCode}): {ErrorMessage}.")]
    public static partial void DumpProcessingFailed(ILogger logger, Guid dumpId, string errorCode, string errorMessage);

    [LoggerMessage(
        EventId = 3004,
        Level = LogLevel.Warning,
        Message = "Enrichment LLM fallback used for atom {AtomId} ({AtomKind}): {ErrorCode}.")]
    public static partial void EnrichmentFallbackUsed(ILogger logger, Guid atomId, AtomKind atomKind, string errorCode);

    [LoggerMessage(
        EventId = 3005,
        Level = LogLevel.Warning,
        Message = "Embedding generation failed for atom {AtomId}: {ErrorCode}. Continuing without vector.")]
    public static partial void EmbeddingGenerationSkipped(ILogger logger, Guid atomId, string errorCode);

    [LoggerMessage(
        EventId = 3006,
        Level = LogLevel.Warning,
        Message = "Action planning skipped for dump {DumpId}: {ErrorCode}.")]
    public static partial void ActionPlanningSkipped(ILogger logger, Guid dumpId, string errorCode);

    [LoggerMessage(
        EventId = 3007,
        Level = LogLevel.Debug,
        Message = "Skipping proposed action {ActionType} for atom {AtomId}: {ErrorCode}.")]
    public static partial void ActionProposalSkipped(ILogger logger, ActionType actionType, Guid? atomId, string errorCode);
}
