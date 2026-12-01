using System.IO.Pipes;
using System.Text;
using DDLib.Dev;
using DDLib.DevProtocol;
using Xunit;

namespace DDLib.Tests;

/// <summary>Tests for the dev pipe server, with a thread standing in for the game's frames.</summary>
public sealed class PipeServerTests : IDisposable
{
    /// <summary>A pipe name no other test uses.</summary>
    private readonly string _pipe = FramePump.NewPipeName();

    /// <summary>The queue the server posts to.</summary>
    private readonly CommandQueue _queue = new(TimeSpan.FromSeconds(5));

    /// <summary>Drains the queue like the game's frames would.</summary>
    private readonly FramePump _frames;

    /// <summary>The server under test.</summary>
    private readonly PipeServer _server;

    /// <summary>Starts the frame thread and the server. Every request answers with state `FeFlowUpdate`.</summary>
    public PipeServerTests()
    {
        _frames = new FramePump(_queue);
        _server = new PipeServer(_queue, r => new DevResponse(r.Id, true, null, new DevResult(State: "FeFlowUpdate")), _pipe);
        _server.Start();
    }

    /// <summary>Stops the server and the frame thread.</summary>
    public void Dispose()
    {
        _server.Stop();
        _frames.Dispose();
    }

    /// <summary>A connected test client.</summary>
    /// <param name="pipe">The pipe.</param>
    /// <param name="reader">Reads lines.</param>
    /// <param name="writer">Writes lines.</param>
    private sealed record Client(NamedPipeClientStream Pipe, StreamReader Reader, StreamWriter Writer) : IDisposable
    {
        /// <summary>Sends one line and reads the answer.</summary>
        /// <param name="line">The line.</param>
        /// <returns>The response, or null if it was not valid.</returns>
        public async Task<DevResponse?> Ask(string line)
        {
            await Writer.WriteLineAsync(line);
            return DevJson.ReadResponse(await Reader.ReadLineAsync() ?? "");
        }

        /// <summary>Closes the pipe.</summary>
        public void Dispose() => Pipe.Dispose();
    }

    /// <summary>Connects to the server under test.</summary>
    /// <returns>The client.</returns>
    private async Task<Client> Connect()
    {
        var pipe = new NamedPipeClientStream(".", _pipe, PipeDirection.InOut, PipeOptions.Asynchronous);
        await pipe.ConnectAsync(3000);
        return new Client(pipe, new StreamReader(pipe, Encoding.UTF8), new StreamWriter(pipe, new UTF8Encoding(false)) { AutoFlush = true, NewLine = "\n" });
    }

    /// <summary>A request goes through the queue and its answer comes back with the same id.</summary>
    [Fact]
    public async Task Pipe_RoundTrip()
    {
        using var client = await Connect();

        var res = await client.Ask(DevJson.Write(new DevRequest(5, "state")));

        Assert.NotNull(res);
        Assert.Equal(5, res.Id);
        Assert.True(res.Ok);
        Assert.Equal("FeFlowUpdate", res.Result?.State);
    }

    /// <summary>Bad JSON gets an error, and the same connection keeps working.</summary>
    [Fact]
    public async Task Pipe_BadJson_ErrorsAndKeepsServing()
    {
        using var client = await Connect();

        var bad = await client.Ask("{nope");
        var good = await client.Ask(DevJson.Write(new DevRequest(6, "state")));

        Assert.Equal(new DevResponse(0, false, "bad request"), bad);
        Assert.Equal(6, good?.Id);
        Assert.True(good?.Ok);
    }

    /// <summary>A client that leaves mid-request is dropped, and the next client is served.</summary>
    [Fact]
    public async Task Pipe_ClientDropsMidRequest_NextClientServed()
    {
        using (var first = await Connect())
        {
            await first.Writer.WriteLineAsync(DevJson.Write(new DevRequest(1, "state")));
        }
        using (var half = await Connect())
        {
            await half.Writer.WriteAsync("{\"id\":2,");
        }

        using var next = await Connect();
        var res = await next.Ask(DevJson.Write(new DevRequest(3, "state")));

        Assert.Equal(3, res?.Id);
        Assert.True(res?.Ok);
    }
}
