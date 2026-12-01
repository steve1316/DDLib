using System.Diagnostics;
using DDLib.Dev;
using DDLib.DevProtocol;
using DDLib.Mcp;
using Xunit;

namespace DDLib.Tests;

/// <summary>A game host that answers from canned state and records what the tools asked of it.</summary>
internal sealed class FakeHost : IGameHost
{
    /// <summary>What `state` answers with.</summary>
    public DevResult StateResult { get; set; } = new(State: "FeFlowUpdate", InCampaign: false);

    /// <summary>Answers for other commands, by command name.</summary>
    public Dictionary<string, DevResult> Answers { get; } = [];

    /// <summary>The requests sent so far.</summary>
    public List<DevRequest> Sent { get; } = [];

    /// <summary>How many times `Close` ran.</summary>
    public int Closes { get; private set; }

    /// <inheritdoc/>
    public bool IsRunning { get; set; } = true;

    /// <inheritdoc/>
    public Task<DevResponse> Send(DevRequest req, TimeSpan timeout)
    {
        Sent.Add(req);
        var result = req.Cmd switch
        {
            "state" => StateResult,
            "screenshot" => new DevResult(Width: 1280, Height: 720, Path: "C:/none.png"),
            _ => Answers.GetValueOrDefault(req.Cmd),
        };
        return Task.FromResult(new DevResponse(req.Id, true, null, result));
    }

    /// <inheritdoc/>
    public void Start()
    {
    }

    /// <inheritdoc/>
    public Task Close()
    {
        Closes++;
        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public string LogTail(int lines, string? filter) => "";
}

/// <summary>Tests for the MCP server pieces: the pipe client, the game process and the tools.</summary>
public sealed class McpTests
{
    /// <summary>With nothing serving the pipe, a send fails fast with a plain error.</summary>
    [Fact]
    public async Task DevClient_NoServer_ErrorsWithin3s()
    {
        var client = new DevClient(FramePump.NewPipeName());
        var sw = Stopwatch.StartNew();
        var res = await client.Send(new DevRequest(0, "state"), TimeSpan.FromSeconds(5));
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(3), $"took {sw.Elapsed}");
        Assert.False(res.Ok);
        Assert.Equal("game not running or dev pipe off", res.Error);
    }

    /// <summary>A send reaches a real pipe server and comes back. Ids go up per call.</summary>
    [Fact]
    public async Task DevClient_RoundTrip()
    {
        var pipe = FramePump.NewPipeName();
        var queue = new CommandQueue(TimeSpan.FromSeconds(5));
        using var frames = new FramePump(queue);
        var server = new PipeServer(queue, r => new DevResponse(r.Id, true, null, new DevResult(State: "FeFlowUpdate")), pipe);
        server.Start();
        try
        {
            var client = new DevClient(pipe);
            var req = new DevRequest(0, "state");
            var first = await client.Send(req, TimeSpan.FromSeconds(5));
            var second = await client.Send(req, TimeSpan.FromSeconds(5));
            Assert.True(first.Ok, first.Error);
            Assert.Equal("FeFlowUpdate", first.Result?.State);
            Assert.True(second.Id > first.Id);
        }
        finally
        {
            server.Stop();
        }
    }

    /// <summary>The game is only ever launched with the intro skip. `-forcetown` would drop a save's dungeon run.</summary>
    [Fact]
    public void GameProcess_LaunchArgs_NeverForceTown()
    {
        Assert.Equal(["-skipfeflowintro"], GameProcess.LaunchArgs);
        Assert.DoesNotContain("-forcetown", GameProcess.LaunchArgs);
    }

    /// <summary>The log tail keeps only matching lines, and only the last few of them.</summary>
    [Fact]
    public void LogTail_ReturnsLastLinesFiltered()
    {
        var dir = Directory.CreateTempSubdirectory("ddlib-mcp-").FullName;
        try
        {
            File.WriteAllLines(Path.Combine(dir, "ddlib.log"), Enumerable.Range(0, 100).Select(i => i % 10 == 0 ? $"line {i} ERROR" : $"line {i} INFO"));
            var tail = new GameProcess(dir).LogTail(5, "ERROR");
            Assert.Equal(["line 50 ERROR", "line 60 ERROR", "line 70 ERROR", "line 80 ERROR", "line 90 ERROR"], tail.Split('\n'));
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    /// <summary>Closing with a campaign loaded is refused, and the game is left alone.</summary>
    [Fact]
    public async Task Close_InCampaign_RefusedWithoutForce()
    {
        var host = new FakeHost { StateResult = new DevResult(State: "TownVisitUpdate", InCampaign: true) };
        var text = await new GameTools(host).Close();
        Assert.Contains("refused", text);
        Assert.Contains("campaign", text);
        Assert.Equal(0, host.Closes);
    }

    /// <summary>If the state hook is off, the state is unknown and the campaign flag is never set. Closing must not trust it.</summary>
    /// <param name="state">An unknown state as the game reports it.</param>
    [Theory]
    [InlineData("-1")]
    [InlineData("None")]
    [InlineData(null)]
    public async Task Close_UnknownState_RefusedWithoutForce(string? state)
    {
        var host = new FakeHost { StateResult = new DevResult(State: state, InCampaign: false) };
        var text = await new GameTools(host).Close();
        Assert.Contains("refused", text);
        Assert.Equal(0, host.Closes);
    }

    /// <summary>Two tools at once both get answers. The pipe has one instance, so the second waits its turn instead of failing.</summary>
    [Fact]
    public async Task DevClient_ConcurrentSends_BothAnswered()
    {
        var pipe = FramePump.NewPipeName();
        var queue = new CommandQueue(TimeSpan.FromSeconds(5));
        using var frames = new FramePump(queue);
        var server = new PipeServer(queue, r =>
        {
            // Longer than the client's 2 s connect wait, so an unqueued second call would give up.
            Thread.Sleep(2500);
            return new DevResponse(r.Id, true, null, new DevResult(State: "FeFlowUpdate"));
        }, pipe);
        server.Start();
        try
        {
            var client = new DevClient(pipe);
            var req = new DevRequest(0, "state");
            var both = await Task.WhenAll(client.Send(req, TimeSpan.FromSeconds(10)), client.Send(req, TimeSpan.FromSeconds(10)));
            Assert.All(both, r => Assert.True(r.Ok, r.Error));
        }
        finally
        {
            server.Stop();
        }
    }

    /// <summary>Click points are in the last screenshot's pixels, so they are scaled up to frame pixels.</summary>
    [Fact]
    public async Task Click_ScalesByLastScreenshot()
    {
        var host = new FakeHost();
        var tools = new GameTools(host);
        tools.Remember(2);
        await tools.Click(640, 630);
        var click = host.Sent.Single(r => r.Cmd == "click");
        Assert.Equal((1280, 1260), (click.X, click.Y));
        Assert.Equal("left", click.Button);
    }

    /// <summary>`game_rules` shows the keys that match the filter and saves every rule to `rules.json`.</summary>
    [Fact]
    public async Task Rules_SavesFile()
    {
        var dir = Directory.CreateTempSubdirectory("ddlib_mcp_").FullName;
        var host = new FakeHost();
        host.Answers["rules"] = new DevResult(Values: new() { ["a_rule"] = 1, ["b_rule"] = 2.5 });

        var text = await new GameTools(host, dir).Rules("b_");

        Assert.Contains("b_rule = 2.5", text);
        Assert.DoesNotContain("a_rule", text);
        var json = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(dir, "rules.json"))).RootElement;
        Assert.Equal(1, json.GetProperty("a_rule").GetDouble());
        Assert.Equal(2.5, json.GetProperty("b_rule").GetDouble());
        Assert.Contains(Path.Combine(dir, "rules.json"), text);
    }

    /// <summary>`game_rule` passes the value and the reset flag through.</summary>
    [Fact]
    public async Task Rule_PassesValueAndReset()
    {
        var host = new FakeHost();
        var tools = new GameTools(host);

        await tools.Rule("time_scale_combat", 2);
        await tools.Rule("time_scale_combat", reset: true);

        Assert.Equal([(2.0, (bool?)null), (null, true)], host.Sent.Select(r => (r.Value, r.Reset)));
    }
}
