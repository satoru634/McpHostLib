using McpHostLib;

namespace McpHostLibTests
{
    public class McpHostExceptionTests
    {
        [Fact]
        public void Constructor_SetsKindMessageAndInnerException()
        {
            InvalidOperationException inner = new InvalidOperationException("inner");

            McpHostException ex = new McpHostException(McpHostErrorKind.RequestFailed, "失敗しました。", inner);

            Assert.Equal(McpHostErrorKind.RequestFailed, ex.Kind);
            Assert.Equal("失敗しました。", ex.Message);
            Assert.Same(inner, ex.InnerException);
        }

        [Fact]
        public void Constructor_WithoutInnerException_InnerIsNull()
        {
            McpHostException ex = new McpHostException(McpHostErrorKind.NotRunning, "message");

            Assert.Equal(McpHostErrorKind.NotRunning, ex.Kind);
            Assert.Null(ex.InnerException);
        }
    }
}
