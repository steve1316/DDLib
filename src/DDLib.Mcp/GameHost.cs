using DDLib.DevProtocol;

namespace DDLib.Mcp;

/// <summary>What the tools need from the game: its process and its dev pipe. Tests fake it.</summary>
public interface IGameHost
{
    /// <summary>True while a game process exists.</summary>
    bool IsRunning { get; }

    /// <summary>Sends one request over the dev pipe.</summary>
    /// <param name="req">The request.</param>
    /// <param name="timeout">How long to wait for the answer.</param>
    /// <returns>The answer, or a failed response that says what went wrong.</returns>
    Task<DevResponse> Send(DevRequest req, TimeSpan timeout);

    /// <summary>Starts the game.</summary>
    void Start();

    /// <summary>Closes the game, killing it if it does not close.</summary>
    /// <returns>When it is gone.</returns>
    Task Close();

    /// <summary>The last lines of ddlib's log.</summary>
    /// <param name="lines">How many lines at most.</param>
    /// <param name="filter">Text a line must contain, or null.</param>
    /// <returns>The lines, joined with newlines.</returns>
    string LogTail(int lines, string? filter);
}

/// <summary>The real game: a `GameProcess` plus a `DevClient`.</summary>
/// <param name="process">The game process.</param>
/// <param name="client">The dev pipe client.</param>
public sealed class GameHost(GameProcess process, DevClient client) : IGameHost
{
    /// <inheritdoc/>
    public bool IsRunning => process.IsRunning;

    /// <inheritdoc/>
    public Task<DevResponse> Send(DevRequest req, TimeSpan timeout) => client.Send(req, timeout);

    /// <inheritdoc/>
    public void Start() => process.Start();

    /// <inheritdoc/>
    public Task Close() => process.Close();

    /// <inheritdoc/>
    public string LogTail(int lines, string? filter) => process.LogTail(lines, filter);
}
