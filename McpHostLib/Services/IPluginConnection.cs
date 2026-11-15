using System.Globalization;
using McpHostLib.Models;
using McpHostLib.Resources;

namespace McpHostLib.Services
{
    /// <summary>
    /// 起動済みのプラグイン 1 つとの接続（MCP のセッションとプロセス）。破棄すると、プロセスを終了する。
    /// </summary>
    internal interface IPluginConnection : IAsyncDisposable
    {
        /// <summary>起動したときに取得したツールの一覧。</summary>
        IReadOnlyList<PluginTool> Tools { get; }

        /// <summary>起動したときに取得したプロンプトの一覧。</summary>
        IReadOnlyList<PluginPrompt> Prompts { get; }

        /// <summary>
        /// 接続が終わったとき（プロセスが終了した・破棄した）に完了する。結果は、終わったときの情報。
        /// </summary>
        Task<PluginFailureInfo> Completion { get; }

        /// <summary>ツールを実行する。</summary>
        Task<PluginToolResult> CallToolAsync(string toolName, IReadOnlyDictionary<string, object?>? arguments, CultureInfo? culture, CancellationToken cancellationToken);

        /// <summary>プロンプトを取得し、本文にする。</summary>
        Task<string> GetPromptTextAsync(string promptName, CancellationToken cancellationToken);
    }

    /// <summary>
    /// プラグインとの接続を作る（プロセスの起動から、ツール・プロンプトの一覧の取得まで。利用側の仕様 7.6.4）。
    /// </summary>
    internal interface IPluginConnectionFactory
    {
        /// <summary>
        /// プラグインを起動して接続する。起動できなかった場合は <see cref="PluginStartException"/> を送出する。
        /// <paramref name="cancellationToken"/> で中断した場合は <see cref="OperationCanceledException"/> を送出する。
        /// </summary>
        Task<IPluginConnection> ConnectAsync(PluginStartInfo startInfo, PluginHostOptions options, CultureInfo? culture, CancellationToken cancellationToken);
    }

    /// <summary>
    /// プラグインの起動の失敗・終了の情報（ログの詳細にする）。
    /// </summary>
    /// <param name="Reason">理由（表示言語。null の場合は「プロセスが終了しました」）</param>
    /// <param name="ExitCode">終了コード（分かる場合）</param>
    /// <param name="StandardErrorTail">標準エラーの最後の出力（最大 10 行）</param>
    internal sealed record PluginFailureInfo(string? Reason, int? ExitCode, IReadOnlyList<string> StandardErrorTail)
    {
        /// <summary>
        /// ログの詳細の文字列にする（理由・終了コード・標準エラーの最後の出力を、1 行ずつ）。
        /// </summary>
        public string Format(CultureInfo? culture)
        {
            List<string> lines = new List<string> { Reason ?? LibStrings.Get("Detail_ProcessExited", culture) };
            if (ExitCode is int exitCode)
            {
                lines.Add(LibStrings.Format("Detail_ExitCode", culture, exitCode));
            }

            if (StandardErrorTail.Count > 0)
            {
                lines.Add(LibStrings.Get("Detail_StandardErrorTail", culture));
                lines.AddRange(StandardErrorTail);
            }

            return string.Join("\n", lines);
        }
    }

    /// <summary>
    /// プラグインを起動できなかったことを伝える内部用の例外。
    /// </summary>
    internal sealed class PluginStartException : Exception
    {
        public PluginStartException(PluginFailureInfo info, Exception? innerException = null)
            : base(info.Reason, innerException)
        {
            Info = info;
        }

        /// <summary>起動の失敗の情報。</summary>
        public PluginFailureInfo Info { get; }
    }
}
