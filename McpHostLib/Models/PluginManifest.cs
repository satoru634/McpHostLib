namespace McpHostLib.Models
{
    /// <summary>
    /// プラグインのマニフェスト（<c>plugin.json</c>）の内容（利用側の仕様 7.6.2）。
    /// 文字列の項目は、前後の空白を取り除いた値を持つ。
    /// </summary>
    /// <param name="Id">プラグインの識別子（英小文字・数字・<c>.</c>・<c>-</c>）</param>
    /// <param name="Name">表示名</param>
    /// <param name="Version">バージョン</param>
    /// <param name="Author">作成者</param>
    /// <param name="Description">説明（省略された場合は null）</param>
    /// <param name="Command">起動するコマンド</param>
    /// <param name="Args">コマンドの引数</param>
    /// <param name="Settings">利用者が設定する項目</param>
    /// <param name="SlashCommands">スラッシュコマンドとしても登録するツール</param>
    /// <param name="Directory">プラグインのフォルダー（フルパス。起動するときの作業フォルダー）</param>
    public sealed record PluginManifest(
        string Id,
        string Name,
        string Version,
        string Author,
        string? Description,
        string Command,
        IReadOnlyList<string> Args,
        IReadOnlyList<PluginSettingDefinition> Settings,
        IReadOnlyList<PluginSlashCommandDefinition> SlashCommands,
        string Directory);

    /// <summary>
    /// プラグインの設定項目の型（利用側の仕様 7.6.2）。
    /// </summary>
    public enum PluginSettingType
    {
        /// <summary>文字列。</summary>
        String,

        /// <summary>秘密の文字列（利用側が暗号化して保存する）。</summary>
        Secret,

        /// <summary>数値。</summary>
        Number,

        /// <summary>真偽値。</summary>
        Boolean,

        /// <summary>選択肢（<see cref="PluginSettingDefinition.Choices"/> のいずれか）。</summary>
        Choice,
    }

    /// <summary>
    /// プラグインの設定項目の定義（利用側の仕様 7.6.2）。値は、プラグインを起動するときに環境変数 <see cref="Key"/> として渡す。
    /// </summary>
    /// <param name="Key">キー（環境変数の名前）</param>
    /// <param name="Label">表示名</param>
    /// <param name="Type">型</param>
    /// <param name="DefaultValue">
    /// 既定値を環境変数に渡す形の文字列にしたもの（数値はマニフェストに書かれたとおり、真偽値は <c>true</c> / <c>false</c>）。省略された場合は null
    /// </param>
    /// <param name="Description">説明（省略された場合は null）</param>
    /// <param name="Choices">選択肢（<see cref="PluginSettingType.Choice"/> のときだけ。それ以外は空）</param>
    public sealed record PluginSettingDefinition(
        string Key,
        string Label,
        PluginSettingType Type,
        string? DefaultValue,
        string? Description,
        IReadOnlyList<string> Choices);

    /// <summary>
    /// スラッシュコマンドとしても登録するツールの定義（利用側の仕様 7.2.3・7.6.2）。
    /// </summary>
    /// <param name="Tool">プラグインのツールの名前</param>
    /// <param name="Name">コマンド名</param>
    /// <param name="Description">コマンドの説明</param>
    public sealed record PluginSlashCommandDefinition(string Tool, string Name, string Description);

    /// <summary>
    /// 読み込めなかったプラグインのフォルダーと、その理由（利用側の仕様 7.6.2）。
    /// </summary>
    /// <param name="Directory">プラグインのフォルダー（フルパス）</param>
    /// <param name="Message">理由（表示言語）</param>
    public sealed record PluginLoadError(string Directory, string Message);

    /// <summary>
    /// <c>plugins/</c> フォルダーの読み込みの結果。
    /// </summary>
    /// <param name="Manifests">読み込めたプラグイン（フォルダー名の順）</param>
    /// <param name="Errors">読み込めなかったプラグイン（フォルダー名の順）</param>
    public sealed record PluginDiscoveryResult(IReadOnlyList<PluginManifest> Manifests, IReadOnlyList<PluginLoadError> Errors);
}
