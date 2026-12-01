using System.IO.Pipes;
using DDLib.DevProtocol;

namespace DDLib.Dev;

/// <summary>Serves dev requests on a named pipe, one client at a time. Each request runs on the game thread through the queue.</summary>
/// <param name="queue">Queue the game thread drains.</param>
/// <param name="run">Runs a request on the game thread.</param>
/// <param name="pipeName">Pipe name. Tests pass their own.</param>
public sealed class PipeServer(CommandQueue queue, Func<DevRequest, DevResponse> run, string pipeName = DevJson.PipeName)
{
    /// <summary>Stops the loop.</summary>
    private readonly CancellationTokenSource _stop = new();

    /// <summary>The serving loop, or null before `Start`.</summary>
    private Task? _loop;

    /// <summary>Starts serving in the background.</summary>
    public void Start() => _loop ??= Task.Run(Serve);

    /// <summary>Stops serving and waits up to a second for the loop to end.</summary>
    public void Stop()
    {
        _stop.Cancel();
        _loop?.Wait(TimeSpan.FromSeconds(1));
    }

    /// <summary>Waits for a client, serves it until it leaves, then waits for the next.</summary>
    /// <returns>When stopped.</returns>
    private async Task Serve()
    {
        while (!_stop.IsCancellationRequested)
        {
            try
            {
                await using var pipe = new NamedPipeServerStream(pipeName, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await pipe.WaitForConnectionAsync(_stop.Token).ConfigureAwait(false);
                await ServeClient(pipe).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (IOException)
            {
                // The client left mid-request. Drop it and wait for the next one.
            }
            catch (Exception ex)
            {
                Log.Error($"dev pipe threw {ex.GetType().Name}: {ex.Message}");
                await Task.Delay(1000).ConfigureAwait(false);
            }
        }
    }

    /// <summary>Answers one line at a time until the client closes the pipe.</summary>
    /// <param name="pipe">The connected pipe.</param>
    /// <returns>When the client is gone.</returns>
    private async Task ServeClient(Stream pipe)
    {
        using var reader = DevJson.LineReader(pipe);
        await using var writer = DevJson.LineWriter(pipe);
        while (await reader.ReadLineAsync(_stop.Token).ConfigureAwait(false) is { } line)
        {
            var req = DevJson.ReadRequest(line);
            var res = req?.Cmd is null ? new DevResponse(0, false, "bad request") : await queue.Post(req, run).ConfigureAwait(false);
            await writer.WriteLineAsync(DevJson.Write(res)).ConfigureAwait(false);
        }
    }
}
