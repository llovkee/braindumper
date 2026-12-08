using Braindumper.Domain.Actions;
using Braindumper.Domain.Common;

namespace Braindumper.Application.Abstractions;

public interface IActionProposalRepository
{
    Task<Result> AddAsync(ActionProposal proposal, CancellationToken cancellationToken = default);

    Task<ActionProposal?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ActionProposal>> GetByStatusAsync(
        ActionProposalStatus? status = null,
        int limit = 100,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ActionProposal>> GetByAtomIdAsync(Guid atomId, CancellationToken cancellationToken = default);

    Task<Result> UpdateAsync(ActionProposal proposal, CancellationToken cancellationToken = default);
}
