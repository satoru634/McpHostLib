using System.Globalization;
using System.Text.Json;
using McpHostLib.Models;

namespace McpHostLib.Services
{
    /// <summary>
    /// 有効なプラグインの起動・停止・再起動と、ツールの実行・プロンプトの取得を行う（利用側の仕様 7.6.4・7.6.5）。
    /// </summary>
    public interface IPluginHost : IAsyncDisposable
    {
        /// <summary>
        /// 状態の変化の本文・詳細と、例外のメッセージ・ツールの結果の文言に使う言語（null の場合は日本語）。利用中に変えてもよい。
        /// </summary>
        CultureInfo? Culture { get; set; }

        /// <summary>
        /// プラグインの状態が変わったときに発生する（起動・起動の失敗・異常終了・起動し直す・やめた・停止）。
        /// プラグインを動かしているスレッドから発生する。
        /// </summary>
        event EventHandler<PluginStateChangedEventArgs>? StateChanged;

        /// <summary>
        /// 起動を指示されたプラグインの現在の状態を、指示された順に返す。停止している間は空。
        /// </summary>
        IReadOnlyList<PluginStatus> GetPlugins();

        /// <summary>
        /// 指定したプラグインを並行して起動する。すべてのプラグインの最初の起動が終わる（成功・失敗）まで待つ。
        /// 起動に失敗したプラグインの起動し直しは、この後もバックグラウンドで続ける。
        /// 動いているプラグインがあれば、先に停止する。
        /// </summary>
        /// <param name="plugins">起動するプラグイン（id が重ならないこと）</param>
        /// <param name="cancellationToken">待つのを中断するトークン（中断しても、起動は続ける。止めるには <see cref="StopAsync"/> を呼ぶ）</param>
        /// <exception cref="ArgumentException">id が重なっている場合</exception>
        Task StartAsync(IEnumerable<PluginStartInfo> plugins, CancellationToken cancellationToken = default);

        /// <summary>
        /// すべてのプラグインを停止する（起動し直す前に待っている場合は取りやめる）。停止が終わるまで待つ。
        /// </summary>
        Task StopAsync();

        /// <summary>
        /// プラグインのツールを実行する。
        /// </summary>
        /// <param name="pluginId">プラグインの id</param>
        /// <param name="toolName">ツールの名前（プラグインの中での名前）</param>
        /// <param name="arguments">引数（JSON のオブジェクト。引数がない場合は既定値か null の JSON）</param>
        /// <param name="cancellationToken">中断のトークン</param>
        /// <returns>実行結果（ツールが失敗を返した場合は <see cref="PluginToolResult.IsError"/> が true）</returns>
        /// <exception cref="McpHostException">プラグインが動いていない（<see cref="McpHostErrorKind.NotRunning"/>）、または実行に失敗した（<see cref="McpHostErrorKind.RequestFailed"/>）場合</exception>
        /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> で中断した場合</exception>
        Task<PluginToolResult> CallToolAsync(string pluginId, string toolName, JsonElement arguments, CancellationToken cancellationToken = default);

        /// <summary>
        /// プラグインのプロンプトを取得し、本文（各メッセージのテキストを空行でつないだもの）を返す。
        /// </summary>
        /// <param name="pluginId">プラグインの id</param>
        /// <param name="promptName">プロンプトの名前</param>
        /// <param name="cancellationToken">中断のトークン</param>
        /// <exception cref="McpHostException">プラグインが動いていない、または取得に失敗した場合</exception>
        /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> で中断した場合</exception>
        Task<string> GetPromptTextAsync(string pluginId, string promptName, CancellationToken cancellationToken = default);
    }
}
