using System.Collections.Concurrent;
using System.Globalization;
using McpHostLib.Models;
using McpHostLib.Services;

namespace McpHostLibTests.Fakes
{
    /// <summary>
    /// 呼び出しを記録し、指定した結果を返すプラグインとの接続。<see cref="Exit"/> で異常終了させられる。
    /// </summary>
    internal sealed class FakePluginConnection : IPluginConnection
    {
        private readonly TaskCompletionSource<PluginFailureInfo> _completion = new TaskCompletionSource<PluginFailureInfo>(TaskCreationOptions.RunContinuationsAsynchronously);

        public IReadOnlyList<PluginTool> Tools { get; init; } = Array.Empty<PluginTool>();

        public IReadOnlyList<PluginPrompt> Prompts { get; init; } = Array.Empty<PluginPrompt>();

        public Task<PluginFailureInfo> Completion => _completion.Task;

        public bool IsDisposed { get; private set; }

        /// <summary>ツールの実行の処理（既定はツール名を返す）。</summary>
        public Func<string, IReadOnlyDictionary<string, object?>?, CancellationToken, Task<PluginToolResult>> OnCallTool { get; set; } =
            (name, args, token) => Task.FromResult(new PluginToolResult(name, false));

        public ConcurrentQueue<(string Name, IReadOnlyDictionary<string, object?>? Arguments, CultureInfo? Culture)> Calls { get; } = new();

        /// <summary>プロセスが終了したことにする。</summary>
        public void Exit(PluginFailureInfo info) => _completion.TrySetResult(info);

        public Task<PluginToolResult> CallToolAsync(string toolName, IReadOnlyDictionary<string, object?>? arguments, CultureInfo? culture, CancellationToken cancellationToken)
        {
            Calls.Enqueue((toolName, arguments, culture));
            return OnCallTool(toolName, arguments, cancellationToken);
        }

        public Task<string> GetPromptTextAsync(string promptName, CancellationToken cancellationToken) =>
            promptName == "missing" ? throw new InvalidOperationException("Request failed (remote): unknown\nsecond line") : Task.FromResult("prompt:" + promptName);

        public ValueTask DisposeAsync()
        {
            IsDisposed = true;
            _completion.TrySetResult(new PluginFailureInfo(null, 0, Array.Empty<string>()));
            return ValueTask.CompletedTask;
        }
    }

    /// <summary>
    /// 起動の結果を順に返す接続の作り方。登録した結果がなくなったら、新しい <see cref="FakePluginConnection"/> を返す。
    /// </summary>
    internal sealed class FakePluginConnectionFactory : IPluginConnectionFactory
    {
        private readonly ConcurrentDictionary<string, ConcurrentQueue<Func<CancellationToken, Task<IPluginConnection>>>> _behaviors = new();

        /// <summary>起動した（ConnectAsync を呼ばれた）プラグインの id の順。</summary>
        public ConcurrentQueue<string> Connects { get; } = new();

        /// <summary>作った接続（id ごと、作った順）。</summary>
        public ConcurrentDictionary<string, ConcurrentQueue<FakePluginConnection>> Connections { get; } = new();

        /// <summary>指定した id の次の起動の結果を登録する。</summary>
        public void Enqueue(string id, Func<CancellationToken, Task<IPluginConnection>> behavior) =>
            _behaviors.GetOrAdd(id, _ => new()).Enqueue(behavior);

        /// <summary>指定した id の次の起動を、失敗させる。</summary>
        public void EnqueueFailure(string id, string reason = "失敗", int? exitCode = 1) =>
            Enqueue(id, _ => Task.FromException<IPluginConnection>(
                new PluginStartException(new PluginFailureInfo(reason, exitCode, new[] { "stderr の行" }))));

        public FakePluginConnection? Latest(string id) =>
            Connections.TryGetValue(id, out ConcurrentQueue<FakePluginConnection>? list) ? list.LastOrDefault() : null;

        public async Task<IPluginConnection> ConnectAsync(PluginStartInfo startInfo, PluginHostOptions options, CultureInfo? culture, CancellationToken cancellationToken)
        {
            string id = startInfo.Manifest.Id;
            Connects.Enqueue(id);
            if (_behaviors.TryGetValue(id, out var queue) && queue.TryDequeue(out var behavior))
            {
                IPluginConnection result = await behavior(cancellationToken);
                if (result is FakePluginConnection fake)
                {
                    Connections.GetOrAdd(id, _ => new()).Enqueue(fake);
                }

                return result;
            }

            FakePluginConnection connection = new FakePluginConnection
            {
                Tools = new[] { new PluginTool("echo", "", default) },
            };
            Connections.GetOrAdd(id, _ => new()).Enqueue(connection);
            return connection;
        }
    }
}
