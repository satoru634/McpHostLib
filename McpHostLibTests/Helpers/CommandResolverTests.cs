using McpHostLib.Helpers;

namespace McpHostLibTests.Helpers
{
    public sealed class CommandResolverTests : IDisposable
    {
        private readonly string _root = Path.Combine(Path.GetTempPath(), "McpHostLibTests_" + Guid.NewGuid().ToString("N"));
        private readonly string _pluginDir;
        private readonly string _pathDir;

        public CommandResolverTests()
        {
            _pluginDir = Directory.CreateDirectory(Path.Combine(_root, "plugin")).FullName;
            _pathDir = Directory.CreateDirectory(Path.Combine(_root, "bin")).FullName;
            Directory.CreateDirectory(Path.Combine(_pluginDir, "sub"));
            File.WriteAllText(Path.Combine(_pluginDir, "weather.exe"), "");
            File.WriteAllText(Path.Combine(_pluginDir, "sub", "server.cmd"), "");
            File.WriteAllText(Path.Combine(_pathDir, "python.exe"), "");
            File.WriteAllText(Path.Combine(_pathDir, "npx.cmd"), "");
            File.WriteAllText(Path.Combine(_pathDir, "noext"), "");
        }

        public void Dispose()
        {
            Directory.Delete(_root, recursive: true);
        }

        private string? Resolve(string command, string? pathExt = ".COM;.EXE;.BAT;.CMD") =>
            CommandResolver.Resolve(command, _pluginDir, $"C:\\nowhere;\"{_pathDir}\";;", pathExt);

        /// <summary>プラグインのフォルダーの中のパス（拡張子は PATHEXT の大文字になることがあるため、比べるときは大文字・小文字を区別しない）。</summary>
        private string InPlugin(params string[] parts) => Path.Combine(new[] { _pluginDir }.Concat(parts).ToArray());

        [Theory]
        [InlineData("weather.exe")]
        [InlineData("weather")]
        public void NameOnly_FoundInPluginFolder_ReturnsFullPath(string command)
        {
            // 環境変数 NoDefaultCurrentDirectoryInExePath があると cmd.exe は作業フォルダーを探さないため、フルパスにする
            Assert.Equal(InPlugin("weather.exe"), Resolve(command), ignoreCase: true);
        }

        [Theory]
        [InlineData("python")]
        [InlineData("python.exe")]
        [InlineData("npx")]
        [InlineData("noext")]
        public void NameOnly_FoundInPath_ReturnsNameAsIs(string command)
        {
            Assert.Equal(command, Resolve(command));
        }

        [Theory]
        [InlineData("node")]
        [InlineData("server")]
        [InlineData("")]
        [InlineData("  ")]
        public void NameOnly_NotFound(string command)
        {
            Assert.Null(Resolve(command));
        }

        [Fact]
        public void RelativePath_FromPluginFolder_ReturnsFullPath()
        {
            Assert.Equal(InPlugin("sub", "server.cmd"), Resolve(@"sub\server.cmd"), ignoreCase: true);
            Assert.Equal(InPlugin("sub", "server.cmd"), Resolve(@"sub\server"), ignoreCase: true);
            Assert.Equal(InPlugin("sub", "server.cmd"), Resolve("sub/server"), ignoreCase: true);
            Assert.Equal(InPlugin("weather.exe"), Resolve(@".\weather"), ignoreCase: true);
            Assert.Null(Resolve(@"sub\weather"));
        }

        [Fact]
        public void RelativePath_DoesNotSearchPath()
        {
            Assert.Null(Resolve(@".\python"));
        }

        [Fact]
        public void AbsolutePath()
        {
            Assert.Equal(Path.Combine(_pathDir, "python.exe"), Resolve(Path.Combine(_pathDir, "python")), ignoreCase: true);
            Assert.Null(Resolve(Path.Combine(_pathDir, "node")));
        }

        [Fact]
        public void NoPathExt_ExactNameOnly()
        {
            // Windows 以外（PATHEXT を渡さない）
            Assert.Equal("python.exe", Resolve("python.exe", pathExt: null));
            Assert.Null(Resolve("python", pathExt: null));
        }

        [Fact]
        public void EmptyPathExt_UsesDefault()
        {
            Assert.Equal("npx", Resolve("npx", pathExt: ""));
        }

        [Fact]
        public void PathWithInvalidCharacters_Skipped()
        {
            Assert.Equal("python", CommandResolver.Resolve("python", _pluginDir, "C:\\bad|<>\0dir;" + _pathDir, ".EXE"));
        }
    }
}
