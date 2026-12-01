using DDLib.Dev;

namespace DDLib.Tests;

/// <summary>A thread that drains a command queue like the game's frames would, until disposed.</summary>
internal sealed class FramePump : IDisposable
{
    /// <summary>The drain thread.</summary>
    private readonly Thread _thread;

    /// <summary>Set to stop the thread.</summary>
    private volatile bool _stop;

    /// <summary>Starts draining.</summary>
    /// <param name="queue">The queue to drain.</param>
    public FramePump(CommandQueue queue)
    {
        _thread = new Thread(() =>
        {
            while (!_stop)
            {
                queue.Drain();
                Thread.Sleep(5);
            }
        }) { IsBackground = true };
        _thread.Start();
    }

    /// <summary>A pipe name no other test uses.</summary>
    /// <returns>The name.</returns>
    public static string NewPipeName() => $"ddlib-test-{Guid.NewGuid():N}";

    /// <summary>Stops the thread and waits for it.</summary>
    public void Dispose()
    {
        _stop = true;
        _thread.Join();
    }
}
