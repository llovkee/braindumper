using Braindumper.Application.Abstractions;
using Braindumper.Domain.Actions;

namespace Braindumper.Infrastructure.Actions;

public sealed class ActionPluginRegistry : IActionPluginRegistry
{
    private readonly Dictionary<ActionType, IActionPlugin> _pluginsByType;
    private readonly IReadOnlyList<IActionPlugin> _allPlugins;

    public ActionPluginRegistry(IEnumerable<IActionPlugin> plugins)
    {
        ArgumentNullException.ThrowIfNull(plugins);

        Dictionary<ActionType, IActionPlugin> map = [];
        foreach (IActionPlugin plugin in plugins)
        {
            ArgumentNullException.ThrowIfNull(plugin);
            if (!map.TryAdd(plugin.ActionType, plugin))
            {
                throw new InvalidOperationException(
                    $"Duplicate action plugin registered for ActionType '{plugin.ActionType}'.");
            }
        }

        _pluginsByType = map;
        _allPlugins = [.. map.Values];
    }

    public IActionPlugin? GetPlugin(ActionType actionType) =>
        _pluginsByType.GetValueOrDefault(actionType);

    public IReadOnlyList<IActionPlugin> GetAllPlugins() => _allPlugins;
}
