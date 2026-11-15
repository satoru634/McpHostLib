using System.Text.Json;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

// McpHostLib の結合テスト用の MCP サーバー（標準入出力）。
// 引数で起動時の振る舞いを変えられる。
//   --stderr <文字列>      起動時に標準エラーへ 1 行書く
//   --exit-on-start <code> MCP の初期化の前に、指定した終了コードで終了する
//   --hang-on-start        MCP の初期化に応答しない（何もせずに待ち続ける）
//   --no-prompts           プロンプトを公開しない
//   --no-tools             ツールを公開しない

// 標準エラーは UTF-8 で書く（McpHostLib は UTF-8 として読む）
Console.SetError(new StreamWriter(Console.OpenStandardError(), new System.Text.UTF8Encoding(false)) { AutoFlush = true });

string[] arguments = Environment.GetCommandLineArgs().Skip(1).ToArray();

string? ArgValue(string name)
{
    int index = Array.IndexOf(arguments, name);
    return index >= 0 && index + 1 < arguments.Length ? arguments[index + 1] : null;
}

if (ArgValue("--stderr") is string stderrText)
{
    Console.Error.WriteLine(stderrText);
}

if (ArgValue("--exit-on-start") is string exitCode)
{
    Console.Error.WriteLine("exit on start");
    return int.Parse(exitCode);
}

if (arguments.Contains("--hang-on-start"))
{
    await Task.Delay(Timeout.Infinite);
}

bool hasTools = !arguments.Contains("--no-tools");
bool hasPrompts = !arguments.Contains("--no-prompts");

JsonElement Schema(string json) => JsonDocument.Parse(json).RootElement.Clone();

List<Tool> tools = new List<Tool>
{
    new Tool { Name = "echo", Description = "文字列をそのまま返す", InputSchema = Schema("""{"type":"object","properties":{"text":{"type":"string"}},"required":["text"]}""") },
    new Tool { Name = "add", Description = "2 つの数を足す", InputSchema = Schema("""{"type":"object","properties":{"a":{"type":"number"},"b":{"type":"number"}},"required":["a","b"]}""") },
    new Tool { Name = "get_env", Description = "環境変数の値を返す", InputSchema = Schema("""{"type":"object","properties":{"name":{"type":"string"}},"required":["name"]}""") },
    new Tool { Name = "fail", Description = "isError の結果を返す", InputSchema = Schema("""{"type":"object"}""") },
    new Tool { Name = "throw", Description = "プロトコルのエラーを返す", InputSchema = Schema("""{"type":"object"}""") },
    new Tool { Name = "crash", Description = "プロセスを終了する", InputSchema = Schema("""{"type":"object"}""") },
    new Tool { Name = "slow", Description = "指定したミリ秒だけ待ってから返す", InputSchema = Schema("""{"type":"object","properties":{"ms":{"type":"number"}}}""") },
    new Tool { Name = "mixed", Description = "文字列・画像・リンクを返す", InputSchema = Schema("""{"type":"object"}""") },
    new Tool { Name = "structured", Description = "構造化した結果だけを返す", InputSchema = Schema("""{"type":"object"}""") },
    new Tool { Name = "cwd", Description = "作業フォルダーを返す", InputSchema = Schema("""{"type":"object"}""") },
    new Tool { Name = "pid", Description = "プロセス ID を返す", InputSchema = Schema("""{"type":"object"}""") },
};

List<Prompt> prompts = new List<Prompt>
{
    new Prompt { Name = "pirate", Description = "海賊の口調" },
    new Prompt { Name = "translate", Description = "翻訳", Arguments = new List<PromptArgument> { new PromptArgument { Name = "lang", Required = true } } },
};

string GetString(IDictionary<string, JsonElement>? args, string name) =>
    args != null && args.TryGetValue(name, out JsonElement value) ? value.ToString() : "";

CallToolResult Text(string text, bool isError = false) =>
    new CallToolResult { Content = new List<ContentBlock> { new TextContentBlock { Text = text } }, IsError = isError };

McpServerOptions options = new McpServerOptions
{
    ServerInfo = new Implementation { Name = "McpHostLibTestServer", Version = "1.0.0" },
    Capabilities = new ServerCapabilities
    {
        Tools = hasTools ? new ToolsCapability() : null,
        Prompts = hasPrompts ? new PromptsCapability() : null,
    },
    Handlers = new McpServerHandlers(),
};

if (hasTools)
{
    options.Handlers.ListToolsHandler = (request, token) => ValueTask.FromResult(new ListToolsResult { Tools = tools });
    options.Handlers.CallToolHandler = async (request, token) =>
    {
        IDictionary<string, JsonElement>? args = request.Params?.Arguments;
        switch (request.Params?.Name)
        {
            case "echo":
                return Text(GetString(args, "text"));
            case "add":
                return Text((args!["a"].GetDouble() + args["b"].GetDouble()).ToString(System.Globalization.CultureInfo.InvariantCulture));
            case "get_env":
                return Text(Environment.GetEnvironmentVariable(GetString(args, "name")) ?? "(null)");
            case "fail":
                return Text("失敗しました", isError: true);
            case "throw":
                throw new ModelContextProtocol.McpProtocolException("throw が呼ばれました", ModelContextProtocol.McpErrorCode.InternalError);
            case "crash":
                Console.Error.WriteLine("crash が呼ばれました");
                Environment.Exit(5);
                return Text("");
            case "slow":
                int ms = args != null && args.TryGetValue("ms", out JsonElement msValue) ? msValue.GetInt32() : 1000;
                await Task.Delay(ms, token);
                return Text("done");
            case "mixed":
                return new CallToolResult
                {
                    Content = new List<ContentBlock>
                    {
                        new TextContentBlock { Text = "1 行目" },
                        ImageContentBlock.FromBytes(new byte[] { 1, 2, 3 }, "image/png"),
                        new ResourceLinkBlock { Uri = "https://example.com/a", Name = "a" },
                        new TextContentBlock { Text = "2 行目" },
                    },
                };
            case "structured":
                return new CallToolResult { Content = new List<ContentBlock>(), StructuredContent = JsonDocument.Parse("""{"temp":21.5,"city":"東京"}""").RootElement.Clone() };
            case "cwd":
                return Text(Environment.CurrentDirectory);
            case "pid":
                return Text(Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture));
            default:
                throw new ModelContextProtocol.McpProtocolException($"不明なツール: {request.Params?.Name}", ModelContextProtocol.McpErrorCode.InvalidParams);
        }
    };
}

if (hasPrompts)
{
    options.Handlers.ListPromptsHandler = (request, token) => ValueTask.FromResult(new ListPromptsResult { Prompts = prompts });
    options.Handlers.GetPromptHandler = (request, token) =>
    {
        GetPromptResult result = request.Params?.Name switch
        {
            "pirate" => new GetPromptResult
            {
                Messages = new List<PromptMessage>
                {
                    new PromptMessage { Role = Role.User, Content = new TextContentBlock { Text = "あなたは海賊です。" } },
                    new PromptMessage { Role = Role.User, Content = new TextContentBlock { Text = "語尾に「だぜ」を付けてください。" } },
                },
            },
            _ => throw new ModelContextProtocol.McpProtocolException("不明なプロンプト", ModelContextProtocol.McpErrorCode.InvalidParams),
        };
        return ValueTask.FromResult(result);
    };
}

await using McpServer server = McpServer.Create(new StdioServerTransport("McpHostLibTestServer"), options);
await server.RunAsync();
return 0;
