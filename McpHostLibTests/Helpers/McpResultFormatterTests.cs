using System.Globalization;
using System.Text.Json;
using McpHostLib.Helpers;
using McpHostLib.Models;
using ModelContextProtocol.Protocol;

namespace McpHostLibTests.Helpers
{
    public class McpResultFormatterTests
    {
        private static readonly CultureInfo English = CultureInfo.GetCultureInfo("en");

        [Fact]
        public void FormatToolResult_TextBlocks_JoinedWithNewline()
        {
            CallToolResult result = new CallToolResult
            {
                Content = new List<ContentBlock> { new TextContentBlock { Text = "1 行目" }, new TextContentBlock { Text = "2 行目" } },
            };

            Assert.Equal(new PluginToolResult("1 行目\n2 行目", false), McpResultFormatter.FormatToolResult(result, null));
        }

        [Fact]
        public void FormatToolResult_NonTextBlocks()
        {
            CallToolResult result = new CallToolResult
            {
                Content = new List<ContentBlock>
                {
                    ImageContentBlock.FromBytes(new byte[] { 1 }, "image/png"),
                    AudioContentBlock.FromBytes(new byte[] { 1 }, "audio/wav"),
                    new ResourceLinkBlock { Uri = "https://example.com/a", Name = "a" },
                    new EmbeddedResourceBlock { Resource = new TextResourceContents { Uri = "file:///a.txt", Text = "埋め込み" } },
                    new EmbeddedResourceBlock { Resource = BlobResourceContents.FromBytes(new byte[] { 1 }, "file:///a.bin", "application/octet-stream") },
                },
            };

            Assert.Equal(
                "（画像は省略しました）\n（音声は省略しました）\nhttps://example.com/a\n埋め込み\n（テキストにできない内容は省略しました）",
                McpResultFormatter.FormatToolResult(result, null).Text);
            Assert.Equal(
                "(image omitted)\n(audio omitted)\nhttps://example.com/a\n埋め込み\n(non-text content omitted)",
                McpResultFormatter.FormatToolResult(result, English).Text);
        }

        [Fact]
        public void FormatToolResult_IsError()
        {
            CallToolResult result = new CallToolResult { Content = new List<ContentBlock> { new TextContentBlock { Text = "失敗" } }, IsError = true };

            Assert.Equal(new PluginToolResult("失敗", true), McpResultFormatter.FormatToolResult(result, null));
        }

        [Fact]
        public void FormatToolResult_OnlyStructuredContent_CompactJsonWithoutEscapingJapanese()
        {
            CallToolResult result = new CallToolResult
            {
                Content = new List<ContentBlock>(),
                StructuredContent = JsonDocument.Parse("""{ "temp": 21.5, "city": "東京" }""").RootElement.Clone(),
            };

            Assert.Equal("""{"temp":21.5,"city":"東京"}""", McpResultFormatter.FormatToolResult(result, null).Text);
        }

        [Fact]
        public void FormatToolResult_ContentAndStructured_UsesContent()
        {
            CallToolResult result = new CallToolResult
            {
                Content = new List<ContentBlock> { new TextContentBlock { Text = "21.5 度" } },
                StructuredContent = JsonDocument.Parse("""{"temp":21.5}""").RootElement.Clone(),
            };

            Assert.Equal("21.5 度", McpResultFormatter.FormatToolResult(result, null).Text);
        }

        [Fact]
        public void FormatToolResult_Empty()
        {
            Assert.Equal(new PluginToolResult("", false), McpResultFormatter.FormatToolResult(new CallToolResult { Content = new List<ContentBlock>() }, null));
        }

        [Fact]
        public void FormatPrompt_JoinsTextMessagesWithBlankLine()
        {
            GetPromptResult result = new GetPromptResult
            {
                Messages = new List<PromptMessage>
                {
                    new PromptMessage { Role = Role.User, Content = new TextContentBlock { Text = "あなたは海賊です。" } },
                    new PromptMessage { Role = Role.User, Content = ImageContentBlock.FromBytes(new byte[] { 1 }, "image/png") },
                    new PromptMessage { Role = Role.Assistant, Content = new TextContentBlock { Text = "了解だぜ。" } },
                },
            };

            Assert.Equal("あなたは海賊です。\n\n了解だぜ。", McpResultFormatter.FormatPrompt(result));
        }
    }
}
