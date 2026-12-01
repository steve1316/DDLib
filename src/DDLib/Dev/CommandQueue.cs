using System.Collections.Concurrent;
using DDLib.DevProtocol;

namespace DDLib.Dev;

/// <summary>Hands dev requests from the pipe thread to the game thread, which runs them once per frame.</summary>
/// <param name="timeout">How long a request waits for a frame before it fails.</param>
public sealed class CommandQueue(TimeSpan timeout)
{
    /// <summary>One waiting request.</summary>
    /// <param name="Request">The request.</param>
    /// <param name="Run">Runs it on the game thread.</param>
    private sealed record Entry(DevRequest Request, Func<DevRequest, DevResponse> Run)
    {
        /// <summary>Completes when the request ran.</summary>
        public TaskCompletionSource<DevResponse> Done { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>0 waiting, 1 taken by the game thread, 2 timed out. Whoever moves it off 0 owns the entry.</summary>
        public int State;
    }

    /// <summary>Requests waiting for the next frame.</summary>
    private readonly ConcurrentQueue<Entry> _waiting = new();

    /// <summary>Queues a request for the game thread. Safe from any thread.</summary>
    /// <param name="req">The request.</param>
    /// <param name="run">Runs the request on the game thread.</param>
    /// <returns>The response, or a timeout error if no frame ran it in time.</returns>
    public async Task<DevResponse> Post(DevRequest req, Func<DevRequest, DevResponse> run)
    {
        var entry = new Entry(req, run);
        _waiting.Enqueue(entry);
        var finished = await Task.WhenAny(entry.Done.Task, Task.Delay(timeout)).ConfigureAwait(false);
        if (finished != entry.Done.Task && Interlocked.CompareExchange(ref entry.State, 2, 0) == 0) return new DevResponse(req.Id, false, "game did not run a frame");

        // It ran, or the game thread took it just before the timeout. Either way, wait for its result.
        return await entry.Done.Task.ConfigureAwait(false);
    }

    /// <summary>Runs every waiting request. Call it on the game thread, once per frame.</summary>
    public void Drain()
    {
        while (_waiting.TryDequeue(out var entry))
        {
            if (Interlocked.CompareExchange(ref entry.State, 1, 0) != 0) continue;
            DevResponse res;
            try
            {
                res = entry.Run(entry.Request);
            }
            catch (Exception ex)
            {
                res = new DevResponse(entry.Request.Id, false, $"{ex.GetType().Name}: {ex.Message}");
            }
            entry.Done.SetResult(res);
        }
    }
}
