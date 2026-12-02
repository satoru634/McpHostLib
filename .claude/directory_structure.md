# ディレクトリ構成

```
McpHostLib/                                 <- リポジトリルート
  McpHostLib.sln
  README.md                                 <- リポジトリの説明（日本語。概要・主な機能・使い方・ビルドとテスト）
  README.en.md                              <- README.md の英語版
  CLAUDE.md
  LICENSE
  .claude/                                  <- Claude Code 向けドキュメント（実装状況・技術スタック・ディレクトリ構成・クラス関係図 class_diagram.md）
  McpHostLib/                               <- クラスライブラリ（net8.0、ModelContextProtocol.Core）
    McpHostLib.csproj
    McpHostException.cs                     <- 本ライブラリが送出する例外と、原因の種類（McpHostErrorKind）
    Helpers/
      CommandResolver.cs                    <- 起動する前にコマンドを探す（プラグインのフォルダー・PATH・PATHEXT）
      McpResultFormatter.cs                 <- ツールの実行結果・プロンプトを文字列にする
    Models/
      PluginManifest.cs                     <- マニフェストの内容・設定項目・スラッシュコマンド・読み込みの結果
      PluginStartInfo.cs                    <- 起動するプラグインと環境変数、PluginHost の動作の設定（PluginHostOptions）
      PluginState.cs                        <- プラグインの状態・状態の変化の種類・現在の状態・状態の変化の通知の引数
      PluginTool.cs                         <- ツール・プロンプト・ツールの実行結果
    Resources/
      Strings.resx                          <- 文言（日本語、既定）
      Strings.en.resx                       <- 文言（英語）
      LibStrings.cs                         <- 文言をカルチャ指定で取得する内部クラス
    Services/
      PluginManifestLoader.cs               <- plugins/ フォルダーからマニフェストを読み込んで検証する
      IPluginHost.cs                        <- プラグインの管理のインターフェース
      PluginHost.cs                         <- プラグインの起動・停止・起動し直し、ツールの実行・プロンプトの取得
      IPluginConnection.cs                  <- プラグインとの接続と、その作り方（内部）、起動の失敗・終了の情報
      McpPluginConnection.cs                <- MCP の SDK による接続の作り方と接続（内部）
  McpHostLibTestServer/                     <- 結合テスト用の MCP サーバー（コンソールアプリ、ModelContextProtocol.Core）
    McpHostLibTestServer.csproj
    Program.cs
  McpHostLibTests/                          <- xUnit v3 テストプロジェクト（本体と同じ名前空間構成）
    McpHostLibTests.csproj                  <- McpHostLibTestServer も参照する（出力フォルダーに exe をコピーする）
    McpHostExceptionTests.cs
    Fakes/
      FakePluginConnection.cs               <- 呼び出しを記録するプラグインとの接続と、起動の結果を順に返す接続の作り方
      TestPlugins.cs                        <- テスト用のマニフェストと、状態の変化を記録する仕組み（EventRecorder）
    Helpers/
      CommandResolverTests.cs
      McpResultFormatterTests.cs
    Resources/
      LibStringsTests.cs                    <- 日本語・英語・フォールバック、書式、キーと埋め込む値の一致
    Services/
      PluginManifestLoaderTests.cs
      PluginHostTests.cs                    <- 接続を差し替えた、起動・起動し直し・停止・ツールの実行のテスト
      McpPluginConnectionTests.cs           <- テスト用の MCP サーバーを実際に起動する結合テスト
```
