using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using McpHostLib.Models;
using McpHostLib.Resources;

namespace McpHostLib.Services
{
    /// <summary>
    /// <c>plugins/</c> フォルダーから、プラグインのマニフェスト（<c>plugin.json</c>）を読み込む（利用側の仕様 7.6.1・7.6.2）。
    /// </summary>
    public static class PluginManifestLoader
    {
        /// <summary>マニフェストのファイル名。</summary>
        public const string ManifestFileName = "plugin.json";

        private static readonly Regex IdPattern = new Regex("^[a-z0-9](?:[a-z0-9.-]{0,62}[a-z0-9])?$", RegexOptions.CultureInvariant);
        private static readonly Regex SettingKeyPattern = new Regex("^[A-Za-z_][A-Za-z0-9_]*$", RegexOptions.CultureInvariant);
        private static readonly Regex CommandNamePattern = new Regex("^[a-z0-9_-]{1,32}$", RegexOptions.CultureInvariant);

        private static readonly JsonDocumentOptions DocumentOptions = new JsonDocumentOptions
        {
            CommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
        };

        /// <summary>
        /// 指定したフォルダーの直下のフォルダーを、フォルダー名の順に読み込む。フォルダーがなければ、空の結果を返す。
        /// </summary>
        /// <param name="pluginsDirectory"><c>plugins/</c> フォルダー</param>
        /// <param name="culture">理由の文言の言語（null の場合は日本語）</param>
        public static PluginDiscoveryResult LoadAll(string pluginsDirectory, CultureInfo? culture = null)
        {
            List<PluginManifest> manifests = new List<PluginManifest>();
            List<PluginLoadError> errors = new List<PluginLoadError>();
            if (!System.IO.Directory.Exists(pluginsDirectory))
            {
                return new PluginDiscoveryResult(manifests, errors);
            }

            // 重なりを調べる id（「.」「-」を「_」に置き換えたもの）→ 先に読んだプラグインのフォルダー名
            Dictionary<string, string> loadedIds = new Dictionary<string, string>(StringComparer.Ordinal);
            IEnumerable<string> directories = System.IO.Directory.GetDirectories(Path.GetFullPath(pluginsDirectory))
                .OrderBy(d => Path.GetFileName(d), StringComparer.OrdinalIgnoreCase);
            foreach (string directory in directories)
            {
                try
                {
                    PluginManifest manifest = Load(directory, culture);
                    string normalizedId = NormalizeId(manifest.Id);
                    if (loadedIds.TryGetValue(normalizedId, out string? otherFolder))
                    {
                        throw new ManifestException(LibStrings.Format("Manifest_DuplicateId", culture, manifest.Id, otherFolder));
                    }

                    loadedIds.Add(normalizedId, Path.GetFileName(directory));
                    manifests.Add(manifest);
                }
                catch (ManifestException ex)
                {
                    errors.Add(new PluginLoadError(directory, ex.Message));
                }
            }

            return new PluginDiscoveryResult(manifests, errors);
        }

        /// <summary>
        /// id の重なりを調べるときの形（<c>.</c> と <c>-</c> を <c>_</c> に置き換えたもの。利用側の仕様 7.6.4 のツール名と同じ）。
        /// </summary>
        internal static string NormalizeId(string id) => id.Replace('.', '_').Replace('-', '_');

        /// <summary>
        /// 1 つのフォルダーのマニフェストを読み込む。読み込めない場合は <see cref="ManifestException"/> を送出する。
        /// </summary>
        private static PluginManifest Load(string directory, CultureInfo? culture)
        {
            string path = Path.Combine(directory, ManifestFileName);
            if (!File.Exists(path))
            {
                throw new ManifestException(LibStrings.Get("Manifest_FileMissing", culture));
            }

            string json;
            try
            {
                json = File.ReadAllText(path);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                throw new ManifestException(LibStrings.Format("Manifest_ReadFailed", culture, ex.Message));
            }

            return Parse(json, directory, culture);
        }

        /// <summary>
        /// マニフェストの JSON を解釈して検証する。制限を満たさない場合は、最初に見つけた理由で <see cref="ManifestException"/> を送出する。
        /// </summary>
        /// <param name="json">マニフェストの JSON</param>
        /// <param name="directory">プラグインのフォルダー</param>
        /// <param name="culture">理由の文言の言語</param>
        internal static PluginManifest Parse(string json, string directory, CultureInfo? culture)
        {
            JsonDocument document;
            try
            {
                document = JsonDocument.Parse(json, DocumentOptions);
            }
            catch (JsonException ex)
            {
                throw new ManifestException(LibStrings.Format("Manifest_InvalidJson", culture, ex.Message));
            }

            using (document)
            {
                JsonElement root = document.RootElement;
                if (root.ValueKind != JsonValueKind.Object)
                {
                    throw new ManifestException(LibStrings.Get("Manifest_NotObject", culture));
                }

                string id = RequiredString(root, "id", "id", culture);
                if (!IdPattern.IsMatch(id))
                {
                    throw new ManifestException(LibStrings.Format("Manifest_InvalidId", culture, id));
                }

                string name = RequiredString(root, "name", "name", culture);
                string version = RequiredString(root, "version", "version", culture);
                string author = RequiredString(root, "author", "author", culture);
                string? description = OptionalString(root, "description", "description", culture);
                string command = RequiredString(root, "command", "command", culture);
                IReadOnlyList<string> args = OptionalStringArray(root, "args", "args", culture);
                IReadOnlyList<PluginSettingDefinition> settings = ParseSettings(root, culture);
                IReadOnlyList<PluginSlashCommandDefinition> slashCommands = ParseSlashCommands(root, culture);

                return new PluginManifest(id, name, version, author, description, command, args, settings, slashCommands, Path.GetFullPath(directory));
            }
        }

        private static IReadOnlyList<PluginSettingDefinition> ParseSettings(JsonElement root, CultureInfo? culture)
        {
            List<PluginSettingDefinition> settings = new List<PluginSettingDefinition>();
            HashSet<string> keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int index = 0;
            foreach (JsonElement item in OptionalObjectArray(root, "settings", culture))
            {
                string path = $"settings[{index}]";
                string key = RequiredString(item, "key", path + ".key", culture);
                if (!SettingKeyPattern.IsMatch(key))
                {
                    throw new ManifestException(LibStrings.Format("Manifest_InvalidSettingKey", culture, key));
                }

                if (!keys.Add(key))
                {
                    throw new ManifestException(LibStrings.Format("Manifest_DuplicateSettingKey", culture, key));
                }

                string label = RequiredString(item, "label", path + ".label", culture);
                string typeText = RequiredString(item, "type", path + ".type", culture);
                PluginSettingType type = typeText switch
                {
                    "string" => PluginSettingType.String,
                    "secret" => PluginSettingType.Secret,
                    "number" => PluginSettingType.Number,
                    "boolean" => PluginSettingType.Boolean,
                    "choice" => PluginSettingType.Choice,
                    _ => throw new ManifestException(LibStrings.Format("Manifest_InvalidSettingType", culture, key, typeText)),
                };
                string? description = OptionalString(item, "description", path + ".description", culture);

                IReadOnlyList<string> choices = Array.Empty<string>();
                if (type == PluginSettingType.Choice)
                {
                    choices = ParseChoices(item, key, culture);
                }

                string? defaultValue = ParseDefault(item, key, typeText, type, choices, culture);
                settings.Add(new PluginSettingDefinition(key, label, type, defaultValue, description, choices));
                index++;
            }

            return settings;
        }

        private static IReadOnlyList<string> ParseChoices(JsonElement item, string key, CultureInfo? culture)
        {
            if (!item.TryGetProperty("choices", out JsonElement choicesElement) || choicesElement.ValueKind != JsonValueKind.Array)
            {
                throw new ManifestException(LibStrings.Format("Manifest_InvalidChoices", culture, key));
            }

            List<string> choices = new List<string>();
            foreach (JsonElement choice in choicesElement.EnumerateArray())
            {
                if (choice.ValueKind != JsonValueKind.String || choices.Contains(choice.GetString()!, StringComparer.Ordinal))
                {
                    throw new ManifestException(LibStrings.Format("Manifest_InvalidChoices", culture, key));
                }

                choices.Add(choice.GetString()!);
            }

            if (choices.Count == 0)
            {
                throw new ManifestException(LibStrings.Format("Manifest_InvalidChoices", culture, key));
            }

            return choices;
        }

        private static string? ParseDefault(JsonElement item, string key, string typeText, PluginSettingType type, IReadOnlyList<string> choices, CultureInfo? culture)
        {
            if (!item.TryGetProperty("default", out JsonElement value) || value.ValueKind == JsonValueKind.Null)
            {
                return null;
            }

            string? result = type switch
            {
                PluginSettingType.Secret => throw new ManifestException(LibStrings.Format("Manifest_SecretDefault", culture, key)),
                PluginSettingType.String when value.ValueKind == JsonValueKind.String => value.GetString(),
                PluginSettingType.Number when value.ValueKind == JsonValueKind.Number => value.GetRawText(),
                PluginSettingType.Boolean when value.ValueKind is JsonValueKind.True or JsonValueKind.False => value.GetBoolean() ? "true" : "false",
                PluginSettingType.Choice when value.ValueKind == JsonValueKind.String && choices.Contains(value.GetString()!, StringComparer.Ordinal) => value.GetString(),
                _ => null,
            };
            return result ?? throw new ManifestException(LibStrings.Format("Manifest_InvalidSettingDefault", culture, key, typeText));
        }

        private static IReadOnlyList<PluginSlashCommandDefinition> ParseSlashCommands(JsonElement root, CultureInfo? culture)
        {
            List<PluginSlashCommandDefinition> commands = new List<PluginSlashCommandDefinition>();
            HashSet<string> names = new HashSet<string>(StringComparer.Ordinal);
            int index = 0;
            foreach (JsonElement item in OptionalObjectArray(root, "slashCommands", culture))
            {
                string path = $"slashCommands[{index}]";
                string tool = RequiredString(item, "tool", path + ".tool", culture);
                string name = RequiredString(item, "name", path + ".name", culture);
                if (!CommandNamePattern.IsMatch(name))
                {
                    throw new ManifestException(LibStrings.Format("Manifest_InvalidCommandName", culture, name));
                }

                if (!names.Add(name))
                {
                    throw new ManifestException(LibStrings.Format("Manifest_DuplicateCommandName", culture, name));
                }

                string description = OptionalString(item, "description", path + ".description", culture) ?? "";
                if (description.Length is < 1 or > 100)
                {
                    throw new ManifestException(LibStrings.Format("Manifest_InvalidCommandDescription", culture, name));
                }

                commands.Add(new PluginSlashCommandDefinition(tool, name, description));
                index++;
            }

            return commands;
        }

        /// <summary>必須の文字列の項目を、前後の空白を取り除いて返す。</summary>
        private static string RequiredString(JsonElement parent, string property, string path, CultureInfo? culture)
        {
            string? value = OptionalString(parent, property, path, culture);
            return string.IsNullOrEmpty(value)
                ? throw new ManifestException(LibStrings.Format("Manifest_Missing", culture, path))
                : value;
        }

        /// <summary>省略できる文字列の項目を、前後の空白を取り除いて返す（ない・null の場合は null）。</summary>
        private static string? OptionalString(JsonElement parent, string property, string path, CultureInfo? culture)
        {
            if (!parent.TryGetProperty(property, out JsonElement value) || value.ValueKind == JsonValueKind.Null)
            {
                return null;
            }

            return value.ValueKind == JsonValueKind.String
                ? value.GetString()!.Trim()
                : throw new ManifestException(LibStrings.Format("Manifest_MustBeString", culture, path));
        }

        /// <summary>省略できる文字列の配列の項目を返す（引数の前後の空白は意味を持つことがあるため、取り除かない）。</summary>
        private static IReadOnlyList<string> OptionalStringArray(JsonElement parent, string property, string path, CultureInfo? culture)
        {
            if (!parent.TryGetProperty(property, out JsonElement value) || value.ValueKind == JsonValueKind.Null)
            {
                return Array.Empty<string>();
            }

            if (value.ValueKind != JsonValueKind.Array || value.EnumerateArray().Any(e => e.ValueKind != JsonValueKind.String))
            {
                throw new ManifestException(LibStrings.Format("Manifest_MustBeStringArray", culture, path));
            }

            return value.EnumerateArray().Select(e => e.GetString()!).ToArray();
        }

        private static IReadOnlyList<JsonElement> OptionalObjectArray(JsonElement parent, string property, CultureInfo? culture)
        {
            if (!parent.TryGetProperty(property, out JsonElement value) || value.ValueKind == JsonValueKind.Null)
            {
                return Array.Empty<JsonElement>();
            }

            if (value.ValueKind != JsonValueKind.Array || value.EnumerateArray().Any(e => e.ValueKind != JsonValueKind.Object))
            {
                throw new ManifestException(LibStrings.Format("Manifest_MustBeObjectArray", culture, property));
            }

            return value.EnumerateArray().ToArray();
        }

        /// <summary>マニフェストを読み込めない理由を伝える内部用の例外。</summary>
        internal sealed class ManifestException : Exception
        {
            public ManifestException(string message)
                : base(message)
            {
            }
        }
    }
}
