namespace McpHostLib.Helpers
{
    /// <summary>
    /// プラグインを起動する前に、コマンドを探す（利用側の仕様 7.6.4）。
    /// </summary>
    /// <remarks>
    /// MCP の SDK は、Windows ではコマンドを <c>cmd.exe /c</c> を通して実行する。<c>cmd.exe</c> と同じく、
    /// パスを含まない名前は作業フォルダー（プラグインのフォルダー）と PATH から、拡張子を PATHEXT で補って探す。
    /// ただし、環境変数 <c>NoDefaultCurrentDirectoryInExePath</c> が設定されていると <c>cmd.exe</c> は作業フォルダーを探さないため、
    /// プラグインのフォルダーで見つかったコマンドは、フルパスにして返す。
    /// </remarks>
    internal static class CommandResolver
    {
        /// <summary>PATHEXT がないときに使う拡張子。</summary>
        private const string DefaultPathExt = ".COM;.EXE;.BAT;.CMD";

        /// <summary>
        /// コマンドを探し、SDK に渡すコマンドを返す。見つからなければ null を返す。
        /// </summary>
        /// <param name="command">コマンド（名前、または相対・絶対パス）</param>
        /// <param name="workingDirectory">作業フォルダー（プラグインのフォルダー）</param>
        /// <param name="pathVariable">環境変数 PATH の値</param>
        /// <param name="pathExtVariable">環境変数 PATHEXT の値（Windows 以外では null を渡す）</param>
        /// <returns>
        /// パスを含むコマンドと、プラグインのフォルダーで見つかったコマンドは、見つかったファイルのフルパス。
        /// PATH で見つかったコマンドは、渡された名前のまま（<c>cmd.exe</c> に PATH から探させる）
        /// </returns>
        public static string? Resolve(string command, string workingDirectory, string? pathVariable, string? pathExtVariable)
        {
            if (string.IsNullOrWhiteSpace(command))
            {
                return null;
            }

            IReadOnlyList<string> extensions = GetExtensions(pathExtVariable);
            if (command.Contains(Path.DirectorySeparatorChar) || command.Contains(Path.AltDirectorySeparatorChar) || Path.IsPathRooted(command))
            {
                return FindFile(Path.GetFullPath(Path.Combine(workingDirectory, command)), extensions);
            }

            if (FindFile(Path.Combine(Path.GetFullPath(workingDirectory), command), extensions) is string inPluginFolder)
            {
                return inPluginFolder;
            }

            IEnumerable<string> directories = (pathVariable ?? "")
                .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(d => d.Trim('"'));
            foreach (string directory in directories)
            {
                try
                {
                    if (FindFile(Path.Combine(directory, command), extensions) != null)
                    {
                        return command;
                    }
                }
                catch (ArgumentException)
                {
                    // PATH にパスとして使えない文字を含む項目があれば、その項目は飛ばす
                }
            }

            return null;
        }

        private static IReadOnlyList<string> GetExtensions(string? pathExtVariable)
        {
            if (pathExtVariable == null)
            {
                return Array.Empty<string>();
            }

            string value = string.IsNullOrWhiteSpace(pathExtVariable) ? DefaultPathExt : pathExtVariable;
            return value.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        }

        /// <summary>そのままの名前、または拡張子を補った名前のファイルがあれば、そのパスを返す。</summary>
        private static string? FindFile(string path, IReadOnlyList<string> extensions)
        {
            if (File.Exists(path))
            {
                return path;
            }

            return extensions.Select(ext => path + ext).FirstOrDefault(File.Exists);
        }
    }
}
