namespace McpHostLib
{
    /// <summary>
    /// McpHostLib が外部に公開する例外。プラグインのプロセスや MCP の通信などに由来する例外は
    /// <see cref="Exception.InnerException"/> に格納する。
    /// </summary>
    /// <remarks>
    /// 原因の種類（マニフェストの誤り・起動の失敗・通信の失敗など）は、プラグインの管理と MCP クライアントを実装するときに加える。
    /// </remarks>
    public class McpHostException : Exception
    {
        /// <summary>
        /// メッセージを指定して初期化する。
        /// </summary>
        /// <param name="message">エラーメッセージ</param>
        /// <param name="innerException">原因となった例外</param>
        public McpHostException(string message, Exception? innerException = null)
            : base(message, innerException)
        {
        }
    }
}
