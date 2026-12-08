using Braindumper.Domain.Actions;
using Braindumper.Domain.Common;
using Braindumper.Domain.Thoughts;

namespace Braindumper.Application.Abstractions;

public sealed record PipelineRunResult(
    Guid DumpId,
    IReadOnlyList<ThoughtAtom> Atoms,
    IReadOnlyList<ActionProposal> Proposals);

public interface ICognitivePipeline
{
    Task<Result<PipelineRunResult>> ProcessDumpAsync(Guid dumpId, CancellationToken cancellationToken = default);
}
