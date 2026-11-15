using System.Globalization;
using McpHostLib.Resources;

namespace McpHostLibTests.Resources
{
    public class LibStringsTests
    {
        private static readonly CultureInfo Japanese = CultureInfo.GetCultureInfo("ja");
        private static readonly CultureInfo English = CultureInfo.GetCultureInfo("en");

        [Fact]
        public void DefaultCulture_IsJapanese()
        {
            Assert.Equal("ja", LibStrings.DefaultCulture.Name);
        }

        [Fact]
        public void Get_JapaneseAndEnglish()
        {
            Assert.Equal("plugin.json がありません。", LibStrings.Get("Manifest_FileMissing", Japanese));
            Assert.Equal("plugin.json was not found.", LibStrings.Get("Manifest_FileMissing", English));
            Assert.Equal("plugin.json was not found.", LibStrings.Get("Manifest_FileMissing", CultureInfo.GetCultureInfo("en-US")));
        }

        [Theory]
        [InlineData(null)]
        [InlineData("fr")]
        public void Get_NullOrUnsupportedCulture_FallsBackToJapanese(string? cultureName)
        {
            CultureInfo? culture = cultureName == null ? null : CultureInfo.GetCultureInfo(cultureName);

            Assert.Equal("plugin.json がありません。", LibStrings.Get("Manifest_FileMissing", culture));
        }

        [Fact]
        public void Get_UnknownKey_ReturnsKey()
        {
            Assert.Equal("No_Such_Key", LibStrings.Get("No_Such_Key", Japanese));
        }

        [Fact]
        public void Format_EmbedsArguments()
        {
            Assert.Equal("プラグイン「天気」は動いていません。", LibStrings.Format("Error_NotRunning", Japanese, "天気"));
            Assert.Equal("The plugin \"Weather\" is not running.", LibStrings.Format("Error_NotRunning", English, "Weather"));
        }

        [Fact]
        public void AllKeys_ExistInBothLanguages_WithDifferentText()
        {
            IReadOnlyCollection<string> defaultKeys = LibStrings.GetKeys(CultureInfo.InvariantCulture, tryParents: false);
            IReadOnlyCollection<string> englishKeys = LibStrings.GetKeys(English, tryParents: false);

            Assert.NotEmpty(defaultKeys);
            Assert.Equal(defaultKeys.OrderBy(k => k), englishKeys.OrderBy(k => k));
            Assert.All(defaultKeys, key => Assert.NotEqual(LibStrings.Get(key, Japanese), LibStrings.Get(key, English)));
        }

        [Fact]
        public void AllFormatKeys_HaveSamePlaceholdersInBothLanguages()
        {
            foreach (string key in LibStrings.GetKeys(CultureInfo.InvariantCulture, tryParents: false))
            {
                Assert.Equal(Placeholders(LibStrings.Get(key, Japanese)), Placeholders(LibStrings.Get(key, English)));
            }
        }

        private static string[] Placeholders(string text) =>
            System.Text.RegularExpressions.Regex.Matches(text, @"\{\d+\}").Select(m => m.Value).Distinct().OrderBy(v => v).ToArray();
    }
}
