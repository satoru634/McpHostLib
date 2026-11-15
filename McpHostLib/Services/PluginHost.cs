using System.Globalization;
using System.Text.Json;
using McpHostLib.Models;
using McpHostLib.Resources;

namespace McpHostLib.Services
{
    /// <summary>
    /// <see cref="IPluginHost"/> の実装。プラグインごとに、起動 → 終了の監視 → 起動し直し、を繰り返す処理を動かす。
    /// </summary>
    public sealed class PluginHost : IPluginHost
    {
        private readonly PluginHostOptions _options;
        private readonly IPluginConnectionFactory _factory;

        /// <summary>起動・停止を 1 つずつ行うためのロック。</summary>
        private readonly SemaphoreSlim _lifecycleLock = new SemaphoreSlim(1, 1);

        /// <summary>動かしているプラグインの一覧（停止している間は null）。参照の読み書きは <see cref="_sessionLock"/> で保護する。</summary>
        private Session? _session;
        private readonly object _sessionLock = new object();
        private volatile CultureInfo? _culture;

        /// <summary>
        /// MCP の SDK でプラグインを起動するホストを作る。
        /// </summary>
        /// <param name="options">動作の設定（null の場合は既定値）</param>
        public PluginHost(PluginHostOptions? options = null)
            : this(options, new McpPluginConnectionFactory())
        {
        }

        /// <summary>
        /// 接続の作り方を指定して初期化する（テスト用）。
        /// </summary>
        internal PluginHost(PluginHostOptions? options, IPluginConnectionFactory factory)
        {
            _options = options ?? new PluginHostOptions();
            _factory = factory;
        }

        /// <inheritdoc />
        public CultureInfo? Culture
        {
            get => _culture;
            set => _culture = value;
        }

        /// <inheritdoc />
        public event EventHandler<PluginStateChangedEventArgs>? StateChanged;

        /// <inheritdoc />
        public IReadOnlyList<PluginStatus> GetPlugins()
        {
            Session? session;
            lock (_sessionLock)
            {
                session = _session;
            }

            return session?.Runners.Select(r => r.GetStatus()).ToArray() ?? Array.Empty<PluginStatus>();
        }

        /// <inheritdoc />
        public async Task StartAsync(IEnumerable<PluginStartInfo> plugins, CancellationToken cancellationToken = default)
        {
            List<PluginStartInfo> list = plugins.ToList();
            List<string> duplicates = list.GroupBy(p => p.Manifest.Id, StringComparer.Ordinal).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
            if (duplicates.Count > 0)
            {
                throw new ArgumentException($"Duplicate plugin id: {string.Join(", ", duplicates)}", nameof(plugins));
            }

            Session session;
            await _lifecycleLock.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                await StopCoreAsync().ConfigureAwait(false);

                session = new Session(list.Select(p => new PluginRunner(this, p)).ToList());
                lock (_sessionLock)
                {
                    _session = session;
                }

                foreach (PluginRunner runner in session.Runners)
                {
                    runner.Start(session.Stop.Token);
                }
            }
            finally
            {
                _lifecycleLock.Release();
            }

            await Task.WhenAll(session.Runners.Select(r => r.FirstAttempt)).WaitAsync(cancellationToken).ConfigureAwait(false);
        }

        /// <inheritdoc />
        public async Task StopAsync()
        {
            await _lifecycleLock.WaitAsync().ConfigureAwait(false);
            try
            {
                await StopCoreAsync().ConfigureAwait(false);
            }
            finally
            {
                _lifecycleLock.Release();
            }
        }

        /// <inheritdoc />
        public async Task<PluginToolResult> CallToolAsync(string pluginId, string toolName, JsonElement arguments, CancellationToken cancellationToken = default)
        {
            (PluginRunner runner, IPluginConnection connection) = GetRunningConnection(pluginId);
            CultureInfo? culture = Culture;
            if (arguments.ValueKind is not (JsonValueKind.Undefined or JsonValueKind.Null or JsonValueKind.Object))
            {
                throw new McpHostException(
                    McpHostErrorKind.RequestFailed,
                    LibStrings.Format("Error_ToolCallFailed", culture, runner.Name, toolName, LibStrings.Get("Error_ArgumentsNotObject", culture)));
            }

            Dictionary<string, object?>? args = arguments.ValueKind == JsonValueKind.Object
                ? arguments.EnumerateObject().ToDictionary(p => p.Name, p => (object?)p.Value.Clone())
                : null;
            try
            {
                return await connection.CallToolAsync(toolName, args, culture, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                throw new McpHostException(
                    McpHostErrorKind.RequestFailed,
                    LibStrings.Format("Error_ToolCallFailed", culture, runner.Name, toolName, McpPluginConnectionFactory.FirstLine(ex.Message)),
                    ex);
            }
        }

        /// <inheritdoc />
        public async Task<string> GetPromptTextAsync(string pluginId, string promptName, CancellationToken cancellationToken = default)
        {
            (PluginRunner runner, IPluginConnection connection) = GetRunningConnection(pluginId);
            try
            {
                return await connection.GetPromptTextAsync(promptName, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                throw new McpHostException(
                    McpHostErrorKind.RequestFailed,
                    LibStrings.Format("Error_PromptFailed", Culture, runner.Name, promptName, McpPluginConnectionFactory.FirstLine(ex.Message)),
                    ex);
            }
        }

        /// <inheritdoc />
        public async ValueTask DisposeAsync()
        {
            await StopAsync().ConfigureAwait(false);
        }

        /// <summary>
        /// 動いているプラグインの接続を返す。動いていなければ <see cref="McpHostErrorKind.NotRunning"/> の例外を送出する。
        /// </summary>
        private (PluginRunner Runner, IPluginConnection Connection) GetRunningConnection(string pluginId)
        {
            Session? session;
            lock (_sessionLock)
            {
                session = _session;
            }

            PluginRunner? runner = session?.Runners.FirstOrDefault(r => r.Id == pluginId);
            IPluginConnection? connection = runner?.GetConnection();
            if (runner == null || connection == null)
            {
                throw new McpHostException(McpHostErrorKind.NotRunning, LibStrings.Format("Error_NotRunning", Culture, runner?.Name ?? pluginId));
            }

            return (runner, connection);
        }

        /// <summary>
        /// 動いているプラグインをすべて停止する（<see cref="_lifecycleLock"/> の中で呼ぶ）。
        /// </summary>
        private async Task StopCoreAsync()
        {
            Session? session;
            lock (_sessionLock)
            {
                session = _session;
                _session = null;
            }

            if (session == null)
            {
                return;
            }

            session.Stop.Cancel();
            List<(PluginRunner Runner, IPluginConnection Connection)> running = session.Runners
                .Select(r => (Runner: r, Connection: r.TakeConnection()))
                .Where(p => p.Connection != null)
                .Select(p => (p.Runner, p.Connection!))
                .ToList();
            await Task.WhenAll(running.Select(p => McpPluginConnectionFactory.DisposeQuietlyAsync(p.Connection))).ConfigureAwait(false);
            await Task.WhenAll(session.Runners.Select(r => r.Completion)).ConfigureAwait(false);
            session.Stop.Dispose();

            foreach ((PluginRunner runner, _) in running)
            {
                Raise(runner, PluginEventKind.Stopped, PluginState.Stopped, LibStrings.Format("Plugin_Stopped", Culture, runner.Name), null);
            }
        }

        private void Raise(PluginRunner runner, PluginEventKind kind, PluginState state, string message, string? detail)
        {
            EventHandler<PluginStateChangedEventArgs>? handlers = StateChanged;
            if (handlers == null)
            {
                return;
            }

            PluginStateChangedEventArgs args = new PluginStateChangedEventArgs(runner.Id, runner.Name, kind, state, message, detail);
            foreach (EventHandler<PluginStateChangedEventArgs> handler in handlers.GetInvocationList().Cast<EventHandler<PluginStateChangedEventArgs>>())
            {
                try
                {
                    handler(this, args);
                }
                catch (Exception)
                {
                    // 通知を受けた側の失敗で、ほかの通知先とプラグインの監視を止めない
                }
            }
        }

        /// <summary>
        /// 1 回の <see cref="StartAsync"/> で動かすプラグインの一覧と、それらを止めるトークン。
        /// </summary>
        private sealed class Session
        {
            public Session(IReadOnlyList<PluginRunner> runners)
            {
                Runners = runners;
            }

            public IReadOnlyList<PluginRunner> Runners { get; }

            public CancellationTokenSource Stop { get; } = new CancellationTokenSource();
        }

        /// <summary>
        /// プラグイン 1 つの、起動 → 終了の監視 → 起動し直し、を繰り返す処理。
        /// </summary>
        private sealed class PluginRunner
        {
            private readonly PluginHost _host;
            private readonly PluginStartInfo _startInfo;
            private readonly object _lock = new object();
            private readonly TaskCompletionSource _firstAttempt = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            private PluginState _state = PluginState.Starting;
            private IPluginConnection? _connection;
            private int _restartCount;

            public PluginRunner(PluginHost host, PluginStartInfo startInfo)
            {
                _host = host;
                _startInfo = startInfo;
            }

            public string Id => _startInfo.Manifest.Id;

            public string Name => _startInfo.Manifest.Name;

            /// <summary>最初の起動が終わった（成功・失敗・中断）ときに完了する。</summary>
            public Task FirstAttempt => _firstAttempt.Task;

            /// <summary>繰り返しの処理が終わったときに完了する。</summary>
            public Task Completion { get; private set; } = Task.CompletedTask;

            public void Start(CancellationToken stop)
            {
                Completion = Task.Run(() => RunAsync(stop));
            }

            public PluginStatus GetStatus()
            {
                lock (_lock)
                {
                    return new PluginStatus(
                        Id,
                        Name,
                        _state,
                        _connection?.Tools ?? Array.Empty<PluginTool>(),
                        _connection?.Prompts ?? Array.Empty<PluginPrompt>(),
                        _restartCount);
                }
            }

            public IPluginConnection? GetConnection()
            {
                lock (_lock)
                {
                    return _state == PluginState.Running ? _connection : null;
                }
            }

            /// <summary>停止のときに、接続を取り出す（以後、この処理からは使わない）。</summary>
            public IPluginConnection? TakeConnection()
            {
                lock (_lock)
                {
                    IPluginConnection? connection = _connection;
                    _connection = null;
                    _state = PluginState.Stopped;
                    return connection;
                }
            }

            private async Task RunAsync(CancellationToken stop)
            {
                try
                {
                    while (!stop.IsCancellationRequested)
                    {
                        PluginFailureInfo failure;
                        IPluginConnection? connection = null;
                        try
                        {
                            connection = await _host._factory.ConnectAsync(_startInfo, _host._options, _host.Culture, stop).ConfigureAwait(false);
                        }
                        catch (OperationCanceledException) when (stop.IsCancellationRequested)
                        {
                            return;
                        }
                        catch (PluginStartException ex)
                        {
                            failure = ex.Info;
                            NotifyFailure(PluginEventKind.StartFailed, "Plugin_StartFailed", failure);
                            if (!await WaitToRestartAsync(stop).ConfigureAwait(false))
                            {
                                return;
                            }

                            continue;
                        }
                        catch (Exception ex)
                        {
                            failure = new PluginFailureInfo(McpPluginConnectionFactory.FirstLine(ex.Message), null, Array.Empty<string>());
                            NotifyFailure(PluginEventKind.StartFailed, "Plugin_StartFailed", failure);
                            if (!await WaitToRestartAsync(stop).ConfigureAwait(false))
                            {
                                return;
                            }

                            continue;
                        }

                        bool stored;
                        lock (_lock)
                        {
                            // 停止は、トークンを取り消してから接続を取り出す。取り消しの後であれば、接続は自分で閉じる
                            stored = !stop.IsCancellationRequested;
                            if (stored)
                            {
                                _connection = connection;
                                _state = PluginState.Running;
                            }
                        }

                        if (!stored)
                        {
                            await McpPluginConnectionFactory.DisposeQuietlyAsync(connection).ConfigureAwait(false);
                            return;
                        }

                        _host.Raise(this, PluginEventKind.Started, PluginState.Running,
                            LibStrings.Format("Plugin_Started", _host.Culture, Name, connection.Tools.Count, connection.Prompts.Count), null);
                        _firstAttempt.TrySetResult();

                        await Task.WhenAny(connection.Completion, Task.Delay(Timeout.Infinite, stop)).ConfigureAwait(false);
                        if (stop.IsCancellationRequested)
                        {
                            // 接続は StopCoreAsync が閉じる
                            return;
                        }

                        failure = await connection.Completion.ConfigureAwait(false);
                        lock (_lock)
                        {
                            if (_connection == connection)
                            {
                                _connection = null;
                            }
                        }

                        await McpPluginConnectionFactory.DisposeQuietlyAsync(connection).ConfigureAwait(false);
                        NotifyFailure(PluginEventKind.Exited, "Plugin_Exited", failure);
                        if (!await WaitToRestartAsync(stop).ConfigureAwait(false))
                        {
                            return;
                        }
                    }
                }
                finally
                {
                    _firstAttempt.TrySetResult();
                }
            }

            /// <summary>
            /// 起動の失敗・異常終了を通知する（変化した後の状態は、起動し直せるなら待ち、上限に達していれば使えない）。
            /// </summary>
            private void NotifyFailure(PluginEventKind kind, string messageKey, PluginFailureInfo failure)
            {
                PluginState state;
                lock (_lock)
                {
                    _state = _restartCount >= _host._options.MaxRestarts ? PluginState.Failed : PluginState.WaitingToRestart;
                    state = _state;
                }

                CultureInfo? culture = _host.Culture;
                _host.Raise(this, kind, state, LibStrings.Format(messageKey, culture, Name), failure.Format(culture));
            }

            /// <summary>
            /// 起動し直す前に待つ。上限に達した・停止を指示された場合は false を返す。
            /// </summary>
            private async Task<bool> WaitToRestartAsync(CancellationToken stop)
            {
                int attempt;
                lock (_lock)
                {
                    if (stop.IsCancellationRequested)
                    {
                        return false;
                    }

                    if (_restartCount >= _host._options.MaxRestarts)
                    {
                        _state = PluginState.Failed;
                        attempt = -1;
                    }
                    else
                    {
                        _restartCount++;
                        attempt = _restartCount;
                        _state = PluginState.WaitingToRestart;
                    }
                }

                CultureInfo? culture = _host.Culture;
                if (attempt < 0)
                {
                    _host.Raise(this, PluginEventKind.GaveUp, PluginState.Failed,
                        LibStrings.Format("Plugin_GaveUp", culture, Name, _host._options.MaxRestarts), null);
                    _firstAttempt.TrySetResult();
                    return false;
                }

                _host.Raise(this, PluginEventKind.Restarting, PluginState.WaitingToRestart,
                    LibStrings.Format("Plugin_Restarting", culture, Name, attempt, _host._options.MaxRestarts), null);

                // 最初の起動に失敗した場合は、起動し直すかどうかを通知してから StartAsync を戻す
                _firstAttempt.TrySetResult();
                try
                {
                    await Task.Delay(_host._options.RestartDelay, stop).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    return false;
                }

                lock (_lock)
                {
                    if (stop.IsCancellationRequested)
                    {
                        return false;
                    }

                    _state = PluginState.Starting;
                }

                return true;
            }
        }
    }
}
