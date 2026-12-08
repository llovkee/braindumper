using Braindumper.Domain.Adaptation;
using Braindumper.Domain.Thoughts;

namespace Braindumper.Application.Adaptation;

public sealed record CognitiveStateInput(
    CognitiveStateSnapshot CurrentState,
    IReadOnlyList<BehavioralEvent> RecentEvents,
    DateTimeOffset Now,
    EnergyLevel? ExplicitEnergySignal = null,
    IReadOnlyList<CognitiveMetadata>? RecentAtomMetadata = null);

public interface ICognitiveStateEstimator
{
    CognitiveStateSnapshot Estimate(CognitiveStateInput input);
}
