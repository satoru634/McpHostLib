using System.Globalization;
using McpHostLib.Helpers;
using McpHostLib.Models;
using McpHostLib.Resources;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace McpHostLib.Services
{
    /// <summary>
    /// MCP の SDK（<see cref="McpClient"/> と標準入出力の通信）で、プラグインを起動して接続する。
    /// </summary>
    internal sealed class McpPluginConnectionFactory : IPluginConnectionFactory
    {
        /// <summary>覚えておく標準エラーの行数。</summary>
        internal const int StandardErrorTailLines = 10;

        /// <inheritdoc />
        public async Task<IPluginConnection> ConnectAsync(PluginStartInfo startInfo, PluginHostOptions options, CultureInfo? culture, CancellationToken cancellationToken)
        {
            PluginManifest manifest = startInfo.Manifest;
            string command = CommandResolver.Resolve(
                manifest.Command,
                manifest.Directory,
                Environment.GetEnvironmentVariable("PATH"),
                OperatingSystem.IsWindows() ? Environment.GetEnvironmentVariable("PATHEXT") ?? "" : null)
                ?? throw new PluginStartException(new PluginFailureInfo(
                    LibStrings.Format("Detail_CommandNotFound", culture, manifest.Command), null, Array.Empty<string>()));

            StandardErrorBuffer stderr = new StandardErrorBuffer();
            StdioClientTransport transport = new StdioClientTransport(new StdioClientTransportOptions
            {
                Name = manifest.Id,
                Command = command,
                Arguments = manifest.Args.ToList(),
                WorkingDirectory = manifest.Directory,
                EnvironmentVariables = startInfo.EnvironmentVariables?.ToDictionary(p => p.Key, p => (string?)p.Value),
                StandardErrorLines = stderr.Add,
            });

            using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(options.StartTimeout);
            McpClient? client = null;
            try
            {
                client = await McpClient.CreateAsync(
                    transport,
                    new McpClientOptions
                    {
                        ClientInfo = new Implementation { Name = options.ClientName, Version = options.ClientVersion },
                        InitializationTimeout = options.StartTimeout,
                    },
                    loggerFactory: null,
                    timeout.Token).ConfigureAwait(false);

                List<PluginTool> tools = new List<PluginTool>();
                if (client.ServerCapabilities.Tools != null)
                {
                    foreach (McpClientTool tool in await client.ListToolsAsync(cancellationToken: timeout.Token).ConfigureAwait(false))
                    {
                        tools.Add(new PluginTool(tool.Name, tool.Description ?? "", tool.JsonSchema.Clone()));
                    }
                }

                List<PluginPrompt> prompts = new List<PluginPrompt>();
                if (client.ServerCapabilities.Prompts != null)
                {
                    foreach (McpClientPrompt prompt in await client.ListPromptsAsync(cancellationToken: timeout.Token).ConfigureAwait(false))
                    {
                        prompts.Add(new PluginPrompt(prompt.Name, prompt.Description ?? "", prompt.ProtocolPrompt.Arguments is { Count: > 0 }));
                    }
                }

                return new McpPluginConnection(client, tools, prompts, stderr);
            }
            catch (Exception ex)
            {
                if (client != null)
                {
                    await DisposeQuietlyAsync(client).ConfigureAwait(false);
                }

                if (ex is OperationCanceledException && cancellationToken.IsCancellationRequested)
                {
                    throw;
                }

                string reason;
                int? exitCode = null;
                if (ex is TimeoutException || ex is OperationCanceledException)
                {
                    reason = LibStrings.Format("Detail_InitializationTimeout", culture, (int)options.StartTimeout.TotalSeconds);
                }
                else if (ex is ClientTransportClosedException closed)
                {
                    reason = LibStrings.Get("Detail_ProcessExited", culture);
                    exitCode = (closed.Details as StdioClientCompletionDetails)?.ExitCode;
                }
                else
                {
                    reason = FirstLine(ex.Message);
                }

                throw new PluginStartException(new PluginFailureInfo(reason, exitCode, stderr.Snapshot()), ex);
            }
        }

        /// <summary>メッセージの 1 行目（SDK のメッセージは、標準エラーの最後の出力を続けて含むことがあるため）。</summary>
        internal static string FirstLine(string message)
        {
            int index = message.IndexOfAny(new[] { '\r', '\n' });
            return index < 0 ? message : message[..index];
        }

        internal static async Task DisposeQuietlyAsync(IAsyncDisposable disposable)
        {
            try
            {
                await disposable.DisposeAsync().ConfigureAwait(false);
            }
            catch (Exception)
            {
                // 終了の処理の失敗は、使う側にできることがないため無視する
            }
        }
    }

    /// <summary>
    /// <see cref="McpClient"/> によるプラグインとの接続。
    /// </summary>
    internal sealed class McpPluginConnection : IPluginConnection
    {
        private readonly McpClient _client;

        public McpPluginConnection(McpClient client, IReadOnlyList<PluginTool> tools, IReadOnlyList<PluginPrompt> prompts, StandardErrorBuffer stderr)
        {
            _client = client;
            Tools = tools;
            Prompts = prompts;
            Completion = WaitForCompletionAsync(client, stderr);
        }

        /// <inheritdoc />
        public IReadOnlyList<PluginTool> Tools { get; }

        /// <inheritdoc />
        public IReadOnlyList<PluginPrompt> Prompts { get; }

        /// <inheritdoc />
        public Task<PluginFailureInfo> Completion { get; }

        /// <inheritdoc />
        public async Task<PluginToolResult> CallToolAsync(string toolName, IReadOnlyDictionary<string, object?>? arguments, CultureInfo? culture, CancellationToken cancellationToken)
        {
            CallToolResult result = await _client.CallToolAsync(toolName, arguments, cancellationToken: cancellationToken).ConfigureAwait(false);
            return McpResultFormatter.FormatToolResult(result, culture);
        }

        /// <inheritdoc />
        public async Task<string> GetPromptTextAsync(string promptName, CancellationToken cancellationToken)
        {
            GetPromptResult result = await _client.GetPromptAsync(promptName, cancellationToken: cancellationToken).ConfigureAwait(false);
            return McpResultFormatter.FormatPrompt(result);
        }

        /// <inheritdoc />
        public ValueTask DisposeAsync() => _client.DisposeAsync();

        private static async Task<PluginFailureInfo> WaitForCompletionAsync(McpClient client, StandardErrorBuffer stderr)
        {
            ClientCompletionDetails details = await client.Completion.ConfigureAwait(false);
            StdioClientCompletionDetails? stdio = details as StdioClientCompletionDetails;
            IReadOnlyList<string> tail = stdio?.StandardErrorTail is { Count: > 0 } sdkTail ? sdkTail.ToArray() : stderr.Snapshot();
            return new PluginFailureInfo(null, stdio?.ExitCode, tail);
        }
    }

    /// <summary>
    /// 標準エラーの最後の数行を覚えておく（複数のスレッドから呼ばれてもよい）。
    /// </summary>
    internal sealed class StandardErrorBuffer
    {
        private readonly Queue<string> _lines = new Queue<string>();

        /// <summary>1 行を加える（古い行から捨てる）。</summary>
        public void Add(string line)
        {
            lock (_lines)
            {
                if (_lines.Count >= McpPluginConnectionFactory.StandardErrorTailLines)
                {
                    _lines.Dequeue();
                }

                _lines.Enqueue(line);
            }
        }

        /// <summary>覚えている行の複製を返す。</summary>
        public IReadOnlyList<string> Snapshot()
        {
            lock (_lines)
            {
                return _lines.ToArray();
            }
        }
    }
}
