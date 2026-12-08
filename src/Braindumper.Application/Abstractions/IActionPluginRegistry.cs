using Braindumper.Domain.Actions;

namespace Braindumper.Application.Abstractions;

public interface IActionPluginRegistry
{
    IActionPlugin? GetPlugin(ActionType actionType);

    IReadOnlyList<IActionPlugin> GetAllPlugins();
}
