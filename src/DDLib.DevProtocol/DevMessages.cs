// Messages for the dev pipe. Each message is one line of JSON.
using System.Text.Json;
using System.Text.Json.Serialization;

namespace DDLib.DevProtocol;

/// <summary>A request from the MCP server. Only the fields its command needs are set.</summary>
/// <param name="Id">Request id. The response carries the same id.</param>
/// <param name="Cmd">Command: `state`, `screenshot`, `click`, `key`, `text`, `rule`, `rules`, `item`, `items` or `roster`.</param>
/// <param name="X">Click x in frame pixels.</param>
/// <param name="Y">Click y in frame pixels.</param>
/// <param name="Button">Mouse button: `left` or `right`.</param>
/// <param name="Name">Key name or rule name.</param>
/// <param name="Text">Text to type.</param>
/// <param name="Scale">Screenshot scale divisor: 1 or 2.</param>
/// <param name="Value">New rule value, item limit or roster bonus.</param>
/// <param name="ItemType">Item type, like `supply`.</param>
/// <param name="ItemId">Item id, like `shovel`. Null means empty.</param>
/// <param name="Reset">True to put the game's value back.</param>
public sealed record DevRequest(
    int Id, string Cmd, int? X = null, int? Y = null, string? Button = null, string? Name = null, string? Text = null, int? Scale = null,
    double? Value = null, string? ItemType = null, string? ItemId = null, bool? Reset = null);

/// <summary>What a command returns. Only the fields its command fills are set.</summary>
/// <param name="State">App state name.</param>
/// <param name="InCampaign">True while a campaign is loaded.</param>
/// <param name="Width">Frame or image width in pixels.</param>
/// <param name="Height">Frame or image height in pixels.</param>
/// <param name="Path">Screenshot file path.</param>
/// <param name="Name">Rule name, or item `type/id`.</param>
/// <param name="Value">Rule value or item limit.</param>
/// <param name="Values">Every rule or item, by name.</param>
/// <param name="RosterGame">The game's own roster cap from the last time it asked.</param>
/// <param name="RosterResult">The roster cap DDLib gave the game.</param>
public sealed record DevResult(
    string? State = null, bool? InCampaign = null, int? Width = null, int? Height = null, string? Path = null, string? Name = null, double? Value = null,
    Dictionary<string, double>? Values = null, uint? RosterGame = null, uint? RosterResult = null);

/// <summary>The answer to one request.</summary>
/// <param name="Id">The request's id.</param>
/// <param name="Ok">True if the command worked.</param>
/// <param name="Error">Why it failed, when `Ok` is false.</param>
/// <param name="Result">What it returned, when `Ok` is true.</param>
public sealed record DevResponse(int Id, bool Ok, string? Error = null, DevResult? Result = null);

/// <summary>Source-generated JSON for the dev messages, so it works under NativeAOT.</summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(DevRequest))]
[JsonSerializable(typeof(DevResponse))]
[JsonSerializable(typeof(Dictionary<string, double>))]
internal sealed partial class DevJsonContext : JsonSerializerContext;

/// <summary>Reads and writes dev messages as single JSON lines.</summary>
public static class DevJson
{
    /// <summary>Name of the dev pipe.</summary>
    public const string PipeName = "ddlib-dev";

    /// <summary>Writes a request as one JSON line.</summary>
    /// <param name="r">The request.</param>
    /// <returns>The JSON, with no newline.</returns>
    public static string Write(DevRequest r) => JsonSerializer.Serialize(r, DevJsonContext.Default.DevRequest);

    /// <summary>Writes a response as one JSON line.</summary>
    /// <param name="r">The response.</param>
    /// <returns>The JSON, with no newline.</returns>
    public static string Write(DevResponse r) => JsonSerializer.Serialize(r, DevJsonContext.Default.DevResponse);

    /// <summary>Reads a request.</summary>
    /// <param name="line">One JSON line.</param>
    /// <returns>The request, or null if the line is not a valid request.</returns>
    public static DevRequest? ReadRequest(string line) => Read(line, DevJsonContext.Default.DevRequest);

    /// <summary>Reads a response.</summary>
    /// <param name="line">One JSON line.</param>
    /// <returns>The response, or null if the line is not a valid response.</returns>
    public static DevResponse? ReadResponse(string line) => Read(line, DevJsonContext.Default.DevResponse);

    /// <summary>A line reader for the pipe. It leaves the pipe open.</summary>
    /// <param name="pipe">The connected pipe.</param>
    /// <returns>The reader.</returns>
    public static StreamReader LineReader(Stream pipe) => new(pipe, System.Text.Encoding.UTF8, false, 4096, leaveOpen: true);

    /// <summary>A line writer for the pipe: UTF-8 with no BOM, `\n` line ends, flushed after each write. It leaves the pipe open.</summary>
    /// <param name="pipe">The connected pipe.</param>
    /// <returns>The writer.</returns>
    public static StreamWriter LineWriter(Stream pipe) => new(pipe, new System.Text.UTF8Encoding(false), 4096, leaveOpen: true) { AutoFlush = true, NewLine = "\n" };

    /// <summary>Reads one message and turns any JSON error into null.</summary>
    /// <typeparam name="T">Message type.</typeparam>
    /// <param name="line">One JSON line.</param>
    /// <param name="info">Generated type info.</param>
    /// <returns>The message, or null.</returns>
    private static T? Read<T>(string line, System.Text.Json.Serialization.Metadata.JsonTypeInfo<T> info) where T : class
    {
        try
        {
            return JsonSerializer.Deserialize(line, info);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
