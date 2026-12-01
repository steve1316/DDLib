using System.ComponentModel;
using System.Globalization;
using System.Text.Json;
using DDLib.DevProtocol;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace DDLib.Mcp;

/// <summary>The MCP tools that drive the game. One instance serves every call, so it remembers the last screenshot's scale.</summary>
/// <param name="host">The game.</param>
/// <param name="saveDir">Folder for the `rules.json` and `items.json` dumps. Defaults to the server's own folder, `build/mcp`.</param>
[McpServerToolType]
public sealed class GameTools(IGameHost host, string? saveDir = null)
{
    /// <summary>Folder for the JSON dumps.</summary>
    private readonly string _saveDir = saveDir ?? AppContext.BaseDirectory;

    /// <summary>How long a dev request may take. The game side gives up after 5 s.</summary>
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(10);

    /// <summary>How long `game_start` waits for the title screen.</summary>
    private static readonly TimeSpan StartTimeout = TimeSpan.FromSeconds(90);

    /// <summary>Extra wait after the title appears. A click right after `FeFlowUpdate` can be lost while the menu fades in.</summary>
    private static readonly TimeSpan TitleSettle = TimeSpan.FromSeconds(3);

    /// <summary>The last screenshot's scale. Click points are in its pixels.</summary>
    private int _scale = 1;

    /// <summary>Notes a screenshot's scale, so later clicks are scaled to match.</summary>
    /// <param name="scale">2 for a half-size shot, anything else for full size.</param>
    /// <returns>The scale the game uses for that value.</returns>
    public int Remember(int scale) => _scale = scale == 2 ? 2 : 1;

    /// <summary>Starts the game and waits for the title screen.</summary>
    /// <returns>What happened.</returns>
    [McpServerTool(Name = "game_start"), Description("Start Darkest Dungeon and wait up to 90 s for the title screen.")]
    public async Task<string> Start()
    {
        if (host.IsRunning) return $"already running. {await State().ConfigureAwait(false)}";
        host.Start();
        var deadline = DateTime.UtcNow + StartTimeout;
        var last = "no answer yet";
        while (DateTime.UtcNow < deadline)
        {
            await Task.Delay(1000).ConfigureAwait(false);
            var res = await host.Send(new DevRequest(0, "state"), TimeSpan.FromSeconds(3)).ConfigureAwait(false);
            last = res.Ok ? $"state {res.Result?.State}" : res.Error ?? "error";
            if (res.Result?.State != "FeFlowUpdate") continue;
            await Task.Delay(TitleSettle).ConfigureAwait(false);
            return "started, on the title screen";
        }
        return $"started, but the title did not show in {StartTimeout.TotalSeconds:0} s. Last: {last}";
    }

    /// <summary>Closes the game, unless a campaign is loaded or the game does not answer.</summary>
    /// <param name="force">Close anyway.</param>
    /// <returns>What happened.</returns>
    [McpServerTool(Name = "game_close"), Description("Close the game. Refused while a campaign is loaded or the game does not answer, unless force is true.")]
    public async Task<string> Close([Description("Close even with a campaign loaded.")] bool force = false) => (await TryClose(force).ConfigureAwait(false)).Text;

    /// <summary>Closes the game, then starts it again.</summary>
    /// <param name="force">Close anyway.</param>
    /// <returns>What happened.</returns>
    [McpServerTool(Name = "game_restart"), Description("Close the game, then start it and wait for the title. Same refusals as game_close.")]
    public async Task<string> Restart([Description("Close even with a campaign loaded.")] bool force = false)
    {
        var (refused, text) = await TryClose(force).ConfigureAwait(false);
        return refused ? text : $"{text}. {await Start().ConfigureAwait(false)}";
    }

    /// <summary>Reads the game's state.</summary>
    /// <returns>The state, whether a campaign is loaded, and the frame size.</returns>
    [McpServerTool(Name = "game_state"), Description("Read the game's state, whether a campaign is loaded, and the frame size.")]
    public async Task<string> State()
    {
        var res = await Ask(new DevRequest(0, "state")).ConfigureAwait(false);
        var r = res.Result;
        return Reply(res, $"state {r?.State}, inCampaign {r?.InCampaign}, frame {r?.Width}x{r?.Height}");
    }

    /// <summary>Reads, writes or resets one rule.</summary>
    /// <param name="name">The rule's name.</param>
    /// <param name="value">New value, or null to only read.</param>
    /// <param name="reset">Put the game's value back.</param>
    /// <returns>The value after the change.</returns>
    [McpServerTool(Name = "game_rule"), Description("Read one rule, such as time_scale_combat. Give value to write it, or reset=true to put the game's value back. Needs a loaded campaign.")]
    public async Task<string> Rule(
        [Description("The rule name.")] string name, [Description("New value. Ints round, bools take 0 or 1.")] double? value = null, [Description("Put the game's value back.")] bool reset = false)
    {
        var res = await Ask(new DevRequest(0, "rule", Name: name, Value: value, Reset: reset ? true : null)).ConfigureAwait(false);
        return Reply(res, $"{name} = {Num(res.Result?.Value)}");
    }

    /// <summary>Reads every rule and saves them to `rules.json`.</summary>
    /// <param name="filter">Text a key must contain to be shown.</param>
    /// <returns>The matching rules and where the full list was saved.</returns>
    [McpServerTool(Name = "game_rules"), Description("Read every rule. Shows the keys containing filter, and saves all of them to rules.json. Needs a loaded campaign.")]
    public async Task<string> Rules([Description("Show only keys containing this text.")] string? filter = null) =>
        await Dump("rules", "rules.json", filter).ConfigureAwait(false);

    /// <summary>Reads, writes or resets one item's base stack limit.</summary>
    /// <param name="type">Item type.</param>
    /// <param name="id">Item id, or empty.</param>
    /// <param name="limit">New limit, or null to only read.</param>
    /// <param name="reset">Put the game's limit back.</param>
    /// <returns>The limit after the change.</returns>
    [McpServerTool(Name = "game_item"), Description("Read an item's base stack limit, like type provision or type supply id shovel. Give limit to write it, or reset=true. Needs a loaded campaign.")]
    public async Task<string> Item(
        [Description("Item type.")] string type, [Description("Item id, empty for none.")] string id = "", [Description("New limit, 1 to 1000000.")] int? limit = null,
        [Description("Put the game's limit back.")] bool reset = false)
    {
        var res = await Ask(new DevRequest(0, "item", Value: limit, ItemType: type, ItemId: id, Reset: reset ? true : null)).ConfigureAwait(false);
        return Reply(res, $"{res.Result?.Name} limit = {Num(res.Result?.Value)}");
    }

    /// <summary>Reads every stackable item and saves them to `items.json`.</summary>
    /// <returns>The items and where they were saved.</returns>
    [McpServerTool(Name = "game_items"), Description("Read every stackable item's base stack limit and save them to items.json. Needs a loaded campaign.")]
    public async Task<string> Items() => await Dump("items", "items.json", null).ConfigureAwait(false);

    /// <summary>Reads the roster caps, and sets the dev bonus when given.</summary>
    /// <param name="bonus">Slots to add, or null to only read.</param>
    /// <returns>The game's cap and DDLib's cap.</returns>
    [McpServerTool(Name = "game_roster"), Description("Read the roster cap: the game's own and the one DDLib gives it. Give bonus to add slots as the dev mod (needs a loaded campaign).")]
    public async Task<string> Roster([Description("Slots to add. 0 clears it.")] int? bonus = null)
    {
        var res = await Ask(new DevRequest(0, "roster", Value: bonus)).ConfigureAwait(false);
        var r = res.Result;
        return Reply(res, r?.RosterGame is null ? "roster hook is off" : $"roster cap: game {r.RosterGame}, DDLib {r.RosterResult}");
    }

    /// <summary>Reads the end of ddlib's log.</summary>
    /// <param name="lines">How many lines at most.</param>
    /// <param name="filter">Text a line must contain.</param>
    /// <returns>The lines.</returns>
    [McpServerTool(Name = "game_log"), Description("Read the last lines of ddlib.log, optionally only lines containing some text.")]
    public string Log([Description("How many lines at most.")] int lines = 40, [Description("Keep only lines containing this text.")] string? filter = null) =>
        host.LogTail(lines, filter);

    /// <summary>Screenshots the game.</summary>
    /// <param name="scale">2 for half size, 1 for full size.</param>
    /// <returns>The image and its size.</returns>
    [McpServerTool(Name = "game_screenshot"), Description("Screenshot the game. Later game_click points are in this image's pixels.")]
    public async Task<CallToolResult> Screenshot([Description("2 for half size, 1 for full size.")] int scale = 2)
    {
        var res = await Ask(new DevRequest(0, "screenshot", Scale: scale)).ConfigureAwait(false);
        if (!res.Ok || res.Result?.Path is not { } path) return new() { IsError = true, Content = [new TextContentBlock { Text = $"error: {res.Error ?? "no image"}" }] };
        var used = Remember(scale);
        var png = await File.ReadAllBytesAsync(path).ConfigureAwait(false);
        return new CallToolResult
        {
            Content = [ImageContentBlock.FromBytes(png, "image/png"), new TextContentBlock { Text = $"{res.Result.Width}x{res.Result.Height}, scale {used}" }],
        };
    }

    /// <summary>Clicks a point of the last screenshot.</summary>
    /// <param name="x">X in the last screenshot's pixels.</param>
    /// <param name="y">Y in the last screenshot's pixels.</param>
    /// <param name="button">left or right.</param>
    /// <returns>What happened.</returns>
    [McpServerTool(Name = "game_click"), Description("Click a point given in the last screenshot's pixels. Works while the game is in the background.")]
    public async Task<string> Click([Description("X in screenshot pixels.")] int x, [Description("Y in screenshot pixels.")] int y, [Description("left or right.")] string button = "left") =>
        Reply(await Ask(new DevRequest(0, "click", X: x * _scale, Y: y * _scale, Button: button)).ConfigureAwait(false), $"clicked ({x}, {y})");

    /// <summary>Presses and releases one key.</summary>
    /// <param name="name">An SDL key name.</param>
    /// <returns>What happened.</returns>
    [McpServerTool(Name = "game_key"), Description("Press one key by SDL name, such as Escape, Return, Space, F5 or A.")]
    public async Task<string> Key([Description("SDL key name.")] string name) =>
        Reply(await Ask(new DevRequest(0, "key", Name: name)).ConfigureAwait(false), $"pressed {name}");

    /// <summary>Types text into the focused text field.</summary>
    /// <param name="text">The text.</param>
    /// <returns>What happened.</returns>
    [McpServerTool(Name = "game_type"), Description("Type text into the game's focused text field, 1 to 200 characters.")]
    public async Task<string> Type([Description("The text.")] string text) =>
        Reply(await Ask(new DevRequest(0, "text", Text: text)).ConfigureAwait(false), $"typed {text.Length} characters");

    /// <summary>Closes the game unless that is unsafe. Shared by `game_close` and `game_restart`.</summary>
    /// <param name="force">Close anyway.</param>
    /// <returns>Whether it was refused, and what to tell the client.</returns>
    private async Task<(bool Refused, string Text)> TryClose(bool force)
    {
        if (!host.IsRunning) return (false, "the game is not running");
        var res = await Ask(new DevRequest(0, "state")).ConfigureAwait(false);
        var state = res.Result?.State;
        if (!force && !res.Ok) return (true, $"refused: the game is running but does not answer ({res.Error}). Pass force=true to close it anyway.");
        if (!force && res.Result?.InCampaign == true) return (true, $"refused: a campaign is loaded (state {state}). Exit to the title first, or pass force=true.");

        // With ddlib's state hook off, the state is unknown and the campaign flag never turns on. Do not trust it then.
        if (!force && (state is null or "None" || int.TryParse(state, out _))) return (true, $"refused: the game's state is unknown ({state ?? "none"}), so a campaign may be loaded. Pass force=true to close anyway.");
        await host.Close().ConfigureAwait(false);
        return (false, "closed");
    }

    /// <summary>Runs a command that returns `Values`, saves them all as JSON, and shows the ones that match.</summary>
    /// <param name="cmd">`rules` or `items`.</param>
    /// <param name="file">File name in the save folder.</param>
    /// <param name="filter">Text a key must contain to be shown, or null for all.</param>
    /// <returns>The shown lines and the saved path.</returns>
    private async Task<string> Dump(string cmd, string file, string? filter)
    {
        var res = await Ask(new DevRequest(0, cmd)).ConfigureAwait(false);
        if (!res.Ok || res.Result?.Values is not { } values) return Reply(res, "no values");
        var sorted = values.OrderBy(kv => kv.Key, StringComparer.Ordinal).ToList();
        var path = Path.Combine(_saveDir, file);
        Directory.CreateDirectory(_saveDir);
        await using (var stream = File.Create(path))
        await using (var json = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true }))
        {
            json.WriteStartObject();
            foreach (var (key, value) in sorted) json.WriteNumber(key, value);
            json.WriteEndObject();
        }
        var shown = sorted.Where(kv => filter == null || kv.Key.Contains(filter, StringComparison.OrdinalIgnoreCase)).Select(kv => $"{kv.Key} = {Num(kv.Value)}").ToList();
        return $"{string.Join("\n", shown)}\n{shown.Count} of {sorted.Count} shown. All saved to {path}";
    }

    /// <summary>Formats a number the same way on every machine.</summary>
    /// <param name="v">The number.</param>
    /// <returns>Its text.</returns>
    private static string Num(double? v) => v?.ToString(CultureInfo.InvariantCulture) ?? "?";

    /// <summary>Sends one request with the usual timeout.</summary>
    /// <param name="req">The request.</param>
    /// <returns>The answer.</returns>
    private Task<DevResponse> Ask(DevRequest req) => host.Send(req, RequestTimeout);

    /// <summary>The text for an answer.</summary>
    /// <param name="res">The answer.</param>
    /// <param name="ok">The text if it worked.</param>
    /// <returns>`ok`, or `error: ...`.</returns>
    private static string Reply(DevResponse res, string ok) => res.Ok ? ok : $"error: {res.Error ?? "no result"}";
}
