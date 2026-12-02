# McpHostLib

[日本語](README.md) | English

A .NET host library for using [MCP (Model Context Protocol)](https://modelcontextprotocol.io/) plugins from an app. It provides loading plugin manifests (`plugin.json`), starting, stopping, and restarting plugin processes, and an MCP client (getting the lists of tools and prompts, calling tools, and getting prompts). It uses the official [C# SDK](https://github.com/modelcontextprotocol/csharp-sdk) (`ModelContextProtocol.Core`) for MCP communication.

It was written as the plugin system of [DiscordLLMChatBot](https://github.com/satoru634/DiscordLLMChatBot) (a Discord chatbot that uses a local LLM), which includes it as a Git submodule. It contains no code for external services such as Discord or Ollama, or for a UI.

## Features

- **Loading manifests**: Reads `plugin.json` from each folder directly under the plugin folder (such as `plugins/`) and validates its fields (comments and trailing commas are allowed). Folders that cannot be loaded are returned with the reason.
- **Process management**: Starts each plugin with its folder as the working folder, passing the settings as environment variables. Before starting, it checks that the command can be found (in the plugin folder, PATH, and PATHEXT). A plugin that fails to start or exits unexpectedly is restarted after 2 seconds (up to 3 times). Stopping terminates the processes, including child processes.
- **State change notifications**: Notifies when a plugin started, failed to start, exited unexpectedly, will be restarted, gave up restarting, or stopped, with a message suitable for logs and details (the reason, the exit code, and the last 10 lines of standard error).
- **MCP client**: Communicates over standard input and output, and gets the lists of tools (`tools/list`) and prompts (`prompts/list`) at startup. Tool call (`tools/call`) results are returned as text (content that cannot be text, such as images, is replaced with a placeholder). The text of prompts (`prompts/get`) can also be obtained.
- **Localized messages**: The reasons for loading failures, the state change messages, and exception messages are available in Japanese (default) and English.

Permission checks, passing tools to an LLM, settings screens, and encrypting secret values are the responsibility of the app that uses this library.

## Requirements

- .NET 8
- The runtime required by each plugin (Python, Node.js, and so on, depending on the plugin)

For how to write plugins (manifest fields, receiving settings, tools, prompts), see the [plugin development guide](https://github.com/satoru634/DiscordLLMChatBot/blob/master/doc/plugin_development.en.md) and the [sample plugins](https://github.com/satoru634/DiscordLLMChatBot/tree/master/samples/plugins) of DiscordLLMChatBot.

## Usage

No NuGet package is published. Get the repository (for example, as a submodule) and use it as a project reference.

```powershell
git submodule add https://github.com/satoru634/McpHostLib.git McpHostLib
dotnet add <YourProject>.csproj reference McpHostLib/McpHostLib/McpHostLib.csproj
```

An example manifest (`plugins/example.dice/plugin.json`):

```jsonc
{
  "id": "example.dice",
  "name": "Dice",
  "version": "1.0.0",
  "author": "example",
  "command": ".venv\\Scripts\\python.exe",
  "args": ["server.py"],
  "settings": [
    { "key": "MAX_DICE", "label": "Maximum number of dice", "type": "number", "default": 10 }
  ]
}
```

An example that loads and starts plugins, then calls a tool:

```csharp
using System.Globalization;
using System.Text.Json;
using McpHostLib;
using McpHostLib.Models;
using McpHostLib.Services;

var culture = CultureInfo.GetCultureInfo("en");

// Load the manifests (plugin.json) from the folders directly under plugins
PluginDiscoveryResult discovery = PluginManifestLoader.LoadAll(@"C:\MyApp\plugins", culture);
foreach (PluginLoadError error in discovery.Errors)
{
    Console.WriteLine($"{error.Directory}: {error.Message}");
}

var host = new PluginHost { Culture = culture };

// State changes (started, exited unexpectedly, restarting, ...). Raised on the thread running the plugin
host.StateChanged += (_, e) => Console.WriteLine($"[{e.PluginName}] {e.Message} {e.Detail}");

// Settings are passed as environment variables. Waits until the first start of every plugin has finished
await host.StartAsync(discovery.Manifests.Select(manifest =>
    new PluginStartInfo(manifest, new Dictionary<string, string> { ["MAX_DICE"] = "5" })));

// Tools of the started plugins
foreach (PluginStatus plugin in host.GetPlugins())
{
    foreach (PluginTool tool in plugin.Tools)
    {
        Console.WriteLine($"{plugin.Id} / {tool.Name}: {tool.Description}");
    }
}

// Call a tool (the arguments are a JSON object)
try
{
    using JsonDocument arguments = JsonDocument.Parse("""{ "count": 2, "sides": 6 }""");
    PluginToolResult result = await host.CallToolAsync("example.dice", "roll_dice", arguments.RootElement);
    Console.WriteLine(result.IsError ? $"Failed: {result.Text}" : result.Text);
}
catch (McpHostException ex)
{
    // Tell the cause apart with ex.Kind (StartFailed, NotRunning, RequestFailed)
    Console.WriteLine($"{ex.Kind}: {ex.Message}");
}

// Get the text of a prompt
string prompt = await host.GetPromptTextAsync("example.dice", "game_master");

// Stop all plugins
await host.StopAsync();
```

### Notes

- Plugins run with the same user permissions as the host app. Start only plugins you trust.
- The lists of tools and prompts are obtained once at startup (list change notifications are not supported).
- The start timeout (30 seconds), the delay before restarting (2 seconds), and the maximum number of restarts (3) can be changed with `PluginHostOptions`.
- Cancellation by the caller is thrown as `OperationCanceledException`.

## Build and test

```powershell
dotnet build McpHostLib.sln
dotnet test McpHostLib.sln
```

The integration tests actually start the process of a test MCP server (`McpHostLibTestServer`). In some environments, `dotnet test` cannot discover the xUnit v3 tests. In that case, run `McpHostLibTests/bin/Debug/net8.0/McpHostLibTests.exe` directly.

## License

[MIT License](LICENSE)
