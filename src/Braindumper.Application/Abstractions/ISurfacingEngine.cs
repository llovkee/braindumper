using Braindumper.Domain.Adaptation;
using Braindumper.Domain.Thoughts;

namespace Braindumper.Application.Abstractions;

public sealed record SurfacedItem(
    ThoughtAtom Atom,
    double Score,
    string Reason,
    bool ShowMicroStepOnly,
    bool SuggestGuiltFreeRelease);

public sealed record SurfacingPlan(
    EnergyLevel EffectiveEnergy,
    FocusMode FocusMode,
    DateTimeOffset GeneratedAt,
    IReadOnlyList<SurfacedItem> FocusItems,
    IReadOnlyList<ThoughtAtom> DueReviews);

public interface ISurfacingEngine
{
    Task<SurfacingPlan> BuildSurfacePlanAsync(
        EnergyLevel? energyOverride = null,
        int? maxItems = null,
        CancellationToken cancellationToken = default);
}
