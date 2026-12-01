using DDLib.Dev;
using DDLib.DevProtocol;
using Xunit;

namespace DDLib.Tests;

/// <summary>Tests for the queue that runs dev requests on the game thread.</summary>
public sealed class CommandQueueTests
{
    /// <summary>A request runs on the thread that drains, and its response comes back to the poster.</summary>
    [Fact]
    public async Task Post_RunsOnDrainingThread()
    {
        var queue = new CommandQueue(TimeSpan.FromSeconds(5));
        var ranOn = -1;
        var task = queue.Post(new DevRequest(1, "state"), r =>
        {
            ranOn = Environment.CurrentManagedThreadId;
            return new DevResponse(r.Id, true);
        });

        var drainer = new Thread(queue.Drain);
        drainer.Start();
        drainer.Join();
        var res = await task;

        Assert.Equal(drainer.ManagedThreadId, ranOn);
        Assert.Equal(1, res.Id);
        Assert.True(res.Ok);
    }

    /// <summary>A throwing request gives an error response with the exception type and message.</summary>
    [Fact]
    public async Task Post_RunThrows_ReturnsError()
    {
        var queue = new CommandQueue(TimeSpan.FromSeconds(5));
        var task = queue.Post(new DevRequest(2, "state"), _ => throw new InvalidOperationException("boom"));

        queue.Drain();
        var res = await task;

        Assert.Equal(2, res.Id);
        Assert.False(res.Ok);
        Assert.Equal("InvalidOperationException: boom", res.Error);
    }

    /// <summary>With no frame drawn, the request times out and a later drain never runs it.</summary>
    [Fact]
    public async Task Post_NoDrain_TimesOutAndNeverRuns()
    {
        var queue = new CommandQueue(TimeSpan.FromMilliseconds(100));
        var ran = false;

        var res = await queue.Post(new DevRequest(3, "state"), r =>
        {
            ran = true;
            return new DevResponse(r.Id, true);
        });
        queue.Drain();

        Assert.Equal(3, res.Id);
        Assert.False(res.Ok);
        Assert.Equal("game did not run a frame", res.Error);
        Assert.False(ran);
    }

    /// <summary>Draining an empty queue does nothing and does not throw.</summary>
    [Fact]
    public void Drain_Empty_DoesNothing()
    {
        var queue = new CommandQueue(TimeSpan.FromSeconds(1));

        queue.Drain();
        queue.Drain();
    }
}
