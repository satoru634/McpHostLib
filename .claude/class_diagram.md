# クラス関係図

本ライブラリ（`McpHostLib`）のクラスの関係を、Mermaid で示す。公開 API の使い方・設計の方針は `tech_stack.md`、ファイルの置き場所は `directory_structure.md` を参照すること。

- 対象は製品コード（`McpHostLib/`）。テストプロジェクトと、結合テスト用の MCP サーバー（`McpHostLibTestServer`）は含めない。
- 図は領域ごとに分けている。各図には、その領域の理解に必要なクラスと主なメンバーだけを載せる（メンバーは抜粋）。
- `<<internal>>` は利用側から見えない型、`<<private>>` は `PluginHost` の中に入れ子で定義した型、`<<MCP SDK>>` は `ModelContextProtocol.Core` の型（本ライブラリの外のもの）を示す。
- 矢印の意味:

| 記法 | 意味 |
|---|---|
| `A <\|.. B` | B が A（インターフェース）を実装する |
| `A <\|-- B` | B が A を継承する |
| `A *-- B` | A が B を持つ（入れ子・所有） |
| `A --> B` | A が B を参照する（コンストラクターで受け取る、フィールドで持つ） |
| `A ..> B` | A が B を使う・作る（引数・戻り値・一時的な利用） |

- クラスを追加・削除したり、依存関係を変えたりしたときは、本書も更新すること。

## 目次

1. [マニフェストの読み込み](#1-マニフェストの読み込み)
2. [プラグインの管理（PluginHost）](#2-プラグインの管理pluginhost)
3. [プラグインとの接続（内部）](#3-プラグインとの接続内部)

---

## 1. マニフェストの読み込み

`PluginManifestLoader.LoadAll` は、`plugins/` の直下のフォルダーを名前の順に読み、読み込めたマニフェストと、読み込めなかったフォルダーの理由を返す。プロセスは起動しない。

```mermaid
classDiagram
    direction LR

    class PluginManifestLoader {
        <<static>>
        +LoadAll(pluginsDirectory, culture) PluginDiscoveryResult$
        ~NormalizeId(id) string$
        ~Parse(json, directory, culture) PluginManifest$
        -Load(directory, culture) PluginManifest$
        -ParseSettings(root, culture) IReadOnlyList~PluginSettingDefinition~$
        -ParseSlashCommands(root, culture) IReadOnlyList~PluginSlashCommandDefinition~$
    }
    class ManifestException {
        <<internal>>
    }
    class PluginDiscoveryResult {
        <<record>>
        +Manifests IReadOnlyList~PluginManifest~
        +Errors IReadOnlyList~PluginLoadError~
    }
    class PluginLoadError {
        <<record>>
        +Directory string
        +Message string
    }
    class PluginManifest {
        <<record>>
        +Id string
        +Name string
        +Version string
        +Author string
        +Description string?
        +Command string
        +Args IReadOnlyList~string~
        +Settings IReadOnlyList~PluginSettingDefinition~
        +SlashCommands IReadOnlyList~PluginSlashCommandDefinition~
        +Directory string
    }
    class PluginSettingDefinition {
        <<record>>
        +Key string
        +Label string
        +Type PluginSettingType
        +DefaultValue string?
        +Description string?
        +Choices IReadOnlyList~string~
    }
    class PluginSettingType {
        <<enumeration>>
        String
        Secret
        Number
        Boolean
        Choice
    }
    class PluginSlashCommandDefinition {
        <<record>>
        +Tool string
        +Name string
        +Description string
    }
    class LibStrings {
        <<internal>>
        +Get(key, culture) string$
        +Format(key, culture, args) string$
    }

    PluginManifestLoader ..> PluginDiscoveryResult : 返す
    PluginManifestLoader ..> PluginManifest : Parse で作る
    PluginManifestLoader ..> ManifestException : 検証の失敗
    PluginManifestLoader ..> PluginLoadError : ManifestException から作る
    PluginManifestLoader ..> LibStrings : 読み込めない理由の文言
    PluginDiscoveryResult *-- PluginManifest
    PluginDiscoveryResult *-- PluginLoadError
    PluginManifest *-- PluginSettingDefinition
    PluginManifest *-- PluginSlashCommandDefinition
    PluginSettingDefinition --> PluginSettingType
```

- `ManifestException` は `PluginManifestLoader` の中に入れ子で定義した内部の例外。`plugin.json` がない・JSON として読めない・項目が制限を満たさない・id が重なる、のいずれも `ManifestException` にし、`LoadAll` が捕まえて `PluginLoadError`（フォルダーのフルパスと理由）にする。`LoadAll` 自体は、`plugins/` がなくても例外を投げない（空の結果を返す）。
- id の重なりは、`NormalizeId`（`.`・`-` を `_` にしたもの）で比べる。後から読んだフォルダーを読み込めないものとする。
- `PluginSettingDefinition.DefaultValue` は、型によらず文字列で持つ（`number` は数値の文字列、`boolean` は `true` / `false`）。`Choices` は `choice` 型のときだけ値を持ち、それ以外は空。
- `PluginManifest` の文字列は前後の空白を取り除いたもの、`Directory` はプラグインのフォルダーのフルパス。
- `LibStrings` は `Resources/Strings.resx`（日本語、既定）と `Strings.en.resx`（英語）から文言を取り出す。例外・通知の文言を作るすべてのクラスが使うが、2 章以降の図では省く。

---

## 2. プラグインの管理（PluginHost）

利用側は `IPluginHost` を通して、プラグインを起動・停止し、ツールを実行する。プラグインごとの起動・監視・起動し直しは、入れ子のクラス `PluginRunner` が受け持つ。

```mermaid
classDiagram
    direction TB

    class IAsyncDisposable {
        <<interface>>
        +DisposeAsync() ValueTask
    }
    class IPluginHost {
        <<interface>>
        +Culture CultureInfo?
        +StateChanged event
        +GetPlugins() IReadOnlyList~PluginStatus~
        +StartAsync(plugins, cancellationToken) Task
        +StopAsync() Task
        +CallToolAsync(pluginId, toolName, arguments, cancellationToken) Task~PluginToolResult~
        +GetPromptTextAsync(pluginId, promptName, cancellationToken) Task~string~
    }
    class PluginHost {
        -PluginHostOptions _options
        -IPluginConnectionFactory _factory
        -SemaphoreSlim _lifecycleLock
        -Session? _session
        -object _sessionLock
        +PluginHost(options)
        ~PluginHost(options, factory)
        -GetRunningConnection(pluginId) tuple
        -StopCoreAsync() Task
        -Raise(runner, kind, state, message, detail) void
    }
    class Session {
        <<private>>
        +Runners IReadOnlyList~PluginRunner~
        +Stop CancellationTokenSource
    }
    class PluginRunner {
        <<private>>
        -PluginStartInfo _startInfo
        -object _lock
        -PluginState _state
        -IPluginConnection? _connection
        -int _restartCount
        +Id string
        +Name string
        +FirstAttempt Task
        +Completion Task
        +Start(stop) void
        +GetStatus() PluginStatus
        +GetConnection() IPluginConnection?
        +TakeConnection() IPluginConnection?
        -RunAsync(stop) Task
        -NotifyFailure(kind, messageKey, failure) void
        -WaitToRestartAsync(stop) Task~bool~
    }
    class PluginHostOptions {
        +ClientName string
        +ClientVersion string
        +StartTimeout TimeSpan
        +RestartDelay TimeSpan
        +MaxRestarts int
    }
    class PluginStartInfo {
        <<record>>
        +Manifest PluginManifest
        +EnvironmentVariables IReadOnlyDictionary?
    }
    class PluginManifest {
        <<record>>
    }
    class PluginStatus {
        <<record>>
        +Id string
        +Name string
        +State PluginState
        +Tools IReadOnlyList~PluginTool~
        +Prompts IReadOnlyList~PluginPrompt~
        +RestartCount int
    }
    class PluginState {
        <<enumeration>>
        Starting
        Running
        WaitingToRestart
        Failed
        Stopped
    }
    class PluginStateChangedEventArgs {
        +PluginId string
        +PluginName string
        +Kind PluginEventKind
        +State PluginState
        +Message string
        +Detail string?
    }
    class PluginEventKind {
        <<enumeration>>
        Started
        StartFailed
        Exited
        Restarting
        GaveUp
        Stopped
    }
    class PluginTool {
        <<record>>
        +Name string
        +Description string
        +InputSchema JsonElement
    }
    class PluginPrompt {
        <<record>>
        +Name string
        +Description string
        +HasArguments bool
    }
    class PluginToolResult {
        <<record>>
        +Text string
        +IsError bool
    }
    class Exception
    class McpHostException {
        +Kind McpHostErrorKind
        +McpHostException(kind, message, innerException)
    }
    class McpHostErrorKind {
        <<enumeration>>
        StartFailed
        NotRunning
        RequestFailed
    }
    class IPluginConnectionFactory {
        <<internal>>
        <<interface>>
    }
    class IPluginConnection {
        <<internal>>
        <<interface>>
    }

    IAsyncDisposable <|-- IPluginHost
    IPluginHost <|.. PluginHost
    Exception <|-- McpHostException
    PluginHost --> PluginHostOptions
    PluginHost --> IPluginConnectionFactory
    PluginHost *-- Session : StartAsync ごとに作り直す
    Session *-- PluginRunner : プラグインごと
    PluginRunner --> PluginHost : 接続の作成・通知
    PluginRunner --> PluginStartInfo
    PluginRunner --> IPluginConnection : 起動 → 終了を待つ → 起動し直す
    PluginRunner --> PluginState
    PluginRunner ..> PluginStatus : GetStatus
    PluginStartInfo --> PluginManifest
    PluginHost ..> PluginStartInfo : StartAsync で受け取る
    PluginHost ..> PluginStatus : GetPlugins
    PluginHost ..> PluginStateChangedEventArgs : StateChanged
    PluginHost ..> PluginToolResult : CallToolAsync
    PluginHost ..> McpHostException : 送出
    PluginStateChangedEventArgs --> PluginEventKind
    PluginStateChangedEventArgs --> PluginState
    PluginStatus --> PluginState
    PluginStatus *-- PluginTool
    PluginStatus *-- PluginPrompt
    McpHostException --> McpHostErrorKind
```

- `EnvironmentVariables` の型は `IReadOnlyDictionary<string, string>?`（プラグインに加える環境変数。利用側が設定値から作る）。
- `PluginHost` の公開のコンストラクターは、接続の作り方に `McpPluginConnectionFactory`（3 章）を使う。`internal` のコンストラクターは、テストで接続をフェイクに差し替えるためのもの。`PluginHostOptions` の既定値は、起動の時間の上限 30 秒・起動し直す前に待つ時間 2 秒・起動し直す回数の上限 3 回。
- `StartAsync` は、`_lifecycleLock` の中で、前の `Session` を止めて（`StopCoreAsync`）から新しい `Session` を作り、各 `PluginRunner` を `Start`（スレッドプールで `RunAsync`）する。ロックを放してから、すべての `FirstAttempt`（最初の起動が成功・失敗・中断で終わったとき）を待つ。同じ id のプラグインを 2 つ渡すと `ArgumentException` になる。
- `StopAsync`（`StopCoreAsync`）は、`Session.Stop` を取り消し、各 `PluginRunner` から `TakeConnection` で接続を取り出して閉じ、すべての `Completion` を待ってから、動いていたプラグインについて `Stopped` を通知する。
- `_session` の参照は `_sessionLock`、各 `PluginRunner` の状態と接続は自身の `_lock` で保護する。`GetPlugins`・`CallToolAsync` は、起動・停止のロック（`_lifecycleLock`）を待たずに呼べる。
- `CallToolAsync`・`GetPromptTextAsync` は、`GetRunningConnection` で `Running` のプラグインの接続を探し、なければ `NotRunning`、要求が失敗すれば `RequestFailed` の `McpHostException` を投げる。呼び出し元の中断は `OperationCanceledException` のまま投げる。引数がオブジェクトでない場合も `RequestFailed` にする。`McpHostErrorKind.StartFailed` は定義だけあり、今のコードでは送出していない（起動の失敗は `StateChanged` の `StartFailed` で知らせる）。
- `Raise` は、`StateChanged` の通知先を 1 つずつ呼び、通知先が投げた例外は握りつぶす（ほかの通知先とプラグインの監視を止めないため）。`StateChanged` は `PluginRunner` を動かしているスレッド（スレッドプール）から発生する。
- 状態の遷移（`PluginState` と、そのときに通知する `PluginEventKind`）は、利用側リポジトリの `.claude/state_diagram.md` の 2 章にある。

---

## 3. プラグインとの接続（内部）

プロセスの起動と MCP の通信は、内部のインターフェース `IPluginConnectionFactory` / `IPluginConnection` の後ろに隠している。`PluginHost` は SDK の型を直接扱わない。

```mermaid
classDiagram
    direction TB

    class IPluginConnectionFactory {
        <<internal>>
        <<interface>>
        +ConnectAsync(startInfo, options, culture, cancellationToken) Task~IPluginConnection~
    }
    class IPluginConnection {
        <<internal>>
        <<interface>>
        +Tools IReadOnlyList~PluginTool~
        +Prompts IReadOnlyList~PluginPrompt~
        +Completion Task~PluginFailureInfo~
        +CallToolAsync(toolName, arguments, culture, cancellationToken) Task~PluginToolResult~
        +GetPromptTextAsync(promptName, cancellationToken) Task~string~
        +DisposeAsync() ValueTask
    }
    class McpPluginConnectionFactory {
        <<internal>>
        +StandardErrorTailLines int$
        ~FirstLine(message) string$
        ~DisposeQuietlyAsync(disposable) Task$
    }
    class McpPluginConnection {
        <<internal>>
        -McpClient _client
        +McpPluginConnection(client, tools, prompts, stderr)
        -WaitForCompletionAsync(client, stderr) Task~PluginFailureInfo~$
    }
    class StandardErrorBuffer {
        <<internal>>
        -Queue~string~ _lines
        +Add(line) void
        +Snapshot() IReadOnlyList~string~
    }
    class PluginFailureInfo {
        <<internal>>
        <<record>>
        +Reason string?
        +ExitCode int?
        +StandardErrorTail IReadOnlyList~string~
        +Format(culture) string
    }
    class PluginStartException {
        <<internal>>
        +Info PluginFailureInfo
    }
    class CommandResolver {
        <<internal>>
        <<static>>
        +Resolve(command, workingDirectory, pathVariable, pathExtVariable) string?$
    }
    class McpResultFormatter {
        <<internal>>
        <<static>>
        +FormatToolResult(result, culture) PluginToolResult$
        +FormatPrompt(result) string$
    }
    class McpClient {
        <<MCP SDK>>
    }
    class StdioClientTransport {
        <<MCP SDK>>
    }
    class PluginStartInfo {
        <<record>>
    }
    class PluginToolResult {
        <<record>>
    }

    IPluginConnectionFactory <|.. McpPluginConnectionFactory
    IPluginConnection <|.. McpPluginConnection
    McpPluginConnectionFactory ..> PluginStartInfo : 受け取る
    McpPluginConnectionFactory ..> CommandResolver : 起動の前にコマンドを探す
    McpPluginConnectionFactory ..> StdioClientTransport : 作る
    McpPluginConnectionFactory ..> McpClient : CreateAsync・一覧の取得
    McpPluginConnectionFactory ..> StandardErrorBuffer : 作る
    McpPluginConnectionFactory ..> McpPluginConnection : 作る
    McpPluginConnectionFactory ..> PluginStartException : 起動の失敗
    StdioClientTransport ..> StandardErrorBuffer : 標準エラーの行
    McpPluginConnection --> McpClient
    McpPluginConnection ..> StandardErrorBuffer : 終了時の最後の出力
    McpPluginConnection ..> McpResultFormatter : 結果を文字列に
    McpPluginConnection ..> PluginFailureInfo : Completion
    McpResultFormatter ..> PluginToolResult : 作る
    PluginStartException --> PluginFailureInfo
```

- `ConnectAsync` の流れ: `CommandResolver.Resolve` でコマンドを探す（見つからなければ `PluginStartException`）→ `StdioClientTransport` を作る（作業フォルダーはプラグインのフォルダー、環境変数は `EnvironmentVariables`、標準エラーの各行は `StandardErrorBuffer.Add` へ）→ `McpClient.CreateAsync` で初期化 → 初期化の応答の `capabilities` にあるものだけ `tools/list`・`prompts/list` を取得 → `McpPluginConnection` を返す。全体に `PluginHostOptions.StartTimeout` を適用し、失敗・時間切れは、理由・終了コード・標準エラーの最後の 10 行を `PluginFailureInfo` にして `PluginStartException` で投げる。
- `CommandResolver.Resolve` は、パスを含む名前ならそのパス（相対パスはプラグインのフォルダーから）、含まない名前ならプラグインのフォルダーと PATH を探し、拡張子がなければ PATHEXT の拡張子を補う。プラグインのフォルダーで見つかったものはフルパスを、PATH で見つかったものは名前のまま返す。
- `McpPluginConnection.Completion` は、プロセスが終わったとき（`McpClient.Completion`）に、終了コードと標準エラーの最後の出力から作った `PluginFailureInfo` で完了する。`PluginRunner` はこれを待ち、停止の指示なしに完了したら異常終了として起動し直す。
- `PluginFailureInfo.Format` は、理由・終了コード・標準エラーの最後の出力を表示言語の文言でつないだ詳細（`PluginStateChangedEventArgs.Detail` に入る）を作る。
- `McpResultFormatter.FormatToolResult` は、`content` のテキスト・テキストのリソース・リソースへのリンク（URI）を改行でつなぎ、テキストにできないもの（画像・音声など）は表示言語の代わりの文言にする。内容が空で `structuredContent` があれば、その JSON（1 行）を本文にする。`isError` は `PluginToolResult.IsError` に写す。`FormatPrompt` は、各メッセージのテキストを空行でつなぐ。
- `FirstLine` は例外のメッセージの 1 行目を取り出す（`McpHostException` のメッセージに使う）。`DisposeQuietlyAsync` は、閉じるときの例外を握りつぶす（停止を止めないため）。
