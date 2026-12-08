namespace Braindumper.Application.Abstractions;

public interface IClock
{
    DateTimeOffset UtcNow { get; }
}
