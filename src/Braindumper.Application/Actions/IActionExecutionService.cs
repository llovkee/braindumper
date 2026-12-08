using Braindumper.Domain.Actions;
using Braindumper.Domain.Common;

namespace Braindumper.Application.Actions;

public interface IActionExecutionService
{
    Task<Result<ActionProposal>> ExecuteApprovedAsync(
        ActionProposal proposal,
        bool notifyAfter = false,
        CancellationToken cancellationToken = default);

    Task<Result<ActionProposal>> ApproveAndExecuteAsync(
        Guid proposalId,
        CancellationToken cancellationToken = default);

    Task<Result<ActionProposal>> RejectAsync(
        Guid proposalId,
        string? reason = null,
        CancellationToken cancellationToken = default);
}
