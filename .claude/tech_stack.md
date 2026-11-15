# 技術スタック

## McpHostLib

- .NET 8（`net8.0`。UI に依存しないため Windows 固有の TFM にはしない）
- [MCP の C# SDK](https://github.com/modelcontextprotocol/csharp-sdk)（NuGet の `ModelContextProtocol.Core` 2.3.1）
  - クライアント（`McpClient`）と標準入出力での通信（`StdioClientTransport`）だけを使うため、ホスティング・DI 向けの `ModelContextProtocol` パッケージではなく、依存の少ない `ModelContextProtocol.Core` を参照する。
  - 2.3.1 を選んだのは、着手時点（2026-11）の最新版 2.4.0 の公開から日が浅かったため。
  - net8.0 では、`Microsoft.Extensions.AI.Abstractions`・`Microsoft.Extensions.Logging.Abstractions`・`System.IO.Pipelines`・`System.Net.ServerSentEvents` に依存する（System.Text.Json は 10.0.13 以上が必要）。

## テスト

- xUnit v3（`xunit.v3` 3.2.2）+ Microsoft.NET.Test.Sdk + coverlet.collector
- テストプロジェクト: `McpHostLibTests`（`OutputType=Exe`。xunit.v3 の in-process ランナーとして直接実行できる）
- 結合テスト用の MCP サーバー: `McpHostLibTestServer`（`ModelContextProtocol.Core` のサーバーの機能で作ったコンソールアプリ）。テストプロジェクトから参照しているため、テストの出力フォルダーに `McpHostLibTestServer.exe` がコピーされる。引数で起動時の振る舞い（すぐ終了する・応答しない・ツールやプロンプトを公開しない・標準エラーに書く）を変えられる。ツールは `echo`・`add`・`get_env`・`fail`（`isError`）・`throw`（プロトコルのエラー）・`crash`（終了コード 5 で終了）・`slow`・`mixed`・`structured`・`cwd`・`pid`、プロンプトは `pirate`（引数なし）・`translate`（引数あり）。
- `PluginHost` の振る舞い（起動し直しなど）は、接続を `Fakes/FakePluginConnection` に差し替えてテストする（`PluginHost` の internal のコンストラクターに `IPluginConnectionFactory` を渡す）。

## 設計

### 責務

- 本ライブラリは、プラグインの管理と MCP クライアントだけを担当する（利用側の仕様 7.8）。Discord・Ollama のことは知らず、`DiscordBotLib`・`OllamaLib` も参照しない。
- 権限の判定、LLM へのツールの受け渡し（ツール名 `<id>__<ツール名>` の組み立てを含む）、スラッシュコマンド・プリセットへの取り込み、プラグインの有効化と設定画面、`secret` 型の設定値の暗号化、状態の変化のログへの記録は、利用側（アプリ）が行う。

### 公開 API

| 型 | 役割 |
|---|---|
| `Services/PluginManifestLoader` | `LoadAll(plugins フォルダー, culture)` で、直下のフォルダーのマニフェストを読み込む（読み込めたものと、読み込めなかったフォルダーと理由） |
| `Models/PluginManifest` / `PluginSettingDefinition` / `PluginSettingType` / `PluginSlashCommandDefinition` | マニフェストの内容（文字列は前後の空白を除いたもの。`Directory` はプラグインのフォルダーのフルパス） |
| `Models/PluginDiscoveryResult` / `PluginLoadError` | 読み込みの結果 |
| `Services/IPluginHost` / `PluginHost` | プラグインの起動（`StartAsync`）・停止（`StopAsync`）・状態（`GetPlugins`）・状態の変化の通知（`StateChanged`）・ツールの実行（`CallToolAsync`）・プロンプトの取得（`GetPromptTextAsync`）。文言の言語は `Culture` |
| `Models/PluginStartInfo` | 起動するプラグインと、加える環境変数（設定項目の値） |
| `Models/PluginHostOptions` | クライアントの名前・バージョン、起動の時間の上限（30 秒）、起動し直す前に待つ時間（2 秒）、起動し直す回数の上限（3 回） |
| `Models/PluginStatus` / `PluginState` | プラグインの現在の状態（ツール・プロンプトの一覧、起動し直した回数） |
| `Models/PluginStateChangedEventArgs` / `PluginEventKind` | 状態の変化（種類・変化した後の状態・ログの本文・詳細） |
| `Models/PluginTool` / `PluginPrompt` / `PluginToolResult` | ツール（名前・説明・引数の JSON Schema）、プロンプト（名前・説明・引数を持つか）、ツールの実行結果（本文・失敗か） |
| `McpHostException` / `McpHostErrorKind` | 本ライブラリが送出する例外と、原因の種類（`StartFailed` / `NotRunning` / `RequestFailed`） |

利用側は `IPluginHost` を通して利用する。インターフェースなので、利用側のテストではフェイクに差し替えられる。SDK の型は公開 API に出さない（`PluginTool.InputSchema` は `System.Text.Json` の `JsonElement`）。

### プラグインの管理（`PluginHost`）

- `StartAsync` は、動いているプラグインがあれば先に停止してから、プラグインごとの処理（`PluginRunner`）をスレッドプールで並行して動かし、すべての最初の起動が終わる（起動した、または起動し直すか・やめるかを通知した）まで待つ。
- プラグインごとの処理は、接続（起動）→ 終了を待つ → 起動し直す前に待つ、を繰り返す。起動に失敗した場合と、停止の指示なしに終了した場合は、上限（`MaxRestarts`。最初の起動は数えない）まで起動し直し、上限に達したら `Failed` にして終える。回数は `StartAsync` ごとに数え直す。
- `StopAsync` は、止めるためのトークンを取り消してから、各プラグインの接続を取り出して閉じ（SDK がプロセスを終了させる）、各処理が終わるのを待ってから、動いていたプラグインについて `Stopped` を通知する。接続している途中に停止された場合、遅れて接続できたものは処理の側で閉じる（トークンの確認と接続の保存を同じロックの中で行う）。
- `StateChanged` は、プラグインを動かしているスレッドから発生する。通知先が例外を投げても、ほかの通知先とプラグインの処理は止めない。
- ツールの実行・プロンプトの取得は、`Running` のプラグインだけで行う（それ以外は `NotRunning`）。引数の JSON のオブジェクトは、プロパティごとの `JsonElement` の辞書にして SDK に渡す。呼び出し元のトークンによる中断は `OperationCanceledException` のまま、それ以外の失敗は `RequestFailed`（メッセージは元の例外の 1 行目）にする。

### 接続（`McpPluginConnectionFactory` / `McpPluginConnection`、内部）

- 起動の前に `CommandResolver.Resolve` でコマンドを探す（見つからなければ起動しない）。作業フォルダーはプラグインのフォルダー、環境変数は本体のものに `PluginStartInfo.EnvironmentVariables` を加える。
- 起動（`McpClient.CreateAsync` と `tools/list`・`prompts/list`）全体に `StartTimeout` を適用する。標準エラーは最後の 10 行を覚えておき（`StandardErrorBuffer`）、起動の失敗の詳細に含める。
- 接続の終了（`Completion`）は、`McpClient.Completion` の結果（終了コード・標準エラーの最後の出力）から作る。

### 文言

- 利用者の目に触れる文言（読み込めない理由・状態の変化の本文と詳細・例外のメッセージ・テキストにできない内容の代わりの文言）は、`Resources/Strings.resx`（日本語、既定）と `Resources/Strings.en.resx`（英語）にあり、`LibStrings.Get` / `LibStrings.Format` で取得する。日本語・英語以外のカルチャは日本語にする。
