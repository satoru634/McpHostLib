namespace McpHostLib.Models
{
    /// <summary>
    /// プラグインの状態。
    /// </summary>
    public enum PluginState
    {
        /// <summary>起動している途中（最初の起動、または起動し直している途中）。</summary>
        Starting,

        /// <summary>起動済みで、ツールの実行・プロンプトの取得ができる。</summary>
        Running,

        /// <summary>起動に失敗したか異常終了したため、起動し直す前に待っている。</summary>
        WaitingToRestart,

        /// <summary>起動し直す回数の上限に達したため、使えない（ボットを停止するまで）。</summary>
        Failed,

        /// <summary>停止した。</summary>
        Stopped,
    }

    /// <summary>
    /// プラグインの状態の変化の種類（利用側の仕様 7.6.4。利用側がログに記録する）。
    /// </summary>
    public enum PluginEventKind
    {
        /// <summary>起動した。</summary>
        Started,

        /// <summary>起動に失敗した。</summary>
        StartFailed,

        /// <summary>停止の指示なしにプロセスが終了した（異常終了）。</summary>
        Exited,

        /// <summary>起動し直す（<see cref="PluginHostOptions.RestartDelay"/> だけ待ってから）。</summary>
        Restarting,

        /// <summary>起動し直す回数の上限に達したため、起動し直すのをやめた。</summary>
        GaveUp,

        /// <summary>停止した。</summary>
        Stopped,
    }

    /// <summary>
    /// プラグインの現在の状態（<see cref="Services.IPluginHost.GetPlugins"/> の 1 件）。
    /// </summary>
    /// <param name="Id">プラグインの id</param>
    /// <param name="Name">プラグインの表示名</param>
    /// <param name="State">状態</param>
    /// <param name="Tools">ツールの一覧（動いていないときは空）</param>
    /// <param name="Prompts">プロンプトの一覧（動いていないときは空）</param>
    /// <param name="RestartCount">このボットの起動で、起動し直した回数</param>
    public sealed record PluginStatus(
        string Id,
        string Name,
        PluginState State,
        IReadOnlyList<PluginTool> Tools,
        IReadOnlyList<PluginPrompt> Prompts,
        int RestartCount);

    /// <summary>
    /// <see cref="Services.IPluginHost.StateChanged"/> の引数。
    /// </summary>
    public sealed class PluginStateChangedEventArgs : EventArgs
    {
        /// <summary>
        /// 値を指定して初期化する。
        /// </summary>
        /// <param name="pluginId">プラグインの id</param>
        /// <param name="pluginName">プラグインの表示名</param>
        /// <param name="kind">変化の種類</param>
        /// <param name="state">変化した後の状態</param>
        /// <param name="message">ログの本文（表示言語）</param>
        /// <param name="detail">詳細（失敗・異常終了のときの理由・終了コード・標準エラーの最後の出力。それ以外は null）</param>
        public PluginStateChangedEventArgs(string pluginId, string pluginName, PluginEventKind kind, PluginState state, string message, string? detail)
        {
            PluginId = pluginId;
            PluginName = pluginName;
            Kind = kind;
            State = state;
            Message = message;
            Detail = detail;
        }

        /// <summary>プラグインの id。</summary>
        public string PluginId { get; }

        /// <summary>プラグインの表示名。</summary>
        public string PluginName { get; }

        /// <summary>変化の種類。</summary>
        public PluginEventKind Kind { get; }

        /// <summary>変化した後の状態。</summary>
        public PluginState State { get; }

        /// <summary>ログの本文（表示言語）。</summary>
        public string Message { get; }

        /// <summary>詳細（失敗・異常終了のとき。それ以外は null）。</summary>
        public string? Detail { get; }
    }
}
