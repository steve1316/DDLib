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

    /// <summary>Reads a rule.</summary>
    /// <param name="name">Rule name, like `time_scale_combat`.</param>
    /// <returns>The value, or null for an unknown rule.</returns>
    float? Rule(string name);
}

/// <summary>Checks dev requests and runs them against the game.</summary>
public static class DevCommands
{
    /// <summary>Longest text one `text` request may type.</summary>
    private const int MaxText = 200;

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
                return Ok(new DevResult(State: game.State.ToString(), InCampaign: game.InCampaign, Width: fw, Height: fh));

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
                if (string.IsNullOrEmpty(req.Name)) return Fail("rule needs a name");
                if (!game.InCampaign) return Fail("no campaign loaded, rules are not read yet");
                return game.Rule(req.Name) is { } value ? Ok(new DevResult(Name: req.Name, Value: value)) : Fail($"unknown rule {req.Name}");

            default:
                return Fail($"unknown command {req.Cmd}");
        }
    }
}
