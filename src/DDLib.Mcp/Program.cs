using DDLib.Mcp;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

// The MCP server runs over stdio. Stdout is the MCP channel, so every log line goes to stderr.
var gameDir = Environment.GetEnvironmentVariable("DDLIB_GAME_DIR") ?? @"F:\SteamLibrary\steamapps\common\DarkestDungeon";
var tools = new GameTools(new GameHost(new GameProcess(gameDir), new DevClient()));

var builder = Host.CreateApplicationBuilder(args);
builder.Logging.ClearProviders();
builder.Logging.AddConsole(o => o.LogToStandardErrorThreshold = LogLevel.Trace);
builder.Services.AddMcpServer().WithStdioServerTransport().WithTools(tools);
await builder.Build().RunAsync();
