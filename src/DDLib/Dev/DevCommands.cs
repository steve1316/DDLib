using DDLib.DevProtocol;
using DDLib.Game;

namespace DDLib.Dev;

/// <summary>What dev commands can do to the game. The live one runs on the game thread, and tests use a fake.</summary>
public interface IGameControl
{
    /// <summary>Current app state.</summary>
    AppState State { get; }

    /// <summary>True while a campaign is loaded.</summary>
    bool InCampaign { get; }

    /// <summary>Frame size in pixels.</summary>
    (int W, int H) FrameSize { get; }

    /// <summary>Saves the current frame as a PNG.</summary>
    /// <param name="scale">1 for full size, 2 for half.</param>
    /// <param name="w">Image width.</param>
    /// <param name="h">Image height.</param>
    /// <returns>The file path.</returns>
    string Screenshot(int scale, out int w, out int h);

    /// <summary>Clicks a point.</summary>
    /// <param name="x">X in frame pixels.</param>
    /// <param name="y">Y in frame pixels.</param>
    /// <param name="button">`SdlEvents.ButtonLeft` or `SdlEvents.ButtonRight`.</param>
    void Click(int x, int y, byte button);

    /// <summary>Presses and releases a key.</summary>
    /// <param name="name">SDL key name, like `Escape` or `Return`.</param>
    /// <returns>False if SDL does not know the name. Nothing is sent then.</returns>
    bool Key(string name);

    /// <summary>Types text.</summary>
    /// <param name="text">The text.</param>
    void Text(string text);

    /// <summary>Every rule key DDLib can read, sorted.</summary>
    IReadOnlyList<string> RuleKeys { get; }

    /// <summary>The roster caps from the last time the game asked, or null while the roster hook is off.</summary>
    (uint Game, uint Result)? Roster { get; }

    /// <summary>Reads a rule.</summary>
    /// <param name="name">Rule name, like `time_scale_combat`.</param>
    /// <param name="value">The value.</param>
    /// <returns>`Ok`, or why it could not read.</returns>
    ValueStatus GetRule(string name, out double value);

    /// <summary>Writes a rule as the `dev` mod.</summary>
    /// <param name="name">Rule name.</param>
    /// <param name="value">New value.</param>
    /// <returns>`Ok`, or why nothing was written.</returns>
    ValueStatus SetRule(string name, double value);

    /// <summary>Puts a rule's game value back.</summary>
    /// <param name="name">Rule name.</param>
    /// <returns>`Ok`, or why it could not reset.</returns>
    ValueStatus ResetRule(string name);

    /// <summary>Reads an item's base stack limit.</summary>
    /// <param name="type">Item type.</param>
    /// <param name="id">Item id, or empty.</param>
    /// <param name="limit">The limit.</param>
    /// <returns>`Ok`, or why it could not read.</returns>
    ValueStatus GetItem(string type, string id, out int limit);

    /// <summary>Writes an item's base stack limit as the `dev` mod.</summary>
    /// <param name="type">Item type.</param>
    /// <param name="id">Item id, or empty.</param>
    /// <param name="limit">New limit.</param>
    /// <returns>`Ok`, or why nothing was written.</returns>
    ValueStatus SetItem(string type, string id, int limit);

    /// <summary>Puts an item's game limit back.</summary>
    /// <param name="type">Item type.</param>
    /// <param name="id">Item id, or empty.</param>
    /// <returns>`Ok`, or why it could not reset.</returns>
    ValueStatus ResetItem(string type, string id);

    /// <summary>Lists every stackable item.</summary>
    /// <returns>Type, id and base stack limit of each.</returns>
    IReadOnlyList<(string Type, string Id, int Limit)> Items();

    /// <summary>Sets the `dev` mod's roster bonus.</summary>
    /// <param name="bonus">Slots to add. 0 clears it.</param>
    /// <returns>`Ok`, or why it was refused.</returns>
    ValueStatus SetRosterBonus(int bonus);
}

/// <summary>Checks dev requests and runs them against the game.</summary>
public static class DevCommands
{
    /// <summary>Longest text one `text` request may type.</summary>
    private const int MaxText = 200;

    /// <summary>Says why a game value call failed.</summary>
    /// <param name="status">The status. Not `Ok`.</param>
    /// <param name="what">The value, like `rule time_scale_combat`.</param>
    /// <returns>The error text.</returns>
    private static string Why(ValueStatus status, string what) => status switch
    {
        ValueStatus.Unknown => $"unknown {what}",
        ValueStatus.Off => $"{what} is off on this game build",
        ValueStatus.NoCampaign => "no campaign loaded",
        ValueStatus.BadValue => $"bad value for {what}",
        ValueStatus.WrongThread => "not on the game thread",
        _ => $"{what} failed: {status}",
    };

    /// <summary>Reads a whole number from a request value.</summary>
    /// <param name="value">The value.</param>
    /// <param name="n">The number.</param>
    /// <returns>True if the value is a whole number that fits an int.</returns>
    private static bool Whole(double value, out int n)
    {
        n = 0;
        if (value != Math.Floor(value) || value < int.MinValue || value > int.MaxValue) return false;
        n = (int)value;
        return true;
    }

    /// <summary>Runs one request. Call it on the game thread. Bad requests are refused before anything reaches the game.</summary>
    /// <param name="req">The request.</param>
    /// <param name="game">The game.</param>
    /// <returns>The response.</returns>
    public static DevResponse Run(DevRequest req, IGameControl game)
    {
        DevResponse Ok(DevResult? result = null) => new(req.Id, true, null, result);
        DevResponse Fail(string error) => new(req.Id, false, error);

        switch (req.Cmd)
        {
            case "state":
                var (fw, fh) = game.FrameSize;
                var roster = game.Roster;
                return Ok(new DevResult(State: game.State.ToString(), InCampaign: game.InCampaign, Width: fw, Height: fh, RosterGame: roster?.Game, RosterResult: roster?.Result));

            case "screenshot":
                var path = game.Screenshot(req.Scale ?? 1, out var w, out var h);
                return Ok(new DevResult(Path: path, Width: w, Height: h));

            case "click":
                var (cw, ch) = game.FrameSize;
                if (req.X is not { } x || req.Y is not { } y || x < 0 || y < 0 || x >= cw || y >= ch) return Fail($"click ({req.X}, {req.Y}) is outside the {cw}x{ch} frame");
                byte? button = req.Button switch { null or "left" => SdlEvents.ButtonLeft, "right" => SdlEvents.ButtonRight, _ => null };
                if (button is not { } b) return Fail($"button must be left or right, not {req.Button}");
                game.Click(x, y, b);
                return Ok();

            case "key":
                if (string.IsNullOrEmpty(req.Name)) return Fail("key needs a name");
                return game.Key(req.Name) ? Ok() : Fail($"unknown key {req.Name}");

            case "text":
                if (string.IsNullOrEmpty(req.Text) || req.Text.Length > MaxText) return Fail($"text must be 1 to {MaxText} characters");
                game.Text(req.Text);
                return Ok();

            case "rule":
            {
                if (string.IsNullOrEmpty(req.Name)) return Fail("rule needs a name");
                if (!game.InCampaign) return Fail("no campaign loaded, rules are not read yet");
                var what = $"rule {req.Name}";
                var status = req.Reset == true ? game.ResetRule(req.Name) : req.Value is { } v ? game.SetRule(req.Name, v) : ValueStatus.Ok;
                var value = 0.0;
                if (status == ValueStatus.Ok) status = game.GetRule(req.Name, out value);
                return status == ValueStatus.Ok ? Ok(new DevResult(Name: req.Name, Value: value)) : Fail(Why(status, what));
            }

            case "rules":
            {
                if (!game.InCampaign) return Fail("no campaign loaded, rules are not read yet");
                var values = new Dictionary<string, double>();
                foreach (var key in game.RuleKeys)
                {
                    if (game.GetRule(key, out var value) == ValueStatus.Ok) values[key] = value;
                }
                return Ok(new DevResult(Values: values));
            }

            case "item":
            {
                if (string.IsNullOrEmpty(req.ItemType)) return Fail("item needs a type");
                var limit = 0;
                if (req.Value is { } v && !Whole(v, out limit)) return Fail($"item limit must be a whole number, not {v}");
                if (!game.InCampaign) return Fail("no campaign loaded, items are not read yet");
                var id = req.ItemId ?? "";
                var name = $"{req.ItemType}/{id}";
                var status = req.Reset == true ? game.ResetItem(req.ItemType, id) : req.Value != null ? game.SetItem(req.ItemType, id, limit) : ValueStatus.Ok;
                if (status == ValueStatus.Ok) status = game.GetItem(req.ItemType, id, out limit);
                return status == ValueStatus.Ok ? Ok(new DevResult(Name: name, Value: limit)) : Fail(Why(status, $"item {name}"));
            }

            case "items":
                if (!game.InCampaign) return Fail("no campaign loaded, items are not read yet");
                return Ok(new DevResult(Values: game.Items().ToDictionary(i => $"{i.Type}/{i.Id}", i => (double)i.Limit)));

            case "roster":
            {
                if (req.Value is { } v)
                {
                    if (!Whole(v, out var bonus)) return Fail($"roster bonus must be a whole number, not {v}");
                    var status = game.SetRosterBonus(bonus);
                    if (status != ValueStatus.Ok) return Fail(Why(status, "roster"));
                }
                var caps = game.Roster;
                return Ok(new DevResult(RosterGame: caps?.Game, RosterResult: caps?.Result));
            }

            default:
                return Fail($"unknown command {req.Cmd}");
        }
    }
}
