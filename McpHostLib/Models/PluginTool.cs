using System.Text.Json;

namespace McpHostLib.Models
{
    /// <summary>
    /// プラグインが公開するツール（MCP の <c>tools/list</c> の 1 件）。
    /// </summary>
    /// <param name="Name">ツールの名前（プラグインの中での名前）</param>
    /// <param name="Description">説明（ない場合は空文字列）</param>
    /// <param name="InputSchema">引数の型（JSON Schema）</param>
    public sealed record PluginTool(string Name, string Description, JsonElement InputSchema);

    /// <summary>
    /// プラグインが公開するプロンプト（MCP の <c>prompts/list</c> の 1 件）。
    /// </summary>
    /// <param name="Name">プロンプトの名前</param>
    /// <param name="Description">説明（ない場合は空文字列）</param>
    /// <param name="HasArguments">引数を持つかどうか（利用側の仕様 7.3 では、引数を持たないものだけをプリセットにする）</param>
    public sealed record PluginPrompt(string Name, string Description, bool HasArguments);

    /// <summary>
    /// ツールの実行結果（利用側の仕様 7.6.5）。
    /// </summary>
    /// <param name="Text">結果の本文</param>
    /// <param name="IsError">ツールが失敗を返したかどうか（MCP の <c>isError</c>）</param>
    public sealed record PluginToolResult(string Text, bool IsError);
}
