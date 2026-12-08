namespace Braindumper.Domain.Actions;

public enum ActionType
{
    CreateCalendarEvent = 0,
    SendNotification = 1,
    RunLocalScript = 2,
    CallWebhook = 3,
    UpsertAdaptationRule = 4
}
