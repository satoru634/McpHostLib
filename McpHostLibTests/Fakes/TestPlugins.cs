using McpHostLib.Models;
using McpHostLib.Services;

namespace McpHostLibTests.Fakes
{
    /// <summary>
    /// テスト用のマニフェストと、状態の変化を記録する仕組み。
    /// </summary>
    internal static class TestPlugins
    {
        public static PluginManifest Manifest(string id, string? command = null, IReadOnlyList<string>? args = null, string? directory = null) =>
            new PluginManifest(id, id.ToUpperInvariant(), "1.0.0", "テスト", null, command ?? "cmd", args ?? Array.Empty<string>(),
                Array.Empty<PluginSettingDefinition>(), Array.Empty<PluginSlashCommandDefinition>(), directory ?? AppContext.BaseDirectory);

        public static PluginStartInfo Start(string id) => new PluginStartInfo(Manifest(id));
    }

    /// <summary>
    /// <see cref="IPluginHost.StateChanged"/> を記録し、条件を満たすまで待てるようにする。
    /// </summary>
    internal sealed class EventRecorder
    {
        private readonly List<PluginStateChangedEventArgs> _events = new List<PluginStateChangedEventArgs>();

        public EventRecorder(IPluginHost host)
        {
            host.StateChanged += (_, e) =>
            {
                lock (_events)
                {
                    _events.Add(e);
                }
            };
        }

        public IReadOnlyList<PluginStateChangedEventArgs> Events
        {
            get
            {
                lock (_events)
                {
                    return _events.ToArray();
                }
            }
        }

        public IReadOnlyList<PluginEventKind> Kinds(string id) => Events.Where(e => e.PluginId == id).Select(e => e.Kind).ToArray();

        /// <summary>条件を満たすまで待つ（満たさなければ失敗にする）。</summary>
        public async Task WaitUntilAsync(Func<IReadOnlyList<PluginStateChangedEventArgs>, bool> condition, int timeoutMilliseconds = 10000)
        {
            DateTime limit = DateTime.UtcNow.AddMilliseconds(timeoutMilliseconds);
            while (!condition(Events))
            {
                if (DateTime.UtcNow > limit)
                {
                    Assert.Fail("条件を満たしませんでした。記録: " + string.Join(", ", Events.Select(e => $"{e.PluginId}:{e.Kind}")));
                }

                await Task.Delay(10);
            }
        }
    }
}
