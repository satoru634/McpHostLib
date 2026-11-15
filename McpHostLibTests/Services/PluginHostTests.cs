using System.Globalization;
using System.Text.Json;
using McpHostLib;
using McpHostLib.Models;
using McpHostLib.Services;
using McpHostLibTests.Fakes;

namespace McpHostLibTests.Services
{
    public class PluginHostTests
    {
        private static readonly CultureInfo English = CultureInfo.GetCultureInfo("en");
        private static CancellationToken Ct => TestContext.Current.CancellationToken;

        private readonly FakePluginConnectionFactory _factory = new FakePluginConnectionFactory();

        private PluginHost CreateHost(int maxRestarts = 3, TimeSpan? restartDelay = null) =>
            new PluginHost(new PluginHostOptions { MaxRestarts = maxRestarts, RestartDelay = restartDelay ?? TimeSpan.Zero }, _factory);

        private static JsonElement Json(string json) => JsonDocument.Parse(json).RootElement.Clone();

        [Fact]
        public async Task StartAsync_StartsAllPlugins()
        {
            await using PluginHost host = CreateHost();
            EventRecorder recorder = new EventRecorder(host);

            await host.StartAsync(new[] { TestPlugins.Start("b"), TestPlugins.Start("a") }, Ct);

            IReadOnlyList<PluginStatus> plugins = host.GetPlugins();
            Assert.Equal(new[] { "b", "a" }, plugins.Select(p => p.Id));
            Assert.All(plugins, p => Assert.Equal(PluginState.Running, p.State));
            Assert.Equal("B", plugins[0].Name);
            Assert.Equal("echo", Assert.Single(plugins[0].Tools).Name);
            Assert.Equal(0, plugins[0].RestartCount);

            PluginStateChangedEventArgs started = Assert.Single(recorder.Events, e => e.PluginId == "a");
            Assert.Equal(PluginEventKind.Started, started.Kind);
            Assert.Equal(PluginState.Running, started.State);
            Assert.Equal("A", started.PluginName);
            Assert.Equal("プラグイン「A」を起動しました（ツール 1 個・プロンプト 0 個）。", started.Message);
            Assert.Null(started.Detail);
        }

        [Fact]
        public async Task StartAsync_WaitsForFirstAttemptOfEveryPlugin()
        {
            await using PluginHost host = CreateHost();
            TaskCompletionSource<IPluginConnection> slow = new TaskCompletionSource<IPluginConnection>();
            _factory.Enqueue("slow", _ => slow.Task);

            Task start = host.StartAsync(new[] { TestPlugins.Start("fast"), TestPlugins.Start("slow") }, Ct);
            await Task.Delay(100, Ct);

            Assert.False(start.IsCompleted);
            Assert.Equal(PluginState.Starting, host.GetPlugins().Single(p => p.Id == "slow").State);

            slow.SetResult(new FakePluginConnection());
            await start;
            Assert.All(host.GetPlugins(), p => Assert.Equal(PluginState.Running, p.State));
        }

        [Fact]
        public async Task StartAsync_FirstAttemptFails_ReturnsAndKeepsRestarting()
        {
            await using PluginHost host = CreateHost(restartDelay: TimeSpan.FromMilliseconds(200));
            EventRecorder recorder = new EventRecorder(host);
            _factory.EnqueueFailure("a");

            await host.StartAsync(new[] { TestPlugins.Start("a") }, Ct);

            Assert.Equal(new[] { PluginEventKind.StartFailed, PluginEventKind.Restarting }, recorder.Kinds("a"));
            Assert.Equal(PluginState.WaitingToRestart, host.GetPlugins()[0].State);

            await recorder.WaitUntilAsync(e => e.Any(x => x.Kind == PluginEventKind.Started));
            PluginStatus status = host.GetPlugins()[0];
            Assert.Equal(PluginState.Running, status.State);
            Assert.Equal(1, status.RestartCount);
        }

        [Fact]
        public async Task StartFailed_RestartsUpToMax_ThenGivesUp()
        {
            await using PluginHost host = CreateHost(maxRestarts: 3);
            EventRecorder recorder = new EventRecorder(host);
            for (int i = 0; i < 4; i++)
            {
                _factory.EnqueueFailure("a", reason: "コマンドが見つかりません", exitCode: 2);
            }

            await host.StartAsync(new[] { TestPlugins.Start("a") }, Ct);
            await recorder.WaitUntilAsync(e => e.Any(x => x.Kind == PluginEventKind.GaveUp));

            Assert.Equal(
                new[]
                {
                    PluginEventKind.StartFailed, PluginEventKind.Restarting,
                    PluginEventKind.StartFailed, PluginEventKind.Restarting,
                    PluginEventKind.StartFailed, PluginEventKind.Restarting,
                    PluginEventKind.StartFailed, PluginEventKind.GaveUp,
                },
                recorder.Kinds("a"));
            Assert.Equal(4, _factory.Connects.Count);
            Assert.Equal(PluginState.Failed, host.GetPlugins()[0].State);
            Assert.Equal(3, host.GetPlugins()[0].RestartCount);

            IReadOnlyList<PluginStateChangedEventArgs> events = recorder.Events;
            Assert.Equal("プラグイン「A」を起動できませんでした。", events[0].Message);
            Assert.Equal("コマンドが見つかりません\n終了コード: 2\n標準エラーの最後の出力:\nstderr の行", events[0].Detail);
            Assert.Equal(PluginState.WaitingToRestart, events[0].State);
            Assert.Equal("プラグイン「A」を起動し直します（1/3 回目）。", events[1].Message);
            Assert.Equal("プラグイン「A」を起動し直します（3/3 回目）。", events[5].Message);
            Assert.Equal(PluginState.Failed, events[6].State);
            Assert.Equal("プラグイン「A」は、3 回起動し直しても起動できなかったため、ボットを停止するまで使えません。", events[7].Message);
            Assert.Equal(PluginState.Failed, events[7].State);

            // 使えなくなったプラグインのツールは実行できない
            McpHostException ex = await Assert.ThrowsAsync<McpHostException>(() => host.CallToolAsync("a", "echo", default, Ct));
            Assert.Equal(McpHostErrorKind.NotRunning, ex.Kind);
            Assert.Equal("プラグイン「A」は動いていません。", ex.Message);
        }

        [Fact]
        public async Task MaxRestartsZero_GivesUpAfterFirstFailure()
        {
            await using PluginHost host = CreateHost(maxRestarts: 0);
            EventRecorder recorder = new EventRecorder(host);
            _factory.EnqueueFailure("a");

            await host.StartAsync(new[] { TestPlugins.Start("a") }, Ct);

            Assert.Equal(new[] { PluginEventKind.StartFailed, PluginEventKind.GaveUp }, recorder.Kinds("a"));
        }

        [Fact]
        public async Task Exited_RestartsAndDisposesOldConnection()
        {
            await using PluginHost host = CreateHost();
            EventRecorder recorder = new EventRecorder(host);
            await host.StartAsync(new[] { TestPlugins.Start("a") }, Ct);
            FakePluginConnection first = _factory.Latest("a")!;

            first.Exit(new PluginFailureInfo(null, 5, new[] { "crash" }));
            await recorder.WaitUntilAsync(e => e.Count(x => x.Kind == PluginEventKind.Started) == 2);

            Assert.Equal(new[] { PluginEventKind.Started, PluginEventKind.Exited, PluginEventKind.Restarting, PluginEventKind.Started }, recorder.Kinds("a"));
            PluginStateChangedEventArgs exited = recorder.Events[1];
            Assert.Equal("プラグイン「A」が終了しました。", exited.Message);
            Assert.Equal("プラグインのプロセスが終了しました。\n終了コード: 5\n標準エラーの最後の出力:\ncrash", exited.Detail);
            Assert.True(first.IsDisposed);
            Assert.NotSame(first, _factory.Latest("a"));
            Assert.Equal(1, host.GetPlugins()[0].RestartCount);
        }

        [Fact]
        public async Task RestartCount_SharedBetweenExitsAndStartFailures()
        {
            await using PluginHost host = CreateHost(maxRestarts: 2);
            EventRecorder recorder = new EventRecorder(host);
            await host.StartAsync(new[] { TestPlugins.Start("a") }, Ct);

            _factory.EnqueueFailure("a");
            _factory.Latest("a")!.Exit(new PluginFailureInfo(null, 1, Array.Empty<string>()));
            await recorder.WaitUntilAsync(e => e.Count(x => x.Kind == PluginEventKind.Started) == 2);
            _factory.Latest("a")!.Exit(new PluginFailureInfo(null, 1, Array.Empty<string>()));
            await recorder.WaitUntilAsync(e => e.Any(x => x.Kind == PluginEventKind.GaveUp));

            Assert.Equal(
                new[]
                {
                    PluginEventKind.Started, PluginEventKind.Exited, PluginEventKind.Restarting,
                    PluginEventKind.StartFailed, PluginEventKind.Restarting, PluginEventKind.Started,
                    PluginEventKind.Exited, PluginEventKind.GaveUp,
                },
                recorder.Kinds("a"));
        }

        [Fact]
        public async Task StopAsync_DisposesConnections_AndRaisesStoppedForRunningPlugins()
        {
            PluginHost host = CreateHost(maxRestarts: 0);
            EventRecorder recorder = new EventRecorder(host);
            _factory.EnqueueFailure("broken");
            await host.StartAsync(new[] { TestPlugins.Start("a"), TestPlugins.Start("broken") }, Ct);
            FakePluginConnection connection = _factory.Latest("a")!;

            await host.StopAsync();

            Assert.True(connection.IsDisposed);
            Assert.Empty(host.GetPlugins());
            Assert.Equal(new[] { PluginEventKind.Started, PluginEventKind.Stopped }, recorder.Kinds("a"));
            PluginStateChangedEventArgs stopped = recorder.Events.Last();
            Assert.Equal("プラグイン「A」を停止しました。", stopped.Message);
            Assert.Equal(PluginState.Stopped, stopped.State);
            Assert.DoesNotContain(PluginEventKind.Stopped, recorder.Kinds("broken"));

            // 停止のときの接続の終了は、異常終了として扱わない
            await Task.Delay(100, Ct);
            Assert.DoesNotContain(PluginEventKind.Exited, recorder.Kinds("a"));

            McpHostException ex = await Assert.ThrowsAsync<McpHostException>(() => host.CallToolAsync("a", "echo", default, Ct));
            Assert.Equal("プラグイン「a」は動いていません。", ex.Message);
        }

        [Fact]
        public async Task StopAsync_WhileWaitingToRestart_DoesNotRestart()
        {
            PluginHost host = CreateHost(restartDelay: TimeSpan.FromHours(1));
            _factory.EnqueueFailure("a");
            await host.StartAsync(new[] { TestPlugins.Start("a") }, Ct);

            Task stop = host.StopAsync();

            Assert.Same(stop, await Task.WhenAny(stop, Task.Delay(5000, Ct)));
            Assert.Single(_factory.Connects);
        }

        [Fact]
        public async Task StopAsync_WhileConnecting_CancelsAndDisposesLateConnection()
        {
            PluginHost host = CreateHost();
            EventRecorder recorder = new EventRecorder(host);
            FakePluginConnection late = new FakePluginConnection();
            TaskCompletionSource connecting = new TaskCompletionSource();
            _factory.Enqueue("a", async token =>
            {
                connecting.SetResult();
                // 中断に応じずに、遅れて接続を返す
                await Task.Delay(300, CancellationToken.None);
                return late;
            });
            Task start = host.StartAsync(new[] { TestPlugins.Start("a") }, Ct);
            await connecting.Task;

            await host.StopAsync();
            await start;

            Assert.True(late.IsDisposed);
            Assert.Empty(recorder.Events);
        }

        [Fact]
        public async Task StopAsync_NotStarted_DoesNothing()
        {
            PluginHost host = CreateHost();

            await host.StopAsync();

            Assert.Empty(host.GetPlugins());
        }

        [Fact]
        public async Task StartAsync_Again_StopsPreviousAndResetsRestartCount()
        {
            await using PluginHost host = CreateHost(maxRestarts: 1);
            EventRecorder recorder = new EventRecorder(host);
            _factory.EnqueueFailure("a");
            _factory.EnqueueFailure("a");
            await host.StartAsync(new[] { TestPlugins.Start("a") }, Ct);
            await recorder.WaitUntilAsync(e => e.Any(x => x.Kind == PluginEventKind.GaveUp));

            await host.StartAsync(new[] { TestPlugins.Start("a"), TestPlugins.Start("b") }, Ct);

            Assert.Equal(new[] { "a", "b" }, host.GetPlugins().Select(p => p.Id));
            Assert.All(host.GetPlugins(), p => Assert.Equal(PluginState.Running, p.State));
            Assert.Equal(0, host.GetPlugins()[0].RestartCount);
        }

        [Fact]
        public async Task StartAsync_DuplicateIds_Throws()
        {
            await using PluginHost host = CreateHost();

            await Assert.ThrowsAsync<ArgumentException>(() => host.StartAsync(new[] { TestPlugins.Start("a"), TestPlugins.Start("a") }, Ct));
            Assert.Empty(_factory.Connects);
        }

        [Fact]
        public async Task StartAsync_Empty_NoPlugins()
        {
            await using PluginHost host = CreateHost();

            await host.StartAsync(Array.Empty<PluginStartInfo>(), Ct);

            Assert.Empty(host.GetPlugins());
        }

        [Fact]
        public async Task CallToolAsync_PassesNameArgumentsAndCulture()
        {
            await using PluginHost host = CreateHost();
            host.Culture = English;
            await host.StartAsync(new[] { TestPlugins.Start("a") }, Ct);
            FakePluginConnection connection = _factory.Latest("a")!;
            connection.OnCallTool = (name, args, token) => Task.FromResult(new PluginToolResult("晴れ", true));

            PluginToolResult result = await host.CallToolAsync("a", "get_weather", Json("""{"city":"東京","days":[1,2]}"""), Ct);

            Assert.Equal(new PluginToolResult("晴れ", true), result);
            (string name, IReadOnlyDictionary<string, object?>? args, CultureInfo? culture) = Assert.Single(connection.Calls);
            Assert.Equal("get_weather", name);
            Assert.Same(English, culture);
            Assert.Equal(new[] { "city", "days" }, args!.Keys);
            Assert.Equal("東京", ((JsonElement)args["city"]!).GetString());
            Assert.Equal("[1,2]", ((JsonElement)args["days"]!).GetRawText());
        }

        [Fact]
        public async Task CallToolAsync_NoArguments_PassesNull()
        {
            await using PluginHost host = CreateHost();
            await host.StartAsync(new[] { TestPlugins.Start("a") }, Ct);

            await host.CallToolAsync("a", "x", default, Ct);
            await host.CallToolAsync("a", "y", Json("null"), Ct);

            Assert.All(_factory.Latest("a")!.Calls, c => Assert.Null(c.Arguments));
        }

        [Fact]
        public async Task CallToolAsync_ArgumentsNotObject_RequestFailed()
        {
            await using PluginHost host = CreateHost();
            await host.StartAsync(new[] { TestPlugins.Start("a") }, Ct);

            McpHostException ex = await Assert.ThrowsAsync<McpHostException>(() => host.CallToolAsync("a", "x", Json("[1]"), Ct));

            Assert.Equal(McpHostErrorKind.RequestFailed, ex.Kind);
            Assert.Equal("プラグイン「A」のツール「x」を実行できませんでした: ツールの引数は、JSON のオブジェクトにしてください。", ex.Message);
            Assert.Empty(_factory.Latest("a")!.Calls);
        }

        [Fact]
        public async Task CallToolAsync_UnknownPlugin_NotRunning()
        {
            await using PluginHost host = CreateHost();
            host.Culture = English;

            McpHostException ex = await Assert.ThrowsAsync<McpHostException>(() => host.CallToolAsync("nope", "x", default, Ct));

            Assert.Equal(McpHostErrorKind.NotRunning, ex.Kind);
            Assert.Equal("The plugin \"nope\" is not running.", ex.Message);
        }

        [Fact]
        public async Task CallToolAsync_WhileWaitingToRestart_NotRunning()
        {
            await using PluginHost host = CreateHost(restartDelay: TimeSpan.FromHours(1));
            await host.StartAsync(new[] { TestPlugins.Start("a") }, Ct);
            EventRecorder recorder = new EventRecorder(host);
            _factory.Latest("a")!.Exit(new PluginFailureInfo(null, 1, Array.Empty<string>()));
            await recorder.WaitUntilAsync(e => e.Any(x => x.Kind == PluginEventKind.Restarting));

            McpHostException ex = await Assert.ThrowsAsync<McpHostException>(() => host.CallToolAsync("a", "x", default, Ct));

            Assert.Equal(McpHostErrorKind.NotRunning, ex.Kind);
            Assert.Empty(host.GetPlugins()[0].Tools);
        }

        [Fact]
        public async Task CallToolAsync_ConnectionThrows_RequestFailedWithFirstLine()
        {
            await using PluginHost host = CreateHost();
            await host.StartAsync(new[] { TestPlugins.Start("a") }, Ct);
            InvalidOperationException inner = new InvalidOperationException("Request failed (remote): 不明なツール\nServer's stderr tail:\nx");
            _factory.Latest("a")!.OnCallTool = (name, args, token) => Task.FromException<PluginToolResult>(inner);

            McpHostException ex = await Assert.ThrowsAsync<McpHostException>(() => host.CallToolAsync("a", "nope", default, Ct));

            Assert.Equal(McpHostErrorKind.RequestFailed, ex.Kind);
            Assert.Equal("プラグイン「A」のツール「nope」を実行できませんでした: Request failed (remote): 不明なツール", ex.Message);
            Assert.Same(inner, ex.InnerException);
        }

        [Fact]
        public async Task CallToolAsync_Canceled_ThrowsOperationCanceled()
        {
            await using PluginHost host = CreateHost();
            await host.StartAsync(new[] { TestPlugins.Start("a") }, Ct);
            _factory.Latest("a")!.OnCallTool = async (name, args, token) =>
            {
                await Task.Delay(Timeout.Infinite, token);
                return new PluginToolResult("", false);
            };
            using CancellationTokenSource cts = new CancellationTokenSource(50);

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => host.CallToolAsync("a", "slow", default, cts.Token));
        }

        [Fact]
        public async Task CallToolAsync_CanceledByOtherReason_RequestFailed()
        {
            // 呼び出し元のトークン以外による中断（停止で接続が閉じたなど）は、実行の失敗にする
            await using PluginHost host = CreateHost();
            await host.StartAsync(new[] { TestPlugins.Start("a") }, Ct);
            _factory.Latest("a")!.OnCallTool = (name, args, token) => Task.FromException<PluginToolResult>(new OperationCanceledException("closed"));

            McpHostException ex = await Assert.ThrowsAsync<McpHostException>(() => host.CallToolAsync("a", "x", default, Ct));

            Assert.Equal(McpHostErrorKind.RequestFailed, ex.Kind);
        }

        [Fact]
        public async Task GetPromptTextAsync()
        {
            await using PluginHost host = CreateHost();
            await host.StartAsync(new[] { TestPlugins.Start("a") }, Ct);

            Assert.Equal("prompt:pirate", await host.GetPromptTextAsync("a", "pirate", Ct));

            McpHostException ex = await Assert.ThrowsAsync<McpHostException>(() => host.GetPromptTextAsync("a", "missing", Ct));
            Assert.Equal(McpHostErrorKind.RequestFailed, ex.Kind);
            Assert.Equal("プラグイン「A」のプロンプト「missing」を取得できませんでした: Request failed (remote): unknown", ex.Message);

            McpHostException notRunning = await Assert.ThrowsAsync<McpHostException>(() => host.GetPromptTextAsync("b", "pirate", Ct));
            Assert.Equal(McpHostErrorKind.NotRunning, notRunning.Kind);
        }

        [Fact]
        public async Task Messages_FollowCulture()
        {
            await using PluginHost host = CreateHost(maxRestarts: 1);
            host.Culture = English;
            EventRecorder recorder = new EventRecorder(host);
            _factory.EnqueueFailure("a", reason: "reason", exitCode: null);

            await host.StartAsync(new[] { TestPlugins.Start("a") }, Ct);
            await recorder.WaitUntilAsync(e => e.Any(x => x.Kind == PluginEventKind.Started));

            Assert.Equal(
                new[] { "Could not start the plugin \"A\".", "Restarting the plugin \"A\" (attempt 1 of 1).", "Started the plugin \"A\" (1 tools, 0 prompts)." },
                recorder.Events.Select(e => e.Message));
            Assert.Equal("reason\nLast lines of standard error:\nstderr の行", recorder.Events[0].Detail);
        }

        [Fact]
        public async Task EventHandlerThrows_KeepsRunning()
        {
            await using PluginHost host = CreateHost();
            host.StateChanged += (_, _) => throw new InvalidOperationException("handler");
            EventRecorder recorder = new EventRecorder(host);
            await host.StartAsync(new[] { TestPlugins.Start("a") }, Ct);

            _factory.Latest("a")!.Exit(new PluginFailureInfo(null, 1, Array.Empty<string>()));
            await recorder.WaitUntilAsync(e => e.Count(x => x.Kind == PluginEventKind.Started) == 2);
        }

        [Fact]
        public async Task ConnectThrowsUnexpectedException_TreatedAsStartFailed()
        {
            await using PluginHost host = CreateHost(maxRestarts: 0);
            EventRecorder recorder = new EventRecorder(host);
            _factory.Enqueue("a", _ => Task.FromException<IPluginConnection>(new InvalidOperationException("想定外\n2 行目")));

            await host.StartAsync(new[] { TestPlugins.Start("a") }, Ct);

            Assert.Equal(new[] { PluginEventKind.StartFailed, PluginEventKind.GaveUp }, recorder.Kinds("a"));
            Assert.Equal("想定外", recorder.Events[0].Detail);
        }

        [Fact]
        public void PluginFailureInfo_Format_WithoutOptionalParts()
        {
            Assert.Equal("プラグインのプロセスが終了しました。", new PluginFailureInfo(null, null, Array.Empty<string>()).Format(null));
        }
    }
}
