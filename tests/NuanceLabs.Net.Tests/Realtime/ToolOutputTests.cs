using System.Text.Json.Nodes;
using NuanceLabs.Net.Realtime;

namespace NuanceLabs.Net.Tests.Realtime;

public sealed class ToolOutputTests
{
    [Fact]
    public void TextIsAString()
    {
        Assert.Equal("\"Booked.\"", ToolOutput.Text("Booked.").ToWire().ToJsonString());
    }

    [Fact]
    public void JsonIsItsCompactJsonString()
    {
        var output = ToolOutput.Json(new JsonObject { ["sky"] = "light rain", ["temperature_c"] = 14 });

        Assert.Equal("{\"sky\":\"light rain\",\"temperature_c\":14}", output.ToWire().GetValue<string>());
    }

    [Fact]
    public void ErrorIsAnErrorObjectAsJsonString()
    {
        Assert.Equal("{\"error\":{\"message\":\"Card declined\"}}", ToolOutput.Error("Card declined").ToWire().GetValue<string>());
    }

    [Fact]
    public void PartsAreAnArray()
    {
        var output = ToolOutput.Parts(ToolOutputPart.Text("The chart:"), ToolOutputPart.Image("data:image/png;base64,AAAA"));

        Assert.Equal(
            """[{"type":"input_text","text":"The chart:"},{"type":"input_image","image_url":"data:image/png;base64,AAAA"}]""",
            output.ToWire().ToJsonString());
    }

    [Fact]
    public void AToolCallCanBeBuiltDirectly()
    {
        var call = new ToolCall("call_1", "list_repos", """{"filter":"web"}""", "del_1");
        var unparsed = new ToolCall("call_2", "list_repos", "not json", "del_1");

        Assert.Equal("web", call.Arguments!["filter"]!.GetValue<string>());
        Assert.Null(unparsed.Arguments);
        Assert.Throws<ArgumentException>(() => new ToolCall("", "list_repos", "{}", "del_1"));
    }
}
