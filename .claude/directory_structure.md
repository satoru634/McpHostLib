# ディレクトリ構成

```
McpHostLib/                                 <- リポジトリルート
  McpHostLib.sln
  CLAUDE.md
  LICENSE
  .claude/                                  <- Claude Code 向けドキュメント
  McpHostLib/                               <- クラスライブラリ（net8.0、ModelContextProtocol.Core）
    McpHostLib.csproj
    McpHostException.cs                     <- 本ライブラリが送出する例外
  McpHostLibTests/                          <- xUnit v3 テストプロジェクト（本体と同じ名前空間構成）
    McpHostLibTests.csproj
    McpHostExceptionTests.cs
```
