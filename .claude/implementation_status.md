# 実装状況

## 実装済み

`DiscordLLMChatBot` のフェーズ 9（MCP プラグイン）として、タスク 9-1 でライブラリ・テストプロジェクト・ドキュメント一式を作成し、タスク 9-2 でマニフェストの読み込み・プラグインの管理・MCP クライアントを実装した。

| 機能 | クラス | 利用側の仕様 |
|---|---|---|
| マニフェスト（`plugin.json`）の読み込みと検証、id の重なりの確認 | `Services/PluginManifestLoader`、`Models/PluginManifest` ほか | 7.6.1・7.6.2 |
| コマンドを探す（プラグインのフォルダー・PATH・PATHEXT） | `Helpers/CommandResolver` | 7.6.4 |
| プラグインの起動（プロセス・MCP の初期化・ツールとプロンプトの一覧）、時間の上限 | `Services/McpPluginConnectionFactory`（内部） | 7.6.4 |
| 異常終了の検出、起動し直し（上限あり）、停止、状態の変化の通知 | `Services/PluginHost`（`IPluginHost`）、`Models/PluginState` ほか | 7.6.4 |
| ツールの実行・結果の本文の作り方、プロンプトの本文の取得 | `PluginHost.CallToolAsync` / `GetPromptTextAsync`、`Helpers/McpResultFormatter` | 7.6.5 |
| 例外（原因の種類付き）と、文言の日本語・英語対応 | `McpHostException` / `McpHostErrorKind`、`Resources/LibStrings` | 7.6 |

### 挙動に関する補足（`ModelContextProtocol.Core` 2.3.1 で確認）

- Windows では、SDK はコマンドを `cmd.exe /c <コマンド> <引数…>` として起動する（`StdioClientTransport`）。引数は SDK がエスケープする。
  - 環境変数 `NoDefaultCurrentDirectoryInExePath` が設定されていると、`cmd.exe` は作業フォルダーのコマンドを探さない（Claude Code の環境で確認）。そのため、プラグインのフォルダーで見つかったコマンドはフルパスにして渡す（`CommandResolver.Resolve`）。
  - コマンドが見つからないときの `cmd.exe` のメッセージ（日本語の Windows では CP932）は、SDK が標準エラーを UTF-8 として読むため文字化けする。そのため、起動の前にコマンドを探して分かりやすい理由を示す。
- プロセスの終了（停止の指示によるものを含む）は `McpClient.Completion` で分かる。結果の `StdioClientCompletionDetails` に、終了コードと標準エラーの最後の 10 行が入る。
- 初期化の前にプロセスが終了すると `ClientTransportClosedException`（`Details` に終了コード）、初期化が時間内に終わらないと `TimeoutException` になる。時間切れのときは、SDK がプロセスを終了させるまで（最大 5 秒）待ってから戻る。
- ツール・プロンプトを公開していないサーバーに `tools/list`・`prompts/list` を送ると、プロトコルのエラー（`Method '…' is not available.`）になる。そのため、初期化の応答の `capabilities` を見て、ないものは問い合わせない。
- 存在しないツールの呼び出しや、ツールが投げたプロトコルのエラーは `McpProtocolException`（メッセージは `Request failed (remote): …`）。実行中にプロセスが終了すると `ClientTransportClosedException`（メッセージに標準エラーの最後の出力が続く）。
- 実行を取り消しても（`CancellationToken`）、セッションはそのまま使い続けられる。同じセッションで複数のツールを同時に実行できる。
- 日本語・絵文字（サロゲートペア）を含む引数・結果、`&`・`<`・`"` を含む環境変数の値は、そのまま受け渡しできた。
- SDK を使わずに Node.js で書いた最小の MCP サーバー（1 行に 1 つの JSON-RPC）でも、起動・ツールの実行・異常終了からの起動し直しを確認した。

## テストの範囲

- `PluginManifestLoader`（必須項目・型・各項目の制限・既定値の型・重なり・コメントと末尾のカンマ・BOM・フォルダーの順・id の重なり）、`CommandResolver`、`McpResultFormatter`、`LibStrings`、`McpHostException` はユニットテストで網羅している。
- `PluginHost` は、接続を差し替えたテスト（`Fakes/FakePluginConnection`）で、起動・最初の起動を待つこと・起動し直しの回数と上限・異常終了・停止（待っている間・接続している途中を含む）・ツールの実行とエラー・言語の切り替え・通知先の例外をテストしている。
- 実際のプロセスを起動する結合テスト（`Services/McpPluginConnectionTests`）で、テスト用の MCP サーバー（`McpHostLibTestServer`）を使い、ツール・プロンプトの一覧、各種の結果、環境変数・作業フォルダー、起動の失敗（コマンドがない・すぐ終了する・応答しない）、同時の実行、取り消し、異常終了からの起動し直し、停止でプロセスが終わることを確かめている。

## 利用側での利用

利用側（`DiscordLLMChatBot`）は、フェーズ 9〜10 で本ライブラリを取り込み、実環境での動作確認まで終えている。本ライブラリ側の変更は必要なかった。

- タスク 9-3: `PluginManifestLoader.LoadAll` と `IPluginHost` を `PluginService` から使い、プラグインのツール・コマンド・プロンプトを、権限・スラッシュコマンド・プリセットに取り込んだ。状態の変化（`StateChanged`）はログに記録している。
- タスク 9-4: 「プラグイン」画面（有効化の確認、`settings` からの設定の入力欄、`secret` 型の暗号化保存）を作った。有効化と設定値の保存は利用側が行い、本ライブラリには起動するプラグインと環境変数だけを渡す。
- フェーズ 10: 利用側にサンプルのプラグインを置いた（`samples/plugins/`。Python の SDK `mcp` 2.3.0 の `example.dice` と、C# の SDK `ModelContextProtocol` 2.3.1 の `example.notes`）。どちらも本ライブラリの `PluginHost` で起動でき、ツールの実行（`isError` の結果を含む）、引数のないプロンプトの取得、設定の環境変数の受け渡しができることを確かめた。
  - 利用側のテスト（`DiscordLLMChatBotTests/Samples/SamplePluginTests`）は、`example.notes` を実際の `PluginHost` で起動している。

## 今後の予定

- 一覧の変更の通知（`notifications/tools/list_changed` など）への対応（必要になったら）
- リモートの MCP サーバー（HTTP で接続する方式）への対応（利用側の仕様 7.6.6。必要になったら）
