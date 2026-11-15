using System.Globalization;
using System.Resources;

namespace McpHostLib.Resources
{
    /// <summary>
    /// 本ライブラリのメッセージ文言を Strings.resx（既定: 日本語）/ Strings.en.resx（英語）から取得する。
    /// 日本語・英語以外のカルチャを指定した場合は、既定の日本語にフォールバックする。
    /// </summary>
    internal static class LibStrings
    {
        /// <summary>既定のカルチャ（日本語）。</summary>
        public static readonly CultureInfo DefaultCulture = CultureInfo.GetCultureInfo("ja");

        private static readonly ResourceManager ResourceManager =
            new ResourceManager("McpHostLib.Resources.Strings", typeof(LibStrings).Assembly);

        /// <summary>
        /// 指定したカルチャでメッセージ文言を取得する。キーが見つからない場合はキーをそのまま返す。
        /// </summary>
        /// <param name="key">リソースキー</param>
        /// <param name="culture">カルチャ（null の場合は既定の日本語）</param>
        public static string Get(string key, CultureInfo? culture)
        {
            return ResourceManager.GetString(key, culture ?? DefaultCulture) ?? key;
        }

        /// <summary>
        /// 指定したカルチャでメッセージ文言を取得し、引数を埋め込んだ文字列を返す。
        /// </summary>
        /// <param name="key">リソースキー</param>
        /// <param name="culture">カルチャ（null の場合は既定の日本語）</param>
        /// <param name="args">埋め込む引数（<c>{0}</c>、<c>{1}</c> …）</param>
        public static string Format(string key, CultureInfo? culture, params object?[] args)
        {
            CultureInfo resolved = culture ?? DefaultCulture;
            return string.Format(resolved, Get(key, resolved), args);
        }

        /// <summary>
        /// 指定したカルチャのリソースに定義されているキーの一覧を取得する（テスト用）。
        /// </summary>
        /// <param name="culture">カルチャ（<see cref="CultureInfo.InvariantCulture"/> で既定のリソース）</param>
        /// <param name="tryParents">見つからない場合に親カルチャのリソースを使うかどうか</param>
        internal static IReadOnlyCollection<string> GetKeys(CultureInfo culture, bool tryParents)
        {
            ResourceSet? set = ResourceManager.GetResourceSet(culture, createIfNotExists: true, tryParents);
            if (set == null)
            {
                return Array.Empty<string>();
            }

            return set.Cast<System.Collections.DictionaryEntry>().Select(e => (string)e.Key).ToArray();
        }
    }
}
