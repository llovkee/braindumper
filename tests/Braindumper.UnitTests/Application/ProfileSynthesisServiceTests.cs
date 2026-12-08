using Braindumper.Application.Abstractions;
using Braindumper.Application.Adaptation;
using Braindumper.Domain.Adaptation;
using Braindumper.Domain.Common;
using Braindumper.Domain.Thoughts;
using Braindumper.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Braindumper.UnitTests.Application;

public sealed class ProfileSynthesisServiceTests
{
    private static readonly DateTimeOffset FixedNow = new(2026, 12, 8, 15, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task SynthesizeAsync_ShouldRespectPinnedAndDismissedOverridesAndUpdateActiveTraits()
    {
        BehavioralTrait pinnedPeak = BehavioralTrait.Create(
            ProfileSynthesisService.PeakFocusHoursKey,
            "10:00-13:00",
            1.0,
            "User pinned",
            FixedNow.AddDays(-5),
            TraitOverrideState.Pinned).Value;

        BehavioralTrait dismissedEvening = BehavioralTrait.Create(
            ProfileSynthesisService.EveningEnergyPatternKey,
            "Low evening energy",
            0.7,
            "Dismissed by user",
            FixedNow.AddDays(-3),
            TraitOverrideState.Dismissed).Value;

        List<BehavioralEvent> events =
        [
            BehavioralEvent.Create(BehavioralEventType.AtomCompleted, new DateTimeOffset(2026, 12, 7, 8, 15, 0, TimeSpan.Zero)).Value,
            BehavioralEvent.Create(BehavioralEventType.AtomCompleted, new DateTimeOffset(2026, 12, 7, 9, 0, 0, TimeSpan.Zero)).Value,
            BehavioralEvent.Create(BehavioralEventType.AtomCompleted, new DateTimeOffset(2026, 12, 7, 9, 45, 0, TimeSpan.Zero)).Value,
            BehavioralEvent.Create(BehavioralEventType.AtomDeferred, new DateTimeOffset(2026, 12, 7, 20, 15, 0, TimeSpan.Zero)).Value,
            BehavioralEvent.Create(BehavioralEventType.StateReported, new DateTimeOffset(2026, 12, 7, 21, 0, 0, TimeSpan.Zero), payloadJson: "{\"energyLevel\":\"Low\"}").Value
        ];

        ThoughtAtom avoidedAtom = ThoughtAtom.Create(
            Guid.NewGuid(),
            AtomKind.Task,
            "Rozliczenie podatkow",
            "Zlozyc deklaracje",
            CognitiveMetadata.Neutral,
            FixedNow.AddDays(-10),
            tags: ["podatki", "finanse"]).Value;
        avoidedAtom.Defer(FixedNow.AddDays(-4));
        avoidedAtom.Defer(FixedNow.AddDays(-3));
        avoidedAtom.Defer(FixedNow.AddDays(-2));

        List<BehavioralTrait> savedTraits = [];
        IUserProfileRepository profileRepository = Substitute.For<IUserProfileRepository>();
        profileRepository.GetProfileAsync(Arg.Any<CancellationToken>())
            .Returns(new UserProfile([], [pinnedPeak, dismissedEvening], CognitiveStateSnapshot.Default(FixedNow.AddHours(-5)), []));
        profileRepository.GetRecentEventsAsync(Arg.Any<DateTimeOffset>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(events);
        profileRepository.UpsertTraitAsync(Arg.Any<BehavioralTrait>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                savedTraits.Add(call.Arg<BehavioralTrait>());
                return Result.Success();
            });
        profileRepository.SaveCurrentStateAsync(Arg.Any<CognitiveStateSnapshot>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success());

        IThoughtAtomRepository atomRepository = Substitute.For<IThoughtAtomRepository>();
        atomRepository
            .GetByLifecycleStatesAsync(Arg.Any<IReadOnlyCollection<AtomLifecycleState>>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns([avoidedAtom]);

        IClock clock = Substitute.For<IClock>();
        clock.UtcNow.Returns(FixedNow);

        ProfileSynthesisService service = new(
            profileRepository,
            atomRepository,
            new CognitiveStateEstimator(),
            Substitute.For<IRealtimeEventPublisher>(),
            clock);

        Result<ProfileSynthesisReport> result = await service.SynthesizeAsync();

        Assert.True(result.IsSuccess);
        Assert.Equal(1, result.Value.TraitsUpdated);
        Assert.Equal("10:00-13:00", pinnedPeak.Value);
        Assert.Equal(TraitOverrideState.Pinned, pinnedPeak.OverrideState);
        Assert.Equal(TraitOverrideState.Dismissed, dismissedEvening.OverrideState);

        BehavioralTrait savedAvoided = Assert.Single(savedTraits);
        Assert.Equal(ProfileSynthesisService.AvoidedTopicsKey, savedAvoided.Key);
        Assert.Contains("finanse", savedAvoided.Value, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("podatki", savedAvoided.Value, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task SynthesizeAsync_ShouldComputePeakFocusHoursAndEveningEnergyPatternFromEvents()
    {
        List<BehavioralEvent> events =
        [
            BehavioralEvent.Create(BehavioralEventType.AtomCompleted, new DateTimeOffset(2026, 12, 6, 9, 10, 0, TimeSpan.Zero)).Value,
            BehavioralEvent.Create(BehavioralEventType.AtomCompleted, new DateTimeOffset(2026, 12, 6, 10, 20, 0, TimeSpan.Zero)).Value,
            BehavioralEvent.Create(BehavioralEventType.AtomCompleted, new DateTimeOffset(2026, 12, 7, 9, 30, 0, TimeSpan.Zero)).Value,
            BehavioralEvent.Create(BehavioralEventType.AtomReviewed, new DateTimeOffset(2026, 12, 7, 11, 5, 0, TimeSpan.Zero)).Value,
            BehavioralEvent.Create(BehavioralEventType.AtomDeferred, new DateTimeOffset(2026, 12, 6, 19, 30, 0, TimeSpan.Zero)).Value,
            BehavioralEvent.Create(BehavioralEventType.StateReported, new DateTimeOffset(2026, 12, 7, 20, 15, 0, TimeSpan.Zero), payloadJson: "{\"energyLevel\":\"Low\"}").Value
        ];

        Dictionary<string, BehavioralTrait> savedByKey = new(StringComparer.OrdinalIgnoreCase);
        IUserProfileRepository profileRepository = Substitute.For<IUserProfileRepository>();
        profileRepository.GetProfileAsync(Arg.Any<CancellationToken>())
            .Returns(new UserProfile([], [], CognitiveStateSnapshot.Default(FixedNow.AddHours(-6)), []));
        profileRepository.GetRecentEventsAsync(Arg.Any<DateTimeOffset>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(events);
        profileRepository.UpsertTraitAsync(Arg.Any<BehavioralTrait>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                BehavioralTrait t = call.Arg<BehavioralTrait>();
                savedByKey[t.Key] = t;
                return Result.Success();
            });
        profileRepository.SaveCurrentStateAsync(Arg.Any<CognitiveStateSnapshot>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success());

        IThoughtAtomRepository atomRepository = Substitute.For<IThoughtAtomRepository>();
        atomRepository
            .GetByLifecycleStatesAsync(Arg.Any<IReadOnlyCollection<AtomLifecycleState>>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns([]);

        IClock clock = Substitute.For<IClock>();
        clock.UtcNow.Returns(FixedNow);

        ProfileSynthesisService service = new(
            profileRepository,
            atomRepository,
            new CognitiveStateEstimator(),
            Substitute.For<IRealtimeEventPublisher>(),
            clock);

        Result<ProfileSynthesisReport> result = await service.SynthesizeAsync();

        Assert.True(result.IsSuccess);
        Assert.Equal(2, result.Value.TraitsUpdated);
        Assert.Equal("09:00-12:00", savedByKey[ProfileSynthesisService.PeakFocusHoursKey].Value);
        Assert.Contains("Low evening energy", savedByKey[ProfileSynthesisService.EveningEnergyPatternKey].Value, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void CognitiveStateEstimator_ShouldDetectOverwhelmFromVelocityAndAffectiveLoad()
    {
        CognitiveStateEstimator estimator = new();
        List<BehavioralEvent> burstDumps = Enumerable.Range(0, 6)
            .Select(i => BehavioralEvent.Create(BehavioralEventType.DumpCaptured, FixedNow.AddMinutes(-i * 5)).Value)
            .ToList();

        CognitiveMetadata stressedMeta = CognitiveMetadata.Create(
            emotionalValence: -0.75,
            arousal: 0.85,
            activationFriction: ActivationFriction.High,
            requiredEnergy: EnergyLevel.Medium).Value;

        CognitiveStateSnapshot estimated = estimator.Estimate(new CognitiveStateInput(
            CognitiveStateSnapshot.Default(FixedNow.AddHours(-4)),
            burstDumps,
            FixedNow,
            ExplicitEnergySignal: null,
            RecentAtomMetadata: [stressedMeta]));

        Assert.True(estimated.IsOverwhelmed);
        Assert.Equal(EnergyLevel.Overwhelmed, estimated.EnergyLevel);
        Assert.Equal(FocusMode.Recovery, estimated.FocusMode);
    }

    [Fact]
    public void DependencyInjection_ShouldBuildAndResolveAllServicesWithScopeValidation()
    {
        string tempRoot = Path.Combine(Path.GetTempPath(), $"braindumper-di-{Guid.NewGuid():N}");
        IConfiguration configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Database:ConnectionString"] = $"Data Source={Path.Combine(tempRoot, "test.db")}",
                ["Vault:RootPath"] = Path.Combine(tempRoot, "vault")
            })
            .Build();

        ServiceCollection services = new();
        services.AddLogging();
        services.AddBraindumperApplication();
        services.AddBraindumperInfrastructure(configuration);

        using ServiceProvider provider = services.BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateScopes = true,
            ValidateOnBuild = true
        });

        using IServiceScope scope = provider.CreateScope();
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<ICognitivePipeline>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<ISurfacingEngine>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<IAutonomyPolicyEngine>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<IRuleManagementService>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<IProfileSynthesisService>());

        if (Directory.Exists(tempRoot))
        {
            Directory.Delete(tempRoot, recursive: true);
        }
    }
}
