using System.Text.Json;
using Braindumper.Api.Infrastructure;
using Braindumper.Api.Mapping;
using Braindumper.Application.Abstractions;
using Braindumper.Application.Contracts;
using Braindumper.Domain.Adaptation;
using Braindumper.Domain.Common;
using Braindumper.Domain.Thoughts;

namespace Braindumper.Api.Endpoints;

internal static class SurfaceEndpoints
{
    public static IEndpointRouteBuilder MapSurfaceEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/api/surface", GetSurfaceAsync);

        RouteGroupBuilder atoms = endpoints.MapGroup("/api/atoms");
        atoms.MapPost("/{id:guid}/complete", CompleteAtomAsync);
        atoms.MapPost("/{id:guid}/defer", DeferAtomAsync);
        atoms.MapPost("/{id:guid}/archive", ArchiveAtomAsync);
        atoms.MapPost("/{id:guid}/review", ReviewAtomAsync);

        return endpoints;
    }

    private static async Task<IResult> GetSurfaceAsync(
        EnergyLevel? energy,
        int? maxItems,
        ISurfacingEngine surfacingEngine,
        CancellationToken cancellationToken)
    {
        SurfacingPlan plan = await surfacingEngine.BuildSurfacePlanAsync(energy, maxItems, cancellationToken);
        return Results.Ok(ApiContractMapper.ToSurfaceResponse(plan));
    }

    private static Task<IResult> CompleteAtomAsync(
        Guid id,
        IThoughtAtomRepository atomRepository,
        IUserProfileRepository profileRepository,
        IRealtimeEventPublisher eventPublisher,
        IClock clock,
        CancellationToken cancellationToken) =>
        ExecuteAtomTransitionAsync(
            id,
            atomRepository,
            profileRepository,
            eventPublisher,
            clock,
            (atom, now) => atom.Complete(now),
            BehavioralEventType.AtomCompleted,
            atom => JsonSerializer.Serialize(new { title = atom.Title, tags = atom.Tags, kind = atom.Kind.ToString() }),
            cancellationToken);

    private static Task<IResult> DeferAtomAsync(
        Guid id,
        DeferAtomRequest? request,
        IThoughtAtomRepository atomRepository,
        IUserProfileRepository profileRepository,
        IRealtimeEventPublisher eventPublisher,
        IClock clock,
        CancellationToken cancellationToken) =>
        ExecuteAtomTransitionAsync(
            id,
            atomRepository,
            profileRepository,
            eventPublisher,
            clock,
            (atom, now) => atom.Defer(now, request?.DeferredUntil),
            BehavioralEventType.AtomDeferred,
            atom => JsonSerializer.Serialize(new
            {
                topic = atom.Title,
                tags = atom.Tags,
                deferCount = atom.DeferCount,
                deferredUntil = atom.DeferredUntil
            }),
            cancellationToken);

    private static Task<IResult> ArchiveAtomAsync(
        Guid id,
        IThoughtAtomRepository atomRepository,
        IUserProfileRepository profileRepository,
        IRealtimeEventPublisher eventPublisher,
        IClock clock,
        CancellationToken cancellationToken) =>
        ExecuteAtomTransitionAsync(
            id,
            atomRepository,
            profileRepository,
            eventPublisher,
            clock,
            (atom, now) => atom.Archive(now),
            BehavioralEventType.AtomArchived,
            atom => JsonSerializer.Serialize(new { title = atom.Title, tags = atom.Tags }),
            cancellationToken);

    private static Task<IResult> ReviewAtomAsync(
        Guid id,
        ReviewAtomRequest request,
        IThoughtAtomRepository atomRepository,
        IUserProfileRepository profileRepository,
        IRealtimeEventPublisher eventPublisher,
        IClock clock,
        CancellationToken cancellationToken) =>
        ExecuteAtomTransitionAsync(
            id,
            atomRepository,
            profileRepository,
            eventPublisher,
            clock,
            (atom, now) => atom.ApplyReview(request.Quality, now),
            BehavioralEventType.AtomReviewed,
            atom => JsonSerializer.Serialize(new
            {
                quality = request.Quality,
                nextReviewAt = atom.SpacedRepetition?.NextReviewAt,
                repetitions = atom.SpacedRepetition?.Repetitions
            }),
            cancellationToken);

    private static async Task<IResult> ExecuteAtomTransitionAsync(
        Guid atomId,
        IThoughtAtomRepository atomRepository,
        IUserProfileRepository profileRepository,
        IRealtimeEventPublisher eventPublisher,
        IClock clock,
        Func<ThoughtAtom, DateTimeOffset, Result> transition,
        BehavioralEventType eventType,
        Func<ThoughtAtom, string> payloadFactory,
        CancellationToken cancellationToken)
    {
        ThoughtAtom? atom = await atomRepository.GetByIdAsync(atomId, cancellationToken);
        if (atom is null)
        {
            return ApiResultMapper.ToProblem(
                Error.NotFound("thought_atom.not_found", $"ThoughtAtom '{atomId}' was not found."));
        }

        DateTimeOffset now = clock.UtcNow;
        Result transitionResult = transition(atom, now);
        if (transitionResult.IsFailure)
        {
            return ApiResultMapper.ToProblem(transitionResult.Error);
        }

        Result saveResult = await atomRepository.UpsertAsync(atom, cancellationToken);
        if (saveResult.IsFailure)
        {
            return ApiResultMapper.ToProblem(saveResult.Error);
        }

        await RecordAtomEventAndNotifyAsync(profileRepository, eventPublisher, atom, eventType, payloadFactory(atom), now, cancellationToken);
        return Results.Ok(ApiContractMapper.ToAtomActionResponse(atom));
    }

    private static async Task RecordAtomEventAndNotifyAsync(
        IUserProfileRepository profileRepository,
        IRealtimeEventPublisher eventPublisher,
        ThoughtAtom atom,
        BehavioralEventType eventType,
        string payloadJson,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        Result<BehavioralEvent> behavioralEvent = BehavioralEvent.Create(eventType, now, atom.Id, payloadJson);
        if (behavioralEvent.IsSuccess)
        {
            await profileRepository.AppendEventAsync(behavioralEvent.Value, cancellationToken);
        }

        await eventPublisher.PublishAsync(
            new RealtimeEvent(
                SseEventTypes.SurfaceRefreshed,
                now,
                new { reason = eventType.ToString(), atomId = atom.Id }),
            cancellationToken);
    }
}
