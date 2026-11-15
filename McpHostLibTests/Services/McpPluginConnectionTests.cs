using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using McpHostLib;
using McpHostLib.Models;
using McpHostLib.Services;
using McpHostLibTests.Fakes;

namespace McpHostLibTests.Services
{
    /// <summary>
    /// 実際のプロセス（テスト用の MCP サーバー McpHostLibTestServer）を起動する結合テスト。
    /// </summary>
    public class McpPluginConnectionTests
    {
        private static readonly CultureInfo English = CultureInfo.GetCultureInfo("en");
        private static CancellationToken Ct => TestContext.Current.CancellationToken;

        /// <summary>テスト用の MCP サーバー（テストの出力フォルダーにコピーされる）。</summary>
        private const string ServerCommand = "McpHostLibTestServer.exe";

        private static PluginStartInfo Server(string id, IReadOnlyDictionary<string, string>? env = null, params string[] args) =>
            new PluginStartInfo(TestPlugins.Manifest(id, ServerCommand, args), env);

        private static readonly PluginHostOptions FastOptions = new PluginHostOptions
        {
            StartTimeout = TimeSpan.FromSeconds(20),
            RestartDelay = TimeSpan.Zero,
            MaxRestarts = 0,
        };

        private static JsonElement Json(string json) => JsonDocument.Parse(json).RootElement.Clone();

        [Fact]
        public void TestServer_IsCopiedToOutput()
        {
            Assert.True(File.Exists(Path.Combine(AppContext.BaseDirectory, ServerCommand)));
        }

        [Fact]
        public async Task Connect_ListsToolsAndPrompts()
        {
            McpPluginConnectionFactory factory = new McpPluginConnectionFactory();

            await using IPluginConnection connection = await factory.ConnectAsync(Server("test"), FastOptions, null, Ct);

            Assert.Contains("echo", connection.Tools.Select(t => t.Name));
            PluginTool echo = connection.Tools.Single(t => t.Name == "echo");
            Assert.Equal("文字列をそのまま返す", echo.Description);
            Assert.Equal("""{"type":"object","properties":{"text":{"type":"string"}},"required":["text"]}""", echo.InputSchema.GetRawText());
            Assert.Equal(
                new[] { new PluginPrompt("pirate", "海賊の口調", false), new PluginPrompt("translate", "翻訳", true) },
                connection.Prompts);
        }

        [Fact]
        public async Task Connect_ServerWithoutToolsAndPrompts_EmptyLists()
        {
            McpPluginConnectionFactory factory = new McpPluginConnectionFactory();

            await using IPluginConnection connection = await factory.ConnectAsync(Server("test", null, "--no-tools", "--no-prompts"), FastOptions, null, Ct);

            Assert.Empty(connection.Tools);
            Assert.Empty(connection.Prompts);
        }

        [Fact]
        public async Task Connect_CommandNotFound_FailsWithoutStarting()
        {
            McpPluginConnectionFactory factory = new McpPluginConnectionFactory();
            PluginStartInfo info = new PluginStartInfo(TestPlugins.Manifest("test", "no_such_command_for_test"));

            PluginStartException ex = await Assert.ThrowsAsync<PluginStartException>(() => factory.ConnectAsync(info, FastOptions, English, Ct));

            Assert.Equal("The command \"no_such_command_for_test\" was not found (searched the plugin folder and PATH).", ex.Info.Reason);
            Assert.Null(ex.Info.ExitCode);
        }

        [Fact]
        public async Task Connect_ProcessExitsOnStart_FailsWithExitCodeAndStandardError()
        {
            McpPluginConnectionFactory factory = new McpPluginConnectionFactory();

            PluginStartException ex = await Assert.ThrowsAsync<PluginStartException>(
                () => factory.ConnectAsync(Server("test", null, "--stderr", "起動に失敗しました", "--exit-on-start", "3"), FastOptions, null, Ct));

            Assert.Equal("プラグインのプロセスが終了しました。", ex.Info.Reason);
            Assert.Equal(3, ex.Info.ExitCode);
            Assert.Equal(new[] { "起動に失敗しました", "exit on start" }, ex.Info.StandardErrorTail);
        }

        [Fact]
        public async Task Connect_NoResponse_TimesOut()
        {
            McpPluginConnectionFactory factory = new McpPluginConnectionFactory();
            PluginHostOptions options = new PluginHostOptions { StartTimeout = TimeSpan.FromSeconds(1) };
            Stopwatch stopwatch = Stopwatch.StartNew();

            PluginStartException ex = await Assert.ThrowsAsync<PluginStartException>(
                () => factory.ConnectAsync(Server("test", null, "--hang-on-start"), options, null, Ct));

            Assert.Equal("MCP の初期化が 1 秒以内に終わりませんでした。", ex.Info.Reason);
            Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(15), stopwatch.Elapsed.ToString());
        }

        [Fact]
        public async Task Connect_Canceled_ThrowsOperationCanceled()
        {
            McpPluginConnectionFactory factory = new McpPluginConnectionFactory();
            using CancellationTokenSource cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(500));

            await Assert.ThrowsAnyAsync<OperationCanceledException>(
                () => factory.ConnectAsync(Server("test", null, "--hang-on-start"), FastOptions, null, cts.Token));
        }

        [Fact]
        public async Task Host_CallTools_EndToEnd()
        {
            await using PluginHost host = new PluginHost(FastOptions);
            Dictionary<string, string> env = new Dictionary<string, string> { ["MY_SETTING"] = "日本語の値 & <x> \"q\"" };
            await host.StartAsync(new[] { Server("test", env) }, Ct);
            Assert.Equal(PluginState.Running, host.GetPlugins()[0].State);

            Assert.Equal(new PluginToolResult("こんにちは😀", false), await host.CallToolAsync("test", "echo", Json("""{"text":"こんにちは😀"}"""), Ct));
            Assert.Equal("3.5", (await host.CallToolAsync("test", "add", Json("""{"a":1.5,"b":2}"""), Ct)).Text);
            Assert.Equal("日本語の値 & <x> \"q\"", (await host.CallToolAsync("test", "get_env", Json("""{"name":"MY_SETTING"}"""), Ct)).Text);
            Assert.Equal(
                Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory),
                Path.TrimEndingDirectorySeparator((await host.CallToolAsync("test", "cwd", default, Ct)).Text));
            Assert.Equal(new PluginToolResult("失敗しました", true), await host.CallToolAsync("test", "fail", default, Ct));
            Assert.Equal("1 行目\n（画像は省略しました）\nhttps://example.com/a\n2 行目", (await host.CallToolAsync("test", "mixed", default, Ct)).Text);
            Assert.Equal("""{"temp":21.5,"city":"東京"}""", (await host.CallToolAsync("test", "structured", default, Ct)).Text);
            Assert.Equal("あなたは海賊です。\n\n語尾に「だぜ」を付けてください。", await host.GetPromptTextAsync("test", "pirate", Ct));

            McpHostException protocolError = await Assert.ThrowsAsync<McpHostException>(() => host.CallToolAsync("test", "nope", default, Ct));
            Assert.Equal(McpHostErrorKind.RequestFailed, protocolError.Kind);
            Assert.Contains("不明なツール: nope", protocolError.Message);
        }

        [Fact]
        public async Task Host_ConcurrentCalls()
        {
            await using PluginHost host = new PluginHost(FastOptions);
            await host.StartAsync(new[] { Server("test") }, Ct);

            Stopwatch stopwatch = Stopwatch.StartNew();
            PluginToolResult[] results = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => host.CallToolAsync("test", "slow", Json("""{"ms":500}"""), Ct)));

            Assert.All(results, r => Assert.Equal("done", r.Text));
            Assert.True(stopwatch.Elapsed < TimeSpan.FromMilliseconds(2000), stopwatch.Elapsed.ToString());
        }

        [Fact]
        public async Task Host_CanceledCall_ConnectionStillUsable()
        {
            await using PluginHost host = new PluginHost(FastOptions);
            await host.StartAsync(new[] { Server("test") }, Ct);
            using CancellationTokenSource cts = new CancellationTokenSource(200);

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => host.CallToolAsync("test", "slow", Json("""{"ms":10000}"""), cts.Token));

            Assert.Equal("ok", (await host.CallToolAsync("test", "echo", Json("""{"text":"ok"}"""), Ct)).Text);
        }

        [Fact]
        public async Task Host_ProcessCrashes_ReportsExitAndRestarts()
        {
            await using PluginHost host = new PluginHost(new PluginHostOptions { RestartDelay = TimeSpan.Zero, MaxRestarts = 1 });
            EventRecorder recorder = new EventRecorder(host);
            await host.StartAsync(new[] { Server("test") }, Ct);

            McpHostException ex = await Assert.ThrowsAsync<McpHostException>(() => host.CallToolAsync("test", "crash", default, Ct));
            Assert.Equal(McpHostErrorKind.RequestFailed, ex.Kind);
            await recorder.WaitUntilAsync(e => e.Count(x => x.Kind == PluginEventKind.Started) == 2, 20000);

            PluginStateChangedEventArgs exited = Assert.Single(recorder.Events, e => e.Kind == PluginEventKind.Exited);
            Assert.Equal("プラグインのプロセスが終了しました。\n終了コード: 5\n標準エラーの最後の出力:\ncrash が呼ばれました", exited.Detail);
            Assert.Equal("ok", (await host.CallToolAsync("test", "echo", Json("""{"text":"ok"}"""), Ct)).Text);
        }

        [Fact]
        public async Task Host_Stop_EndsProcess()
        {
            PluginHost host = new PluginHost(FastOptions);
            EventRecorder recorder = new EventRecorder(host);
            await host.StartAsync(new[] { Server("test") }, Ct);
            int pid = int.Parse((await host.CallToolAsync("test", "pid", default, Ct)).Text);
            using Process process = Process.GetProcessById(pid);

            await host.StopAsync();

            Assert.Equal(new[] { PluginEventKind.Started, PluginEventKind.Stopped }, recorder.Kinds("test"));
            Assert.True(process.WaitForExit(5000));
        }
    }
}
