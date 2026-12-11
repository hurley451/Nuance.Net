using System.Text.Json.Nodes;
using Nuance.Net.Realtime;

namespace Nuance.Net.Tests.Realtime;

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

    private static JsonObject Parse(string json) => (JsonObject)JsonNode.Parse(json)!;
}
