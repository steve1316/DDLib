using DDLib.DevProtocol;
using Xunit;

namespace DDLib.Tests;

/// <summary>Tests for the dev pipe messages and their JSON form.</summary>
public sealed class DevMessagesTests
{
    /// <summary>A request with every field set reads back equal.</summary>
    [Fact]
    public void Request_RoundTrips()
    {
        var req = new DevRequest(7, "click", 10, 20, "right", "Escape", "hi", 2);

        Assert.Equal(req, DevJson.ReadRequest(DevJson.Write(req)));
    }

    /// <summary>A response with a result reads back with the same values.</summary>
    [Fact]
    public void Response_RoundTrips()
    {
        var res = new DevResponse(3, true, null, new DevResult("TownVisitUpdate", true, 2560, 1440, "C:\\shot.png", "time_scale_combat", 1.5));

        var back = DevJson.ReadResponse(DevJson.Write(res));

        Assert.NotNull(back);
        Assert.Equal(res.Id, back.Id);
        Assert.True(back.Ok);
        Assert.Equal(res.Result, back.Result);
    }

    /// <summary>JSON is one camelCase line and leaves out null fields.</summary>
    [Fact]
    public void Write_IsOneLineCamelCaseWithoutNulls()
    {
        Assert.Equal("{\"id\":1,\"cmd\":\"state\"}", DevJson.Write(new DevRequest(1, "state")));
    }

    /// <summary>Bad JSON gives null instead of throwing.</summary>
    [Fact]
    public void Read_BadJson_ReturnsNull()
    {
        Assert.Null(DevJson.ReadRequest("{nope"));
        Assert.Null(DevJson.ReadRequest(""));
        Assert.Null(DevJson.ReadResponse("{nope"));
    }
}
