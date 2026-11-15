using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using McpHostLib.Models;
using McpHostLib.Resources;
using ModelContextProtocol.Protocol;

namespace McpHostLib.Helpers
{
    /// <summary>
    /// MCP のツールの実行結果・プロンプトを、文字列にする（利用側の仕様 7.6.5）。
    /// </summary>
    internal static class McpResultFormatter
    {
        /// <summary>構造化した結果を 1 行の JSON にするときの書き出し方（日本語などをエスケープしない）。</summary>
        private static readonly JsonSerializerOptions StructuredContentOptions = new JsonSerializerOptions
        {
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
            WriteIndented = false,
        };

        /// <summary>
        /// ツールの実行結果を、本文と失敗かどうかにする。
        /// </summary>
        /// <param name="result">MCP の <c>tools/call</c> の結果</param>
        /// <param name="culture">テキストにできない内容の代わりに入れる文言の言語</param>
        public static PluginToolResult FormatToolResult(CallToolResult result, CultureInfo? culture)
        {
            IList<ContentBlock> content = result.Content ?? new List<ContentBlock>();
            string text;
            if (content.Count == 0 && result.StructuredContent is { } structured)
            {
                text = JsonSerializer.Serialize(structured, StructuredContentOptions);
            }
            else
            {
                text = string.Join("\n", content.Select(block => FormatBlock(block, culture)));
            }

            return new PluginToolResult(text, result.IsError == true);
        }

        /// <summary>
        /// プロンプトの各メッセージのテキストを、空行でつなぐ（テキスト以外の内容は使わない）。
        /// </summary>
        /// <param name="result">MCP の <c>prompts/get</c> の結果</param>
        public static string FormatPrompt(GetPromptResult result)
        {
            return string.Join("\n\n", (result.Messages ?? new List<PromptMessage>())
                .Select(m => m.Content)
                .OfType<TextContentBlock>()
                .Select(t => t.Text));
        }

        private static string FormatBlock(ContentBlock block, CultureInfo? culture)
        {
            return block switch
            {
                TextContentBlock text => text.Text,
                EmbeddedResourceBlock { Resource: TextResourceContents resource } => resource.Text,
                ResourceLinkBlock link => link.Uri,
                ImageContentBlock => LibStrings.Get("Result_ImageOmitted", culture),
                AudioContentBlock => LibStrings.Get("Result_AudioOmitted", culture),
                _ => LibStrings.Get("Result_ContentOmitted", culture),
            };
        }
    }
}
