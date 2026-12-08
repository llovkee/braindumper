using Braindumper.Domain.Common;

namespace Braindumper.Domain.Adaptation;

public sealed record BehavioralEvent
{
    private BehavioralEvent(
        Guid id,
        BehavioralEventType eventType,
        DateTimeOffset occurredAt,
        Guid? relatedEntityId,
        string payloadJson)
    {
        Id = id;
        EventType = eventType;
        OccurredAt = occurredAt;
        RelatedEntityId = relatedEntityId;
        PayloadJson = payloadJson;
    }

    public Guid Id { get; }

    public BehavioralEventType EventType { get; }

    public DateTimeOffset OccurredAt { get; }

    public Guid? RelatedEntityId { get; }

    public string PayloadJson { get; }

    public static Result<BehavioralEvent> Create(
        BehavioralEventType eventType,
        DateTimeOffset occurredAt,
        Guid? relatedEntityId = null,
        string? payloadJson = null,
        Guid? id = null)
    {
        string normalizedPayload = string.IsNullOrWhiteSpace(payloadJson) ? "{}" : payloadJson.Trim();

        return Result<BehavioralEvent>.Success(
            new BehavioralEvent(id ?? Guid.NewGuid(), eventType, occurredAt, relatedEntityId, normalizedPayload));
    }
}
