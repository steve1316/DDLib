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

        /// <summary>Knows one rule.</summary>
        /// <param name="name">Rule name.</param>
        /// <returns>1.5 for `time_scale_combat`, else null.</returns>
        public float? Rule(string name) => name == "time_scale_combat" ? 1.5f : null;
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
        Assert.Equal(new DevResult(State: "TownVisitUpdate", InCampaign: true, Width: 2560, Height: 1440), res.Result);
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
}
