using Braindumper.Domain.Adaptation;
using Braindumper.Domain.Common;

namespace Braindumper.Application.Abstractions;

public sealed record ProfileSynthesisReport(
    DateTimeOffset SynthesizedAt,
    int EventsAnalyzed,
    int TraitsUpdated,
    CognitiveStateSnapshot UpdatedState);

public interface IProfileSynthesisService
{
    Task<Result<ProfileSynthesisReport>> SynthesizeAsync(CancellationToken cancellationToken = default);
}
