using DDLib.Dev;
using DDLib.DevProtocol;
using Xunit;

namespace DDLib.Tests;

/// <summary>Tests for the dev command checks and dispatch.</summary>
public sealed class DevCommandsTests
{
    /// <summary>A fake game that records every input it was sent.</summary>
    private sealed class FakeGame : IGameControl
    {
        /// <summary>Inputs sent, in order.</summary>
        public List<string> Sent { get; } = [];

        /// <summary>App state to report.</summary>
        public AppState State { get; set; } = AppState.TownVisitUpdate;

        /// <summary>Campaign flag to report.</summary>
        public bool InCampaign { get; set; } = true;

        /// <summary>Frame size to report.</summary>
        public (int W, int H) FrameSize => (2560, 1440);

        /// <summary>Records the screenshot.</summary>
        /// <param name="scale">Scale divisor.</param>
        /// <param name="w">Image width.</param>
        /// <param name="h">Image height.</param>
        /// <returns>A fake path.</returns>
        public string Screenshot(int scale, out int w, out int h)
        {
            Sent.Add($"shot {scale}");
            (w, h) = (2560 / scale, 1440 / scale);
            return "C:/shot.png";
        }

        /// <summary>Records the click.</summary>
        /// <param name="x">X in frame pixels.</param>
        /// <param name="y">Y in frame pixels.</param>
        /// <param name="button">SDL button.</param>
        public void Click(int x, int y, byte button) => Sent.Add($"click {x} {y} {button}");

        /// <summary>Records the key if it is `Escape`.</summary>
        /// <param name="name">Key name.</param>
        /// <returns>True for `Escape` only.</returns>
        public bool Key(string name)
        {
            if (name != "Escape") return false;
            Sent.Add($"key {name}");
            return true;
        }

        /// <summary>Records the text.</summary>
        /// <param name="text">The text.</param>
        public void Text(string text) => Sent.Add($"text {text}");

        /// <summary>Rule values. Starts with `time_scale_combat` 1.5 and `quirks_max` 5.</summary>
        private readonly Dictionary<string, double> _rules = new() { ["time_scale_combat"] = 1.5, ["quirks_max"] = 5 };

        /// <summary>Rule keys, sorted.</summary>
        public IReadOnlyList<string> RuleKeys => [.. _rules.Keys.Order(StringComparer.Ordinal)];

        /// <summary>Roster caps to report.</summary>
        public (uint Game, uint Result)? Roster { get; set; } = (10, 12);

        /// <summary>Reads a rule.</summary>
        /// <param name="name">Rule name.</param>
        /// <param name="value">The value.</param>
        /// <returns>`Ok` or `Unknown`.</returns>
        public ValueStatus GetRule(string name, out double value) => _rules.TryGetValue(name, out value) ? ValueStatus.Ok : ValueStatus.Unknown;

        /// <summary>Records and stores a rule.</summary>
        /// <param name="name">Rule name.</param>
        /// <param name="value">New value.</param>
        /// <returns>`Ok` or `Unknown`.</returns>
        public ValueStatus SetRule(string name, double value)
        {
            if (!_rules.ContainsKey(name)) return ValueStatus.Unknown;
            Sent.Add($"setrule {name} {value}");
            _rules[name] = value;
            return ValueStatus.Ok;
        }

        /// <summary>Records a reset and puts 1.5 back.</summary>
        /// <param name="name">Rule name.</param>
        /// <returns>`Ok` or `Unknown`.</returns>
        public ValueStatus ResetRule(string name)
        {
            if (!_rules.ContainsKey(name)) return ValueStatus.Unknown;
            Sent.Add($"resetrule {name}");
            _rules[name] = 1.5;
            return ValueStatus.Ok;
        }

        /// <summary>Knows provision at 12.</summary>
        /// <param name="type">Item type.</param>
        /// <param name="id">Item id.</param>
        /// <param name="limit">The limit.</param>
        /// <returns>`Ok` or `Unknown`.</returns>
        public ValueStatus GetItem(string type, string id, out int limit)
        {
            limit = 12;
            return type == "provision" && id == "" ? ValueStatus.Ok : ValueStatus.Unknown;
        }

        /// <summary>Records an item write.</summary>
        /// <param name="type">Item type.</param>
        /// <param name="id">Item id.</param>
        /// <param name="limit">New limit.</param>
        /// <returns>`Ok`.</returns>
        public ValueStatus SetItem(string type, string id, int limit)
        {
            Sent.Add($"setitem {type}/{id} {limit}");
            return ValueStatus.Ok;
        }

        /// <summary>Records an item reset.</summary>
        /// <param name="type">Item type.</param>
        /// <param name="id">Item id.</param>
        /// <returns>`Ok`.</returns>
        public ValueStatus ResetItem(string type, string id)
        {
            Sent.Add($"resetitem {type}/{id}");
            return ValueStatus.Ok;
        }

        /// <summary>Two items.</summary>
        /// <returns>provision 12 and supply/shovel 4.</returns>
        public IReadOnlyList<(string Type, string Id, int Limit)> Items() => [("provision", "", 12), ("supply", "shovel", 4)];

        /// <summary>Records a roster bonus.</summary>
        /// <param name="bonus">The bonus.</param>
        /// <returns>`Ok`.</returns>
        public ValueStatus SetRosterBonus(int bonus)
        {
            Sent.Add($"bonus {bonus}");
            return ValueStatus.Ok;
        }
    }

    /// <summary>Runs a request that must fail, and checks the game got no input.</summary>
    /// <param name="req">The request.</param>
    /// <param name="game">The fake game.</param>
    /// <returns>The error.</returns>
    private static string Fails(DevRequest req, FakeGame? game = null)
    {
        game ??= new FakeGame();
        var res = DevCommands.Run(req, game);
        Assert.Equal(req.Id, res.Id);
        Assert.False(res.Ok);
        Assert.Empty(game.Sent);
        return res.Error!;
    }

    /// <summary>`state` returns the app state, the campaign flag and the frame size.</summary>
    [Fact]
    public void State_ReturnsStateAndSize()
    {
        var res = DevCommands.Run(new DevRequest(1, "state"), new FakeGame());

        Assert.True(res.Ok);
        Assert.Equal(new DevResult(State: "TownVisitUpdate", InCampaign: true, Width: 2560, Height: 1440, RosterGame: 10, RosterResult: 12), res.Result);
    }

    /// <summary>A click outside the frame is refused.</summary>
    [Fact]
    public void Click_OutsideFrame_ErrorsAndSendsNothing()
    {
        Assert.Contains("outside", Fails(new DevRequest(1, "click", 2560, 10)));
        Assert.Contains("outside", Fails(new DevRequest(2, "click", -1, 10)));
        Assert.Contains("outside", Fails(new DevRequest(3, "click", 10, 1440)));
        Assert.Contains("outside", Fails(new DevRequest(4, "click", null, 10)));
    }

    /// <summary>A button other than left or right is refused.</summary>
    [Fact]
    public void Click_BadButton_Errors()
    {
        Assert.Contains("button", Fails(new DevRequest(1, "click", 10, 10, "middle")));
    }

    /// <summary>A valid click reaches the game, left by default.</summary>
    [Fact]
    public void Click_Valid_CallsGame()
    {
        var game = new FakeGame();

        Assert.True(DevCommands.Run(new DevRequest(1, "click", 10, 20), game).Ok);
        Assert.True(DevCommands.Run(new DevRequest(2, "click", 2559, 1439, "right"), game).Ok);

        Assert.Equal(["click 10 20 1", "click 2559 1439 3"], game.Sent);
    }

    /// <summary>An unknown or missing key name is refused.</summary>
    [Fact]
    public void Key_Unknown_Errors()
    {
        Assert.Contains("Nope", Fails(new DevRequest(1, "key", Name: "Nope")));
        Assert.Contains("name", Fails(new DevRequest(2, "key")));
    }

    /// <summary>Empty or over-long text is refused.</summary>
    [Fact]
    public void Text_TooLong_Errors()
    {
        Assert.Contains("200", Fails(new DevRequest(1, "text", Text: new string('a', 201))));
        Assert.Contains("200", Fails(new DevRequest(2, "text", Text: "")));
        Assert.Contains("200", Fails(new DevRequest(3, "text")));
    }

    /// <summary>Rules cannot be read before a campaign loads.</summary>
    [Fact]
    public void Rule_NoCampaign_Errors()
    {
        Assert.Equal("no campaign loaded, rules are not read yet", Fails(new DevRequest(1, "rule", Name: "time_scale_combat"), new FakeGame { InCampaign = false }));
    }

    /// <summary>An unknown or missing rule name is refused.</summary>
    [Fact]
    public void Rule_Unknown_Errors()
    {
        Assert.Contains("nope", Fails(new DevRequest(1, "rule", Name: "nope")));
        Assert.Contains("name", Fails(new DevRequest(2, "rule")));
    }

    /// <summary>A known rule returns its name and value.</summary>
    [Fact]
    public void Rule_Known_ReturnsValue()
    {
        var res = DevCommands.Run(new DevRequest(1, "rule", Name: "time_scale_combat"), new FakeGame());

        Assert.True(res.Ok);
        Assert.Equal(new DevResult(Name: "time_scale_combat", Value: 1.5), res.Result);
    }

    /// <summary>An unknown command is refused by name.</summary>
    [Fact]
    public void UnknownCommand_Errors()
    {
        Assert.Equal("unknown command jump", Fails(new DevRequest(1, "jump")));
    }

    /// <summary>A rule with a value is written, then read back.</summary>
    [Fact]
    public void Rule_Set_PassesValue()
    {
        var game = new FakeGame();
        var res = DevCommands.Run(new DevRequest(1, "rule", Name: "time_scale_combat", Value: 2), game);

        Assert.True(res.Ok);
        Assert.Equal(["setrule time_scale_combat 2"], game.Sent);
        Assert.Equal(2, res.Result!.Value);
    }

    /// <summary>A rule with reset puts the game's value back and reads it.</summary>
    [Fact]
    public void Rule_Reset()
    {
        var game = new FakeGame();
        var res = DevCommands.Run(new DevRequest(1, "rule", Name: "quirks_max", Reset: true), game);

        Assert.True(res.Ok);
        Assert.Equal(["resetrule quirks_max"], game.Sent);
        Assert.Equal(1.5, res.Result!.Value);
    }

    /// <summary>`rules` returns every key with its value.</summary>
    [Fact]
    public void Rules_ReturnsAll()
    {
        var res = DevCommands.Run(new DevRequest(1, "rules"), new FakeGame());

        Assert.True(res.Ok);
        Assert.Equal(new Dictionary<string, double> { ["quirks_max"] = 5, ["time_scale_combat"] = 1.5 }, res.Result!.Values);
    }

    /// <summary>Items cannot be read or written before a campaign loads.</summary>
    [Fact]
    public void Item_NoCampaign_Fails()
    {
        Assert.Contains("no campaign", Fails(new DevRequest(1, "item", ItemType: "provision", Value: 24), new FakeGame { InCampaign = false }));
        Assert.Contains("no campaign", Fails(new DevRequest(2, "items"), new FakeGame { InCampaign = false }));
    }

    /// <summary>An item limit must be a whole number, and the item needs a type.</summary>
    [Fact]
    public void Item_BadArgs_Fail()
    {
        Assert.Contains("whole number", Fails(new DevRequest(1, "item", ItemType: "provision", Value: 2.5)));
        Assert.Contains("type", Fails(new DevRequest(2, "item")));
    }

    /// <summary>An item limit is written with an empty id by default, then read back.</summary>
    [Fact]
    public void Item_Set_WritesAndReads()
    {
        var game = new FakeGame();
        var res = DevCommands.Run(new DevRequest(1, "item", ItemType: "provision", Value: 24), game);

        Assert.True(res.Ok);
        Assert.Equal(["setitem provision/ 24"], game.Sent);
        Assert.Equal("provision/", res.Result!.Name);
    }

    /// <summary>`items` returns every item keyed `type/id`.</summary>
    [Fact]
    public void Items_ReturnsAll()
    {
        var res = DevCommands.Run(new DevRequest(1, "items"), new FakeGame());

        Assert.Equal(new Dictionary<string, double> { ["provision/"] = 12, ["supply/shovel"] = 4 }, res.Result!.Values);
    }

    /// <summary>`roster` with a value sets the dev bonus, and always returns both caps.</summary>
    [Fact]
    public void Roster_SetsBonus()
    {
        var game = new FakeGame();
        var res = DevCommands.Run(new DevRequest(1, "roster", Value: 2), game);

        Assert.True(res.Ok);
        Assert.Equal(["bonus 2"], game.Sent);
        Assert.Equal((10u, 12u), (res.Result!.RosterGame, res.Result.RosterResult));
    }
}
