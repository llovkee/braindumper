using Braindumper.Api.Infrastructure;
using Braindumper.Api.Mapping;
using Braindumper.Application.Abstractions;
using Braindumper.Application.Contracts;
using Braindumper.Domain.Common;
using Braindumper.Domain.Thoughts;

namespace Braindumper.Api.Endpoints;

internal static class DumpEndpoints
{
    private const int DefaultRecentLimit = 20;
    private const int MaxRecentLimit = 100;

    public static IEndpointRouteBuilder MapDumpEndpoints(this IEndpointRouteBuilder endpoints)
    {
        RouteGroupBuilder group = endpoints.MapGroup("/api/dumps");

        group.MapPost(string.Empty, CreateDumpAsync);
        group.MapGet("/recent", GetRecentDumpsAsync);
        group.MapGet("/{id:guid}", GetDumpByIdAsync);

        return endpoints;
    }

    private static async Task<IResult> CreateDumpAsync(
        CreateDumpRequest request,
        IThoughtDumpRepository dumpRepository,
        IDumpProcessingSignal processingSignal,
        IRealtimeEventPublisher eventPublisher,
        IClock clock,
        CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(request.ClientGeneratedId))
        {
            ThoughtDump? existing = await dumpRepository.GetByClientGeneratedIdAsync(
                request.ClientGeneratedId,
                cancellationToken);
            if (existing is not null)
            {
                return BuildAcceptedResponse(existing, isDuplicate: true);
            }
        }

        DateTimeOffset now = clock.UtcNow;
        Result<ThoughtDump> created = ThoughtDump.Create(
            request.RawContent,
            request.CapturedAt ?? now,
            request.SourceChannel,
            request.SelfReportedEnergy,
            request.ClientGeneratedId);
        if (created.IsFailure)
        {
            return ApiResultMapper.ToProblem(created.Error);
        }

        Result<ThoughtDump> persisted = await dumpRepository.AddAsync(created.Value, cancellationToken);
        if (persisted.IsFailure)
        {
            return ApiResultMapper.ToProblem(persisted.Error);
        }

        ThoughtDump saved = persisted.Value;
        bool isDuplicate = saved.Id != created.Value.Id;
        if (!isDuplicate)
        {
            await processingSignal.NotifyDumpQueuedAsync(saved.Id, cancellationToken);
            await PublishDumpQueuedAsync(eventPublisher, saved, now, cancellationToken);
        }

        return BuildAcceptedResponse(saved, isDuplicate);
    }

    private static async Task<IResult> GetDumpByIdAsync(
        Guid id,
        IThoughtDumpRepository dumpRepository,
        IThoughtAtomRepository atomRepository,
        CancellationToken cancellationToken)
    {
        ThoughtDump? dump = await dumpRepository.GetByIdAsync(id, cancellationToken);
        if (dump is null)
        {
            return ApiResultMapper.ToProblem(
                Error.NotFound("thought_dump.not_found", $"Nie znaleziono zrzutu myśli '{id}'."));
        }

        IReadOnlyList<ThoughtAtom> atoms = await atomRepository.GetByDumpIdAsync(id, cancellationToken);
        return Results.Ok(ApiContractMapper.ToDumpStatusResponse(dump, atoms));
    }

    private static async Task<IResult> GetRecentDumpsAsync(
        int? limit,
        IThoughtDumpRepository dumpRepository,
        IThoughtAtomRepository atomRepository,
        CancellationToken cancellationToken)
    {
        int effectiveLimit = Math.Clamp(limit ?? DefaultRecentLimit, 1, MaxRecentLimit);
        IReadOnlyList<ThoughtDump> dumps = await dumpRepository.GetRecentAsync(effectiveLimit, cancellationToken);

        List<DumpStatusResponse> responses = new(dumps.Count);
        foreach (ThoughtDump dump in dumps)
        {
            IReadOnlyList<ThoughtAtom> atoms = await atomRepository.GetByDumpIdAsync(dump.Id, cancellationToken);
            responses.Add(ApiContractMapper.ToDumpStatusResponse(dump, atoms));
        }

        return Results.Ok(responses);
    }

    private static IResult BuildAcceptedResponse(ThoughtDump dump, bool isDuplicate) =>
        Results.Accepted(
            $"/api/dumps/{dump.Id}",
            ApiContractMapper.ToCreateDumpResponse(dump, isDuplicate));

    private static Task PublishDumpQueuedAsync(
        IRealtimeEventPublisher eventPublisher,
        ThoughtDump dump,
        DateTimeOffset now,
        CancellationToken cancellationToken) =>
        eventPublisher.PublishAsync(
            new RealtimeEvent(
                SseEventTypes.DumpQueued,
                now,
                new
                {
                    dumpId = dump.Id,
                    clientGeneratedId = dump.ClientGeneratedId,
                    status = dump.Status.ToString(),
                    capturedAt = dump.CapturedAt
                }),
            cancellationToken);
}
