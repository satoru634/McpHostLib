using System.Globalization;
using McpHostLib.Models;
using McpHostLib.Services;

namespace McpHostLibTests.Services
{
    public sealed class PluginManifestLoaderTests : IDisposable
    {
        private static readonly CultureInfo English = CultureInfo.GetCultureInfo("en");
        private readonly string _root = Path.Combine(Path.GetTempPath(), "McpHostLibTests_" + Guid.NewGuid().ToString("N"));

        public void Dispose()
        {
            if (Directory.Exists(_root))
            {
                Directory.Delete(_root, recursive: true);
            }
        }

        private const string Minimal = """{"id":"example.weather","name":"天気","version":"1.0.0","author":"たろう","command":"python"}""";

        private string AddPlugin(string folder, string? json)
        {
            string directory = Path.Combine(_root, folder);
            Directory.CreateDirectory(directory);
            if (json != null)
            {
                File.WriteAllText(Path.Combine(directory, "plugin.json"), json);
            }

            return directory;
        }

        private static PluginManifest Parse(string json) => PluginManifestLoader.Parse(json, @"C:\plugins\x", null);

        private static string ParseError(string json, CultureInfo? culture = null) =>
            Assert.Throws<PluginManifestLoader.ManifestException>(() => PluginManifestLoader.Parse(json, @"C:\plugins\x", culture)).Message;

        /// <summary>最小のマニフェストに項目を足す。</summary>
        private static string With(string properties) => Minimal.TrimEnd('}') + "," + properties + "}";

        [Fact]
        public void LoadAll_DirectoryMissing_Empty()
        {
            PluginDiscoveryResult result = PluginManifestLoader.LoadAll(_root);

            Assert.Empty(result.Manifests);
            Assert.Empty(result.Errors);
        }

        [Fact]
        public void LoadAll_ReadsFoldersInNameOrder_AndReportsErrors()
        {
            string b = AddPlugin("b-plugin", Minimal.Replace("example.weather", "b"));
            string a = AddPlugin("a-plugin", Minimal.Replace("example.weather", "a"));
            string empty = AddPlugin("c-empty", null);
            File.WriteAllText(Path.Combine(_root, "not-a-folder.json"), "{}");

            PluginDiscoveryResult result = PluginManifestLoader.LoadAll(_root);

            Assert.Equal(new[] { "a", "b" }, result.Manifests.Select(m => m.Id));
            Assert.Equal(a, result.Manifests[0].Directory);
            Assert.Equal(b, result.Manifests[1].Directory);
            PluginLoadError error = Assert.Single(result.Errors);
            Assert.Equal(empty, error.Directory);
            Assert.Equal("plugin.json がありません。", error.Message);
        }

        [Fact]
        public void LoadAll_DuplicateId_LaterFolderIsError()
        {
            AddPlugin("a", Minimal);
            string later = AddPlugin("b", Minimal);

            PluginDiscoveryResult result = PluginManifestLoader.LoadAll(_root);

            Assert.Equal("a", Path.GetFileName(Assert.Single(result.Manifests).Directory));
            PluginLoadError error = Assert.Single(result.Errors);
            Assert.Equal(later, error.Directory);
            Assert.Equal("id「example.weather」が、フォルダー「a」のプラグインと重なっています。", error.Message);
        }

        [Fact]
        public void LoadAll_IdsThatConflictAfterNormalization_LaterFolderIsError()
        {
            // 「.」と「-」を「_」に置き換えると同じになる（ツール名が重なる）
            AddPlugin("a", Minimal.Replace("example.weather", "my.tool"));
            AddPlugin("b", Minimal.Replace("example.weather", "my-tool"));

            PluginDiscoveryResult result = PluginManifestLoader.LoadAll(_root, English);

            Assert.Equal("my.tool", Assert.Single(result.Manifests).Id);
            Assert.Equal("The id \"my-tool\" conflicts with the plugin in the folder \"a\".", Assert.Single(result.Errors).Message);
        }

        [Fact]
        public void LoadAll_InvalidJson_ReportsError()
        {
            AddPlugin("a", "{ not json");

            PluginLoadError error = Assert.Single(PluginManifestLoader.LoadAll(_root).Errors);

            Assert.StartsWith("plugin.json を JSON として解釈できませんでした: ", error.Message);
        }

        [Fact]
        public void LoadAll_Utf8WithBom_Reads()
        {
            string directory = AddPlugin("a", null);
            File.WriteAllText(Path.Combine(directory, "plugin.json"), Minimal, new System.Text.UTF8Encoding(true));

            Assert.Equal("天気", Assert.Single(PluginManifestLoader.LoadAll(_root).Manifests).Name);
        }

        [Fact]
        public void Parse_Minimal_DefaultsForOptionalItems()
        {
            PluginManifest manifest = Parse(Minimal);

            Assert.Equal("example.weather", manifest.Id);
            Assert.Equal("天気", manifest.Name);
            Assert.Equal("1.0.0", manifest.Version);
            Assert.Equal("たろう", manifest.Author);
            Assert.Null(manifest.Description);
            Assert.Equal("python", manifest.Command);
            Assert.Empty(manifest.Args);
            Assert.Empty(manifest.Settings);
            Assert.Empty(manifest.SlashCommands);
            Assert.Equal(@"C:\plugins\x", manifest.Directory);
        }

        [Fact]
        public void Parse_Full()
        {
            string json = """
                {
                  // コメントと末尾のカンマを許す
                  "id": "example.weather",
                  "name": "  天気  ",
                  "version": "1.2.0",
                  "author": "たろう",
                  "description": "天気を調べます",
                  "command": "python",
                  "args": ["server.py", " --verbose "],
                  "unknown": { "ignored": true },
                  "settings": [
                    { "key": "API_KEY", "label": "API キー", "type": "secret", "description": "取得した API キー" },
                    { "key": "CITY", "label": "都市", "type": "string", "default": "東京" },
                    { "key": "DAYS", "label": "日数", "type": "number", "default": 3.50 },
                    { "key": "VERBOSE", "label": "詳細", "type": "boolean", "default": false },
                    { "key": "UNIT", "label": "単位", "type": "choice", "choices": ["c", "f"], "default": "c" },
                  ],
                  "slashCommands": [
                    { "tool": "get_weather", "name": "weather", "description": "天気を調べる" },
                  ],
                }
                """;

            PluginManifest manifest = Parse(json);

            Assert.Equal("天気", manifest.Name);
            Assert.Equal("天気を調べます", manifest.Description);
            Assert.Equal(new[] { "server.py", " --verbose " }, manifest.Args);
            Assert.Equal(
                new[]
                {
                    new PluginSettingDefinition("API_KEY", "API キー", PluginSettingType.Secret, null, "取得した API キー", Array.Empty<string>()),
                    new PluginSettingDefinition("CITY", "都市", PluginSettingType.String, "東京", null, Array.Empty<string>()),
                    new PluginSettingDefinition("DAYS", "日数", PluginSettingType.Number, "3.50", null, Array.Empty<string>()),
                    new PluginSettingDefinition("VERBOSE", "詳細", PluginSettingType.Boolean, "false", null, Array.Empty<string>()),
                },
                manifest.Settings.Take(4).Select(s => s with { Choices = Array.Empty<string>() }));
            Assert.Equal(PluginSettingType.Choice, manifest.Settings[4].Type);
            Assert.Equal(new[] { "c", "f" }, manifest.Settings[4].Choices);
            Assert.Equal("c", manifest.Settings[4].DefaultValue);
            Assert.Equal(new PluginSlashCommandDefinition("get_weather", "weather", "天気を調べる"), Assert.Single(manifest.SlashCommands));
        }

        [Theory]
        [InlineData("""[]""", "plugin.json の最上位は、JSON のオブジェクトにしてください。")]
        [InlineData("""{"name":"a","version":"1","author":"a","command":"a"}""", "項目「id」がありません（または空です）。")]
        [InlineData("""{"id":"a","name":"  ","version":"1","author":"a","command":"a"}""", "項目「name」がありません（または空です）。")]
        [InlineData("""{"id":"a","name":"a","author":"a","command":"a"}""", "項目「version」がありません（または空です）。")]
        [InlineData("""{"id":"a","name":"a","version":"1","command":"a"}""", "項目「author」がありません（または空です）。")]
        [InlineData("""{"id":"a","name":"a","version":"1","author":"a"}""", "項目「command」がありません（または空です）。")]
        [InlineData("""{"id":"a","name":"a","version":1,"author":"a","command":"a"}""", "項目「version」は文字列にしてください。")]
        public void Parse_RequiredItems(string json, string expected)
        {
            Assert.Equal(expected, ParseError(json));
        }

        [Theory]
        [InlineData("a")]
        [InlineData("example.weather")]
        [InlineData("my-plugin2")]
        [InlineData("0123456789012345678901234567890123456789012345678901234567890123")]
        public void Parse_ValidIds(string id)
        {
            Assert.Equal(id, Parse(Minimal.Replace("example.weather", id)).Id);
        }

        [Theory]
        [InlineData("Example")]
        [InlineData(".weather")]
        [InlineData("weather-")]
        [InlineData("my_plugin")]
        [InlineData("天気")]
        [InlineData("01234567890123456789012345678901234567890123456789012345678901234")]
        public void Parse_InvalidIds(string id)
        {
            Assert.StartsWith($"項目「id」（{id}）は、", ParseError(Minimal.Replace("example.weather", id)));
        }

        [Fact]
        public void Parse_ArgsMustBeStringArray()
        {
            Assert.Equal("項目「args」は文字列の配列にしてください。", ParseError(With(""" "args": ["a", 1] """)));
            Assert.Equal("項目「args」は文字列の配列にしてください。", ParseError(With(""" "args": "a" """)));
        }

        [Fact]
        public void Parse_SettingsMustBeObjectArray()
        {
            Assert.Equal("項目「settings」はオブジェクトの配列にしてください。", ParseError(With(""" "settings": ["a"] """)));
        }

        [Theory]
        [InlineData("""{"label":"a","type":"string"}""", "項目「settings[0].key」がありません（または空です）。")]
        [InlineData("""{"key":"1KEY","label":"a","type":"string"}""", "設定の key「1KEY」は、英字・数字・「_」だけを使い、先頭を英字か「_」にしてください。")]
        [InlineData("""{"key":"MY-KEY","label":"a","type":"string"}""", "設定の key「MY-KEY」は、英字・数字・「_」だけを使い、先頭を英字か「_」にしてください。")]
        [InlineData("""{"key":"KEY","type":"string"}""", "項目「settings[0].label」がありません（または空です）。")]
        [InlineData("""{"key":"KEY","label":"a"}""", "項目「settings[0].type」がありません（または空です）。")]
        [InlineData("""{"key":"KEY","label":"a","type":"text"}""", "設定「KEY」の type「text」は、string・secret・number・boolean・choice のいずれかにしてください。")]
        [InlineData("""{"key":"KEY","label":"a","type":"secret","default":"x"}""", "設定「KEY」は secret 型のため、既定値（default）を指定できません。")]
        [InlineData("""{"key":"KEY","label":"a","type":"string","default":1}""", "設定「KEY」の既定値（default）が、型（string）に合っていません。")]
        [InlineData("""{"key":"KEY","label":"a","type":"number","default":"1"}""", "設定「KEY」の既定値（default）が、型（number）に合っていません。")]
        [InlineData("""{"key":"KEY","label":"a","type":"boolean","default":"true"}""", "設定「KEY」の既定値（default）が、型（boolean）に合っていません。")]
        [InlineData("""{"key":"KEY","label":"a","type":"choice"}""", "設定「KEY」の choices は、重ならない 1 つ以上の文字列の配列にしてください。")]
        [InlineData("""{"key":"KEY","label":"a","type":"choice","choices":[]}""", "設定「KEY」の choices は、重ならない 1 つ以上の文字列の配列にしてください。")]
        [InlineData("""{"key":"KEY","label":"a","type":"choice","choices":["a","a"]}""", "設定「KEY」の choices は、重ならない 1 つ以上の文字列の配列にしてください。")]
        [InlineData("""{"key":"KEY","label":"a","type":"choice","choices":["a",1]}""", "設定「KEY」の choices は、重ならない 1 つ以上の文字列の配列にしてください。")]
        [InlineData("""{"key":"KEY","label":"a","type":"choice","choices":["a"],"default":"b"}""", "設定「KEY」の既定値（default）が、型（choice）に合っていません。")]
        public void Parse_InvalidSettings(string setting, string expected)
        {
            Assert.Equal(expected, ParseError(With($""" "settings": [{setting}] """)));
        }

        [Fact]
        public void Parse_DuplicateSettingKeys_CaseInsensitive()
        {
            string json = With(""" "settings": [{"key":"api_key","label":"a","type":"string"},{"key":"API_KEY","label":"b","type":"string"}] """);

            Assert.Equal("設定の key「API_KEY」が重なっています（大文字・小文字は区別しません）。", ParseError(json));
        }

        [Fact]
        public void Parse_NullDefault_TreatedAsOmitted()
        {
            PluginManifest manifest = Parse(With(""" "settings": [{"key":"KEY","label":"a","type":"secret","default":null}] """));

            Assert.Null(manifest.Settings[0].DefaultValue);
        }

        [Theory]
        [InlineData("""{"name":"a","description":"a"}""", "項目「slashCommands[0].tool」がありません（または空です）。")]
        [InlineData("""{"tool":"a","description":"a"}""", "項目「slashCommands[0].name」がありません（または空です）。")]
        [InlineData("""{"tool":"a","name":"Weather","description":"a"}""", "スラッシュコマンドの名前「Weather」は、英小文字・数字・「-」・「_」の 1〜32 文字にしてください。")]
        [InlineData("""{"tool":"a","name":"123456789012345678901234567890123","description":"a"}""", "スラッシュコマンドの名前「123456789012345678901234567890123」は、英小文字・数字・「-」・「_」の 1〜32 文字にしてください。")]
        [InlineData("""{"tool":"a","name":"weather"}""", "スラッシュコマンド「weather」の説明（description）は、1〜100 文字にしてください。")]
        [InlineData("""{"tool":"a","name":"weather","description":"   "}""", "スラッシュコマンド「weather」の説明（description）は、1〜100 文字にしてください。")]
        public void Parse_InvalidSlashCommands(string command, string expected)
        {
            Assert.Equal(expected, ParseError(With($""" "slashCommands": [{command}] """)));
        }

        [Fact]
        public void Parse_SlashCommandLimits()
        {
            string description = new string('あ', 100);
            PluginManifest manifest = Parse(With($$""" "slashCommands": [{"tool":"a","name":"weather_now-2","description":"{{description}}"}] """));

            Assert.Equal("weather_now-2", manifest.SlashCommands[0].Name);
            Assert.Equal(
                "スラッシュコマンド「weather」の説明（description）は、1〜100 文字にしてください。",
                ParseError(With($$""" "slashCommands": [{"tool":"a","name":"weather","description":"{{description}}あ"}] """)));
        }

        [Fact]
        public void Parse_DuplicateSlashCommandNames()
        {
            string json = With(""" "slashCommands": [{"tool":"a","name":"x","description":"a"},{"tool":"b","name":"x","description":"b"}] """);

            Assert.Equal("スラッシュコマンドの名前「x」が重なっています。", ParseError(json));
        }

        [Fact]
        public void Parse_ErrorsInEnglish()
        {
            Assert.Equal("The property \"id\" is missing or empty.", ParseError("""{"name":"a"}""", English));
        }
    }
}
