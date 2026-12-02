# McpHostLib

日本語 | [English](README.en.md)

[MCP（Model Context Protocol）](https://modelcontextprotocol.io/) 方式のプラグインを、アプリから使うための .NET のホストライブラリです。プラグインのマニフェスト（`plugin.json`）の読み込み、プラグインのプロセスの起動・停止・起動し直し、MCP クライアント（ツール・プロンプトの一覧の取得、ツールの実行、プロンプトの取得）を提供します。MCP の通信には、公式の [C# SDK](https://github.com/modelcontextprotocol/csharp-sdk)（`ModelContextProtocol.Core`）を使います。

[DiscordLLMChatBot](https://github.com/satoru634/DiscordLLMChatBot)（ローカルの LLM を使う Discord のチャットボット）のプラグインの仕組みとして作ったもので、同リポジトリに Git submodule として取り込まれています。Discord・Ollama などの外部サービスや UI のコードは含みません。

## 主な機能

- **マニフェストの読み込み**: プラグインを置くフォルダー（`plugins/` など）の直下のフォルダーから `plugin.json` を読み込み、項目を検証します（コメント・末尾のカンマを許します）。読み込めないフォルダーは、理由とともに返します。
- **プロセスの管理**: プラグインのフォルダーを作業フォルダーにして起動し、設定値を環境変数として渡します。起動の前にコマンドが見つかるか（プラグインのフォルダー・PATH・PATHEXT）を確かめます。起動に失敗した・異常終了したプラグインは、2 秒待って起動し直します（3 回まで）。停止では、子プロセスを含めて終了します。
- **状態の変化の通知**: 起動した・起動に失敗した・異常終了した・起動し直す・起動し直すのをやめた・停止したことを、ログに使える本文と詳細（理由・終了コード・標準エラーの最後の 10 行）付きで通知します。
- **MCP クライアント**: 標準入出力で通信し、起動時にツール（`tools/list`）・プロンプト（`prompts/list`）の一覧を取得します。ツールの実行（`tools/call`）の結果は、文字列にして返します（画像などテキストにできないものは、代わりの文言にします）。プロンプトの本文（`prompts/get`）も取得できます。
- **文言の多言語化**: 読み込めない理由・状態の変化の本文・例外のメッセージを、日本語（既定）・英語で返します。

権限の判定、LLM へのツールの受け渡し、設定画面、秘密の値の暗号化などは、利用する側（アプリ）の役目です。

## 動作環境

- .NET 8
- プラグインの実行に必要なランタイム（Python・Node.js など。プラグインによる）

プラグインの作り方（マニフェストの項目・設定値の受け取り方・ツール・プロンプト）は、DiscordLLMChatBot の [プラグイン開発ガイド](https://github.com/satoru634/DiscordLLMChatBot/blob/master/doc/plugin_development.md) と [サンプルのプラグイン](https://github.com/satoru634/DiscordLLMChatBot/tree/master/samples/plugins) を参照してください。

## 使い方

NuGet のパッケージは公開していません。リポジトリを取得して（submodule として取り込むなど）、プロジェクト参照で使います。

```powershell
git submodule add https://github.com/satoru634/McpHostLib.git McpHostLib
dotnet add <あなたのプロジェクト>.csproj reference McpHostLib/McpHostLib/McpHostLib.csproj
```

マニフェストの例（`plugins/example.dice/plugin.json`）:

```jsonc
{
  "id": "example.dice",
  "name": "サイコロ",
  "version": "1.0.0",
  "author": "example",
  "command": ".venv\\Scripts\\python.exe",
  "args": ["server.py"],
  "settings": [
    { "key": "MAX_DICE", "label": "一度に振れるサイコロの数", "type": "number", "default": 10 }
  ]
}
```

プラグインを読み込んで起動し、ツールを実行する例です。

```csharp
using System.Globalization;
using System.Text.Json;
using McpHostLib;
using McpHostLib.Models;
using McpHostLib.Services;

var culture = CultureInfo.GetCultureInfo("ja");

// plugins の直下のフォルダーから、マニフェスト（plugin.json）を読み込む
PluginDiscoveryResult discovery = PluginManifestLoader.LoadAll(@"C:\MyApp\plugins", culture);
foreach (PluginLoadError error in discovery.Errors)
{
    Console.WriteLine($"{error.Directory}: {error.Message}");
}

var host = new PluginHost { Culture = culture };

// 状態の変化（起動した・異常終了した・起動し直す など）。プラグインを動かしているスレッドから届く
host.StateChanged += (_, e) => Console.WriteLine($"[{e.PluginName}] {e.Message} {e.Detail}");

// 設定値は環境変数として渡す。すべてのプラグインの最初の起動が終わるまで待つ
await host.StartAsync(discovery.Manifests.Select(manifest =>
    new PluginStartInfo(manifest, new Dictionary<string, string> { ["MAX_DICE"] = "5" })));

// 起動したプラグインのツール
foreach (PluginStatus plugin in host.GetPlugins())
{
    foreach (PluginTool tool in plugin.Tools)
    {
        Console.WriteLine($"{plugin.Id} / {tool.Name}: {tool.Description}");
    }
}

// ツールを実行する（引数は JSON のオブジェクト）
try
{
    using JsonDocument arguments = JsonDocument.Parse("""{ "count": 2, "sides": 6 }""");
    PluginToolResult result = await host.CallToolAsync("example.dice", "roll_dice", arguments.RootElement);
    Console.WriteLine(result.IsError ? $"失敗: {result.Text}" : result.Text);
}
catch (McpHostException ex)
{
    // ex.Kind で原因を見分ける（StartFailed・NotRunning・RequestFailed）
    Console.WriteLine($"{ex.Kind}: {ex.Message}");
}

// プロンプトの本文を取得する
string prompt = await host.GetPromptTextAsync("example.dice", "game_master");

// すべてのプラグインを終了する
await host.StopAsync();
```

### 注意点

- プラグインは、ホストのアプリと同じユーザーの権限で動きます。信頼できるプラグインだけを起動してください。
- ツールの一覧・プロンプトの一覧は、起動したときに 1 回だけ取得します（一覧の変更の通知には対応していません）。
- 起動の時間の上限（30 秒）・起動し直す前に待つ時間（2 秒）・起動し直す回数の上限（3 回）は、`PluginHostOptions` で変えられます。
- 呼び出し元による中断は `OperationCanceledException` のまま送出します。

## ビルドとテスト

```powershell
dotnet build McpHostLib.sln
dotnet test McpHostLib.sln
```

結合テストでは、テスト用の MCP サーバー（`McpHostLibTestServer`）のプロセスを実際に起動します。環境によっては `dotnet test` が xUnit v3 のテストを検出できないことがあります。その場合は、`McpHostLibTests/bin/Debug/net8.0/McpHostLibTests.exe` を直接実行してください。

## ライセンス

[MIT License](LICENSE)
