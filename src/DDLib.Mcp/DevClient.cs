using System.IO.Pipes;
using DDLib.DevProtocol;

namespace DDLib.Mcp;

/// <summary>Sends dev requests to ddlib.dll in the game. Each send opens its own connection, so a game restart needs no reconnect.</summary>
/// <param name="pipeName">Pipe name. Tests pass their own.</param>
public sealed class DevClient(string pipeName = DevJson.PipeName)
{
    /// <summary>How long to wait for the pipe before saying the game is not there.</summary>
    private static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(2);

    /// <summary>The last request id used.</summary>
    private int _lastId;

    /// <summary>One request at a time. The game's pipe has one instance, so a second caller would otherwise time out connecting and look like "not running".</summary>
    private readonly SemaphoreSlim _turn = new(1, 1);

    /// <summary>Sends one request and waits for its answer. Calls queue up behind each other. Never throws for pipe trouble. It answers with `Ok=false` instead.</summary>
    /// <param name="req">The request. Its id is replaced with the next one.</param>
    /// <param name="timeout">How long to wait for the answer once connected. A queued call also waits this long for its turn.</param>
    /// <returns>The game's answer, or a failed response that says what went wrong.</returns>
    public async Task<DevResponse> Send(DevRequest req, TimeSpan timeout)
    {
        req = req with { Id = Interlocked.Increment(ref _lastId) };
        if (!await _turn.WaitAsync(timeout + ConnectTimeout).ConfigureAwait(false)) return new DevResponse(req.Id, false, "pipe busy with another request");
        try
        {
            return await SendNow(req, timeout).ConfigureAwait(false);
        }
        finally
        {
            _turn.Release();
        }
    }

    /// <summary>Connects, sends one request and reads its answer.</summary>
    /// <param name="req">The request, with its id set.</param>
    /// <param name="timeout">How long to wait for the answer once connected.</param>
    /// <returns>The game's answer, or a failed response that says what went wrong.</returns>
    private async Task<DevResponse> SendNow(DevRequest req, TimeSpan timeout)
    {
        await using var pipe = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
        try
        {
            await pipe.ConnectAsync((int)ConnectTimeout.TotalMilliseconds).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is TimeoutException or IOException)
        {
            return new DevResponse(req.Id, false, "game not running or dev pipe off");
        }

        using var cts = new CancellationTokenSource(timeout);
        try
        {
            using var reader = DevJson.LineReader(pipe);
            await using var writer = DevJson.LineWriter(pipe);
            await writer.WriteLineAsync(DevJson.Write(req).AsMemory(), cts.Token).ConfigureAwait(false);
            var line = await reader.ReadLineAsync(cts.Token).ConfigureAwait(false);
            return (line is null ? null : DevJson.ReadResponse(line)) ?? new DevResponse(req.Id, false, "the game closed the pipe without an answer");
        }
        catch (OperationCanceledException)
        {
            return new DevResponse(req.Id, false, $"the game did not answer in {timeout.TotalSeconds:0} s");
        }
        catch (IOException ex)
        {
            return new DevResponse(req.Id, false, $"pipe broke: {ex.Message}");
        }
    }
}
