using Braindumper.Domain.Actions;
using Microsoft.Extensions.Logging;

namespace Braindumper.Application.Actions;

internal static partial class ActionsLog
{
    [LoggerMessage(
        EventId = 2001,
        Level = LogLevel.Information,
        Message = "Action proposal {ProposalId} ({ActionType}) created with autonomy {AutonomyLevel} and status {Status}.")]
    public static partial void ProposalCreated(
        ILogger logger,
        Guid proposalId,
        ActionType actionType,
        AutonomyLevel autonomyLevel,
        ActionProposalStatus status);

    [LoggerMessage(
        EventId = 2002,
        Level = LogLevel.Information,
        Message = "Action proposal {ProposalId} ({ActionType}) executed successfully.")]
    public static partial void ProposalExecuted(ILogger logger, Guid proposalId, ActionType actionType);

    [LoggerMessage(
        EventId = 2003,
        Level = LogLevel.Warning,
        Message = "Action proposal {ProposalId} ({ActionType}) failed: {ErrorCode} - {ErrorMessage}.")]
    public static partial void ProposalExecutionFailed(
        ILogger logger,
        Guid proposalId,
        ActionType actionType,
        string errorCode,
        string errorMessage);

    [LoggerMessage(
        EventId = 2004,
        Level = LogLevel.Information,
        Message = "Action proposal {ProposalId} ({ActionType}) rejected by user.")]
    public static partial void ProposalRejected(ILogger logger, Guid proposalId, ActionType actionType);
}
