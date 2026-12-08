using Braindumper.Application.Abstractions;
using Braindumper.Domain.Adaptation;
using Braindumper.Domain.Common;
using Braindumper.Infrastructure.Persistence;

namespace Braindumper.Api.Infrastructure;

internal sealed class BraindumperStartupInitializer : IHostedService
{
    private static readonly IReadOnlyList<RuleUpsertRequest> DefaultStartupRules =
    [
        new(
            Name: "Mikrokroki przy wysokim tarciu",
            TriggerDescription: "Gdy zadanie ma wysokie tarcie aktywacyjne (ActivationFriction=High) lub niejasny cel.",
            Instructions: "Zawsze generuj konkretny 2-minutowy mikrokrok startowy (MicroStep) w spokojnym, nieoceniajacym tonie.",
            ChangeSummary: "Domyslna regula startowa redukcji tarcia aktywacyjnego."),
        new(
            Name: "Ochrona przed przeciazeniem",
            TriggerDescription: "Gdy energia uzytkownika to Overwhelmed lub OverloadScore >= 0.75.",
            Instructions: "Ogranicz powierzchnie do maksymalnie 1-2 najprostszych mikrokrokow i wstrzymaj powtorki SM-2.",
            ChangeSummary: "Domyslna regula startowa ochrony obciazenia poznawczego."),
        new(
            Name: "Zachowanie sygnalu emocjonalnego",
            TriggerDescription: "Gdy zrzut mysli zawiera emocje, frustracje lub napiecie.",
            Instructions: "Zachowaj metadane afektywne (valence, arousal) oraz rozdziel obserwacje od emocji w refleksjach.",
            ChangeSummary: "Domyslna regula startowa zachowania sygnalu emocjonalnego.")
    ];

    private readonly SqliteSchemaInitializer _schemaInitializer;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<BraindumperStartupInitializer> _logger;

    public BraindumperStartupInitializer(
        SqliteSchemaInitializer schemaInitializer,
        IServiceScopeFactory scopeFactory,
        ILogger<BraindumperStartupInitializer> logger)
    {
        ArgumentNullException.ThrowIfNull(schemaInitializer);
        ArgumentNullException.ThrowIfNull(scopeFactory);
        ArgumentNullException.ThrowIfNull(logger);

        _schemaInitializer = schemaInitializer;
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    public Task StartAsync(CancellationToken cancellationToken) =>
        InitializeAsync(cancellationToken);

    public Task StopAsync(CancellationToken cancellationToken) =>
        Task.CompletedTask;

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        await _schemaInitializer.InitializeAsync(cancellationToken);
        await SeedDefaultRulesIdempotentlyAsync(cancellationToken);
    }

    private async Task SeedDefaultRulesIdempotentlyAsync(CancellationToken cancellationToken)
    {
        using IServiceScope scope = _scopeFactory.CreateScope();
        IUserProfileRepository profileRepository = scope.ServiceProvider.GetRequiredService<IUserProfileRepository>();
        IRuleManagementService ruleManagementService = scope.ServiceProvider.GetRequiredService<IRuleManagementService>();

        int seededCount = 0;
        foreach (RuleUpsertRequest ruleRequest in DefaultStartupRules)
        {
            AdaptationRule? existing = await profileRepository.GetRuleByNameAsync(ruleRequest.Name, cancellationToken);
            if (existing is not null)
            {
                continue;
            }

            Result<AdaptationRule> applied = await ruleManagementService.ApplyApprovedUpsertAsync(ruleRequest, cancellationToken);
            if (applied.IsSuccess)
            {
                seededCount++;
            }
            else
            {
                ApiLog.DefaultRuleSeedFailed(_logger, ruleRequest.Name, applied.Error.Code, applied.Error.Message);
            }
        }

        ApiLog.DefaultRulesSeeded(_logger, seededCount);
    }
}
