namespace McpHostLib
{
    /// <summary>
    /// <see cref="McpHostException"/> の原因の種類。
    /// </summary>
    public enum McpHostErrorKind
    {
        /// <summary>プラグインを起動できなかった（コマンドが見つからない、MCP の初期化に失敗した・時間内に終わらなかったなど）。</summary>
        StartFailed,

        /// <summary>指定したプラグインが動いていない（起動していない、起動中・再起動中、使えなくなったなど）。</summary>
        NotRunning,

        /// <summary>プラグインへの要求（ツールの実行・プロンプトの取得）に失敗した（プロトコルのエラー、実行中のプロセスの終了など）。</summary>
        RequestFailed,
    }

    /// <summary>
    /// McpHostLib が外部に公開する例外。プラグインのプロセスや MCP の通信などに由来する例外は
    /// <see cref="Exception.InnerException"/> に格納する。
    /// </summary>
    public class McpHostException : Exception
    {
        /// <summary>原因の種類。</summary>
        public McpHostErrorKind Kind { get; }

        /// <summary>
        /// 原因の種類とメッセージを指定して初期化する。
        /// </summary>
        /// <param name="kind">原因の種類</param>
        /// <param name="message">エラーメッセージ</param>
        /// <param name="innerException">原因となった例外</param>
        public McpHostException(McpHostErrorKind kind, string message, Exception? innerException = null)
            : base(message, innerException)
        {
            Kind = kind;
        }
    }
}
