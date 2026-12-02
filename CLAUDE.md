# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## プロジェクト概要

[MCP（Model Context Protocol）](https://modelcontextprotocol.io/) 方式のプラグインを扱うホストライブラリ。プラグインのマニフェスト（`plugin.json`）の読み込み、プラグインのプロセスの起動・停止・再起動、MCP クライアント（標準入出力で通信し、ツール・プロンプトの一覧の取得、ツールの実行、プロンプトの取得を行う）を提供する。

**MCP 方式のプラグインに関するクラスのみ** を置く。Discord・Ollama などの外部サービスや UI（WPF など）に関するコードは置かない。MCP の通信には、公式の C# SDK（`ModelContextProtocol.Core`）を使う。

主な利用先は `DiscordLLMChatBot`（WPF アプリ）で、同リポジトリに Git submodule（`McpHostLib/`）として取り込まれている。機能仕様は利用側リポジトリの `.claude/specification.md` に定められており（主に 7.6・7.8）、本ライブラリの各クラスのコメントにある「仕様 x.x」はその章番号を指す。

## 詳細ドキュメント

タスク開始前に、関連するドキュメントを確認すること。

- 実装状況: @.claude/implementation_status.md
- 技術スタック・設計: @.claude/tech_stack.md
- ディレクトリ構成: @.claude/directory_structure.md
- クラス関係図（Mermaid。クラスの依存関係と主なメンバー）: `.claude/class_diagram.md`

クラス関係図は分量が多いため、常には読み込まない（`@` を付けていない）。クラスの役割や依存関係を調べるときに読むこと。

## ビルド・テスト

```powershell
# ビルド（ライブラリ・テストプロジェクト）
dotnet build McpHostLib.sln

# ユニットテスト実行（xUnit v3）
dotnet test McpHostLib.sln
# 単一テストのみ実行する場合
dotnet test McpHostLib.sln --filter "FullyQualifiedName~McpHostExceptionTests"
```

環境によっては `dotnet test` が xunit.v3 のテストを検出できないことがある（既知の環境依存事象）。その場合は `McpHostLibTests/bin/Debug/net8.0/McpHostLibTests.exe` を直接実行する（xunit.v3 の in-process ランナー）ことでテスト結果を確認できる。

結合テストは、テスト用の MCP サーバー（`McpHostLibTestServer`）のプロセスを実際に起動する（テストの出力フォルダーにコピーされる）。プラグインの管理の振る舞いは、接続をフェイク（`Fakes/FakePluginConnection`）に差し替えてテストする。

## 開発ルール

- ファイルの変更や追加を行う前に、作業ブランチを切ること。
- クラスを追加・変更したら、対応するユニットテストを追加すること（テストフレームワーク: xUnit v3、配置先: `McpHostLibTests/<同じ名前空間>/`）。
- ユニットテストがパスするまで次の実装に進まないこと。
- 指示があるまでコミットしないこと。
- ファイルやディレクトリ構成を変更した場合は、CLAUDE.md および `.claude` 配下に記載の該当箇所も変更する。
- 主な機能・公開 API の使い方・動作環境を変えた場合は、`README.md`（日本語）と `README.en.md`（英語）の両方を更新する。
- クラスを追加・削除した場合や、クラスの役割・依存関係・主なメンバーを変えた場合は、`.claude/class_diagram.md` も更新する。利用側リポジトリの `.claude/class_overview.md`・`.claude/class_diagram.md` にも本ライブラリのクラスを載せているため、利用側にも反映する。
- プルリクマージ後は、作業ブランチをローカル・リモート共に削除し、master ブランチを最新にする。利用側リポジトリの submodule 参照も更新する。

## コーディング規約

- 非同期メソッドは必ず `async`/`await` を使用（`Task.Result` / `.Wait()` 禁止）
- nullable 有効化済み（`Nullable` / `ImplicitUsings` 有効）
- 公開 API には日本語の XML ドキュメントコメントを付ける（`GenerateDocumentationFile` 有効）
- プラグインや MCP の通信に関するエラーは `McpHostException` に変換して送出する。ただし呼び出し元によるキャンセルは `OperationCanceledException` のまま送出する
- MCP の SDK の型は、なるべく公開 API に出さず、本ライブラリの型に詰め替えて渡す（利用側を SDK の変更から守り、テストでフェイクに差し替えやすくするため）
- 例外メッセージなど利用者の目に触れる文言は、コードに直接書かず、日本語（既定）と英語の両方のリソースに追加する。カルチャは利用側から渡された値を使う（利用側の仕様 2.8。`OllamaLib` / `DiscordBotLib` と同じ方式）
