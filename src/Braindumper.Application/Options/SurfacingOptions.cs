namespace Braindumper.Application.Options;

public sealed class SurfacingOptions
{
    public const string SectionName = "Surfacing";

    public int DefaultMaxItems { get; set; } = 5;

    public int OverwhelmedMaxItems { get; set; } = 2;

    public int MaxDueReviews { get; set; } = 3;

    public int AvoidanceDeferThreshold { get; set; } = 3;

    public int SchedulerIntervalMinutes { get; set; } = 15;

    public int ProfileSynthesisDumpInterval { get; set; } = 15;
}
