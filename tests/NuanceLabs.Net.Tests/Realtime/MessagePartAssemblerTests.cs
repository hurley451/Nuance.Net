using System.Text.Json.Nodes;
using NuanceLabs.Net.Realtime;

namespace NuanceLabs.Net.Tests.Realtime;

public sealed class MessagePartAssemblerTests
{
    private const string Whole = """{"type":"response.event","delegation_id":"del_1","event":{"type":"response.created"}}""";

    [Fact]
    public void NonPartMessageIsReturnedAsIs()
    {
        var assembler = new MessagePartAssembler();
        var message = Parse("""{"type":"session.output_transcript.delta","delta":"hi"}""");

        Assert.Same(message, assembler.Accept(message));
    }

    [Fact]
    public void CompleteSeriesIsJoinedAndParsed()
    {
        var assembler = new MessagePartAssembler();
        var parts = Split(Whole, 3);

        Assert.Null(assembler.Accept(parts[0]));
        Assert.Null(assembler.Accept(parts[1]));
        var whole = assembler.Accept(parts[2]);

        Assert.NotNull(whole);
        Assert.Equal(Whole, whole.ToJsonString());
    }

    [Fact]
    public void NonPartBetweenPartsDropsTheEvent()
    {
        var assembler = new MessagePartAssembler();
        var parts = Split(Whole, 2);
        var other = Parse("""{"type":"session.quiet.started"}""");

        Assert.Null(assembler.Accept(parts[0]));
        Assert.Same(other, assembler.Accept(other));
        Assert.Null(assembler.Accept(parts[1]));
    }

    [Fact]
    public void OutOfOrderPartDropsTheEvent()
    {
        var assembler = new MessagePartAssembler();
        var parts = Split(Whole, 3);

        Assert.Null(assembler.Accept(parts[0]));
        Assert.Null(assembler.Accept(parts[2]));
        Assert.Null(assembler.Accept(parts[1]));
    }

    [Fact]
    public void IndexZeroPartStartsOver()
    {
        var assembler = new MessagePartAssembler();
        var abandoned = Split("""{"type":"abandoned","pad":"xxxxxxxx"}""", 2);
        var parts = Split(Whole, 2);

        Assert.Null(assembler.Accept(abandoned[0]));
        Assert.Null(assembler.Accept(parts[0]));
        var whole = assembler.Accept(parts[1]);

        Assert.NotNull(whole);
        Assert.Equal(Whole, whole.ToJsonString());
    }

    [Fact]
    public void PartWithADifferentIdDropsTheEvent()
    {
        var assembler = new MessagePartAssembler();
        var parts = Split(Whole, 3);
        var other = Split(Whole, 3);
        other[1]["id"] = "evt_42";

        Assert.Null(assembler.Accept(parts[0]));
        Assert.Null(assembler.Accept(other[1]));
        Assert.Null(assembler.Accept(parts[1]));
        Assert.Null(assembler.Accept(parts[2]));
    }

    [Fact]
    public void InterleavedSeriesAreBothDropped()
    {
        var assembler = new MessagePartAssembler();
        var first = Split(Whole, 2);
        var second = Split(Whole, 2);
        foreach (var part in second)
        {
            part["id"] = "evt_42";
        }

        Assert.Null(assembler.Accept(first[0]));
        Assert.Null(assembler.Accept(second[0]));
        Assert.Null(assembler.Accept(first[1]));
        Assert.Null(assembler.Accept(second[1]));
    }

    [Fact]
    public void SeriesOverTheCharacterCapIsDropped()
    {
        var assembler = new MessagePartAssembler();
        var json = $$"""{"type":"big","pad":"{{new string('a', 1_000_000)}}"}""";
        var parts = Split(json, 2);

        Assert.Null(assembler.Accept(parts[0]));
        Assert.Null(assembler.Accept(parts[1]));
    }

    [Fact]
    public void SeriesAtTheCharacterCapIsJoined()
    {
        var assembler = new MessagePartAssembler();
        const string Prefix = "{\"type\":\"big\",\"pad\":\"";
        var json = Prefix + new string('a', 1_000_000 - Prefix.Length - 2) + "\"}";
        var parts = Split(json, 2);

        Assert.Null(assembler.Accept(parts[0]));
        Assert.Equal("big", assembler.Accept(parts[1])?["type"]?.GetValue<string>());
    }

    [Fact]
    public void SeriesOverThePartCapIsDropped()
    {
        var assembler = new MessagePartAssembler();
        var json = $$"""{"type":"many","pad":"{{new string('a', 2_000)}}"}""";

        var tooMany = SplitEvenly(json, 1_025);
        Assert.All(tooMany, part => Assert.Null(assembler.Accept(part)));

        var atCap = SplitEvenly(json, 1_024);
        Assert.All(atCap[..^1], part => Assert.Null(assembler.Accept(part)));
        Assert.Equal("many", assembler.Accept(atCap[^1])?["type"]?.GetValue<string>());
    }

    internal static JsonObject[] Split(string json, int count)
    {
        var size = (json.Length + count - 1) / count;
        return Enumerable.Range(0, count)
            .Select(index => new JsonObject
            {
                ["type"] = "message.part",
                ["id"] = "evt_41",
                ["index"] = index,
                ["count"] = count,
                ["text"] = json.Substring(index * size, Math.Min(size, json.Length - (index * size))),
            })
            .ToArray();
    }

    private static JsonObject[] SplitEvenly(string json, int count) =>
        Enumerable.Range(0, count)
            .Select(index =>
            {
                var start = index * json.Length / count;
                var end = (index + 1) * json.Length / count;
                return new JsonObject
                {
                    ["type"] = "message.part",
                    ["id"] = "evt_41",
                    ["index"] = index,
                    ["count"] = count,
                    ["text"] = json[start..end],
                };
            })
            .ToArray();

    private static JsonObject Parse(string json) => (JsonObject)JsonNode.Parse(json)!;
}
