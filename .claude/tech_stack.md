# 技術スタック

## McpHostLib

- .NET 8（`net8.0`。UI に依存しないため Windows 固有の TFM にはしない）
- [MCP の C# SDK](https://github.com/modelcontextprotocol/csharp-sdk)（NuGet の `ModelContextProtocol.Core` 2.3.1）
  - クライアント（`McpClient`）と標準入出力での通信（`StdioClientTransport`）だけを使うため、ホスティング・DI 向けの `ModelContextProtocol` パッケージではなく、依存の少ない `ModelContextProtocol.Core` を参照する。
  - 2.3.1 を選んだのは、着手時点（2026-11）の最新版 2.4.0 の公開から日が浅かったため。
  - net8.0 では、`Microsoft.Extensions.AI.Abstractions`・`Microsoft.Extensions.Logging.Abstractions`・`System.IO.Pipelines`・`System.Net.ServerSentEvents` に依存する。

## テスト

- xUnit v3（`xunit.v3` 3.2.2）+ Microsoft.NET.Test.Sdk + coverlet.collector
- テストプロジェクト: `McpHostLibTests`（`OutputType=Exe`。xunit.v3 の in-process ランナーとして直接実行できる）

## 設計

### 責務

- 本ライブラリは、プラグインの管理と MCP クライアントだけを担当する（利用側の仕様 7.8）。Discord・Ollama のことは知らず、`DiscordBotLib`・`OllamaLib` も参照しない。
- 権限の判定、LLM へのツールの受け渡し、スラッシュコマンド・プリセットへの取り込み、設定画面、`secret` 型の設定値の暗号化は、利用側（アプリ）が行う。

### 公開 API

| 型 | 役割 |
|---|---|
| `McpHostException` | 本ライブラリが送出する例外 |

マニフェストの読み込み・プラグインの管理・MCP クライアントの公開 API は、利用側のフェーズ 9 の各タスクで決める。
