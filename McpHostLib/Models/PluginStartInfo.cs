namespace McpHostLib.Models
{
    /// <summary>
    /// 起動するプラグインと、プロセスに渡す環境変数（利用側の仕様 7.6.2・7.6.4）。
    /// </summary>
    /// <param name="Manifest">プラグインのマニフェスト</param>
    /// <param name="EnvironmentVariables">
    /// 本体の環境変数に加えて渡す環境変数（設定項目の値。<c>secret</c> 型は復号した値）。null の場合は加えない
    /// </param>
    public sealed record PluginStartInfo(PluginManifest Manifest, IReadOnlyDictionary<string, string>? EnvironmentVariables = null);

    /// <summary>
    /// <see cref="Services.PluginHost"/> の動作の設定。既定値は利用側の仕様 7.6.4 のとおり。
    /// </summary>
    public sealed class PluginHostOptions
    {
        /// <summary>MCP の初期化で名乗るクライアントの名前。</summary>
        public string ClientName { get; init; } = "McpHostLib";

        /// <summary>MCP の初期化で名乗るクライアントのバージョン。</summary>
        public string ClientVersion { get; init; } = "1.0.0";

        /// <summary>起動（プロセスの起動から、ツール・プロンプトの一覧の取得まで）の時間の上限。既定は 30 秒。</summary>
        public TimeSpan StartTimeout { get; init; } = TimeSpan.FromSeconds(30);

        /// <summary>起動し直す前に待つ時間。既定は 2 秒。</summary>
        public TimeSpan RestartDelay { get; init; } = TimeSpan.FromSeconds(2);

        /// <summary>
        /// 起動し直す回数の上限（<see cref="Services.IPluginHost.StartAsync"/> 1 回あたり、プラグインごと。最初の起動は数えない）。既定は 3 回。
        /// </summary>
        public int MaxRestarts { get; init; } = 3;
    }
}
