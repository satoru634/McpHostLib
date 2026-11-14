using McpHostLib;

namespace McpHostLibTests
{
    public class McpHostExceptionTests
    {
        [Fact]
        public void Constructor_SetsMessageAndInnerException()
        {
            InvalidOperationException inner = new InvalidOperationException("inner");

            McpHostException ex = new McpHostException("プラグインを起動できませんでした。", inner);

            Assert.Equal("プラグインを起動できませんでした。", ex.Message);
            Assert.Same(inner, ex.InnerException);
        }

        [Fact]
        public void Constructor_WithoutInnerException_InnerIsNull()
        {
            McpHostException ex = new McpHostException("message");

            Assert.Null(ex.InnerException);
        }

        [Fact]
        public void McpSdk_IsReferenced()
        {
            // MCP の C# SDK（ModelContextProtocol.Core）を参照できていることを確かめる
            Assert.Equal("ModelContextProtocol.Core", typeof(ModelContextProtocol.Client.McpClient).Assembly.GetName().Name);
        }
    }
}
