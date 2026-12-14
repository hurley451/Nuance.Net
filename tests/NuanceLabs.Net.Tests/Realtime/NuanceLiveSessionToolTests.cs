using System.Text.Json.Nodes;
using NuanceLabs.Net.Realtime;

namespace NuanceLabs.Net.Tests.Realtime;

public sealed class NuanceLiveSessionToolTests
{
    private const string DelegationCreated =
        """{ "type": "session.delegation.created", "event_id": "evt_d", "delegation": { "id": "del_1", "type": "delegation", "target": "responses" } }""";

    private const string WeatherResult = """{"type":"response.item.create","item":{"type":"function_call_output","call_id":"del_1_c1","output":"{\"sky\":\"light rain\",\"temperature_c\":14}"}}""";

    [Fact]
    public async Task ResultAfterCompletedIsSentWithResponseCreate()
    {
        await using var kit = await SessionTestKit.CreateStartedAsync();
        kit.Transport.ReceiveEvent(DelegationCreated);
        kit.Transport.ReceiveEvent(Created("resp_1"));
        kit.Transport.ReceiveEvent(FunctionCall("del_1_c1", "get_weather", """{"city":"Paris"}"""));
        await kit.ReceiveAndWaitAsync(Completed("resp_1"), "resp_1:completed");

        var call = Assert.Single(kit.Calls.Items);
        Assert.Equal("del_1_c1", call.CallId);
        Assert.Equal("get_weather", call.Name);
        Assert.Equal("""{"city":"Paris"}""", call.ArgumentsJson);
        Assert.Equal("Paris", call.Arguments?["city"]?.GetValue<string>());
        Assert.Equal("del_1", call.DelegationId);
        Assert.Empty(kit.Transport.Sent);

        await kit.Session.SendToolResultAsync(call.CallId, Weather());

        Assert.Equal([WeatherResult, """{"type":"response.create"}"""], kit.Transport.Sent.Select(s => s.Text));
    }

    [Fact]
    public async Task ResultBeforeCompletedWaitsForCompleted()
    {
        await using var kit = await SessionTestKit.CreateStartedAsync();
        kit.Transport.ReceiveEvent(Created("resp_1"));
        kit.Transport.ReceiveEvent(FunctionCall("del_1_c1", "get_weather", """{"city":"Paris"}"""));
        var call = await kit.Calls.WaitForAsync(_ => true);

        await kit.Session.SendToolResultAsync(call.CallId, Weather());
        Assert.Empty(kit.Transport.Sent);

        kit.Transport.ReceiveEvent(Completed("resp_1"));
        var sent = await kit.Transport.WaitForSentAsync(2);

        Assert.Equal([WeatherResult, """{"type":"response.create"}"""], sent.Select(s => s.Text));
    }

    [Fact]
    public async Task TwoCallsAreSentInCallOrderOnceBothHaveResults()
    {
        await using var kit = await SessionTestKit.CreateStartedAsync();
        kit.Transport.ReceiveEvent(Created("resp_1"));
        kit.Transport.ReceiveEvent(FunctionCall("del_1_c1", "first", "{}"));
        kit.Transport.ReceiveEvent(FunctionCall("del_1_c2", "second", "{}"));
        await kit.ReceiveAndWaitAsync(Completed("resp_1"), "resp_1:completed");

        await kit.Session.SendToolResultAsync("del_1_c2", ToolOutput.Text("two"), reply: false);
        Assert.Empty(kit.Transport.Sent);
        await kit.Session.SendToolResultAsync("del_1_c1", ToolOutput.Text("one"));

        Assert.Equal(
            [
                """{"type":"response.item.create","item":{"type":"function_call_output","call_id":"del_1_c1","output":"one"}}""",
                """{"type":"response.item.create","item":{"type":"function_call_output","call_id":"del_1_c2","output":"two","reply":false}}""",
                """{"type":"response.create"}""",
            ],
            kit.Transport.Sent.Select(s => s.Text));
    }

    [Fact]
    public async Task ReplyFalseIsWrittenOnTheItem()
    {
        await using var kit = await SessionTestKit.CreateStartedAsync();
        kit.Transport.ReceiveEvent(Created("resp_1"));
        kit.Transport.ReceiveEvent(FunctionCall("del_1_c1", "update_score", "{}"));
        await kit.ReceiveAndWaitAsync(Completed("resp_1"), "resp_1:completed");

        await kit.Session.SendToolResultAsync("del_1_c1", ToolOutput.Text("ok"), reply: false);

        Assert.Equal(
            """{"type":"response.item.create","item":{"type":"function_call_output","call_id":"del_1_c1","output":"ok","reply":false}}""",
            kit.Transport.Sent[0].Text);
    }

    [Fact]
    public async Task PartsResultIsSentAsAnArray()
    {
        await using var kit = await SessionTestKit.CreateStartedAsync();
        kit.Transport.ReceiveEvent(Created("resp_1"));
        kit.Transport.ReceiveEvent(FunctionCall("del_1_c1", "chart", "{}"));
        await kit.ReceiveAndWaitAsync(Completed("resp_1"), "resp_1:completed");

        await kit.Session.SendToolResultAsync("del_1_c1", ToolOutput.Parts(ToolOutputPart.Text("Here."), ToolOutputPart.Image("data:image/png;base64,AA==")));

        Assert.Equal(
            """{"type":"response.item.create","item":{"type":"function_call_output","call_id":"del_1_c1","output":[{"type":"input_text","text":"Here."},{"type":"input_image","image_url":"data:image/png;base64,AA=="}]}}""",
            kit.Transport.Sent[0].Text);
    }

    [Fact]
    public async Task FailedResponseDropsPendingResults()
    {
        await using var kit = await SessionTestKit.CreateStartedAsync();
        kit.Transport.ReceiveEvent(Created("resp_1"));
        kit.Transport.ReceiveEvent(FunctionCall("del_1_c1", "get_weather", "{}"));
        await kit.Calls.WaitForAsync(_ => true);
        await kit.Session.SendToolResultAsync("del_1_c1", Weather());

        kit.Transport.ReceiveEvent(Failed());
        var failure = await kit.Failures.WaitForAsync(_ => true);
        kit.Transport.ReceiveEvent(Created("resp_2"));
        kit.Transport.ReceiveEvent(FunctionCall("del_1_c2", "get_weather", "{}"));
        await kit.ReceiveAndWaitAsync(Completed("resp_2"), "resp_2:completed");
        Assert.Equal("backend_error", failure.Event["response"]?["error"]?["code"]?.GetValue<string>());
        Assert.Empty(kit.Transport.Sent);

        await kit.Session.SendToolResultAsync("del_1_c2", ToolOutput.Text("again"));

        Assert.Equal(
            [
                """{"type":"response.item.create","item":{"type":"function_call_output","call_id":"del_1_c2","output":"again"}}""",
                """{"type":"response.create"}""",
            ],
            kit.Transport.Sent.Select(s => s.Text));
    }

    [Fact]
    public async Task RoundWithoutCallsSendsNothing()
    {
        await using var kit = await SessionTestKit.CreateStartedAsync();
        kit.Transport.ReceiveEvent(Created("resp_2"));
        kit.Transport.ReceiveEvent("""{ "type": "response.event", "delegation_id": "del_1", "event": { "type": "response.output_item.done", "item": { "type": "message", "role": "assistant", "phase": "final_answer", "content": [] } } }""");
        await kit.ReceiveAndWaitAsync(Completed("resp_2"), "resp_2:completed");

        Assert.Empty(kit.Calls.Items);
        Assert.Empty(kit.Transport.Sent);
    }

    [Fact]
    public async Task ResultChecksThrowBeforeSending()
    {
        await using var kit = await SessionTestKit.CreateStartedAsync();
        kit.Transport.ReceiveEvent(Created("resp_1"));
        kit.Transport.ReceiveEvent(FunctionCall("del_1_c1", "get_weather", "not json"));
        await kit.ReceiveAndWaitAsync(Completed("resp_1"), "resp_1:completed");
        var session = kit.Session;
        var image = ToolOutputPart.Image("data:image/png;base64,AA==");

        Assert.Null(Assert.Single(kit.Calls.Items).Arguments);
        await Assert.ThrowsAsync<ArgumentException>(() => session.SendToolResultAsync("unknown", ToolOutput.Text("x")));
        await Assert.ThrowsAsync<ArgumentException>(() => session.SendToolResultAsync("del_1_c1", ToolOutput.Text(new string('a', 24_001))));
        await Assert.ThrowsAsync<ArgumentException>(() => session.SendToolResultAsync("del_1_c1", ToolOutput.Json(new JsonObject { ["a"] = new string('a', 23_993) })));
        await Assert.ThrowsAsync<ArgumentException>(() => session.SendToolResultAsync("del_1_c1", ToolOutput.Parts(image, image, image, image, image)));
        Assert.Empty(kit.Transport.Sent);

        await session.SendToolResultAsync("del_1_c1", ToolOutput.Json(new JsonObject { ["a"] = new string('a', 23_992) }));
        await Assert.ThrowsAsync<InvalidOperationException>(() => session.SendToolResultAsync("del_1_c1", ToolOutput.Text("again")));
        Assert.Equal(2, kit.Transport.Sent.Count);
    }

    [Fact]
    public async Task SecondResultBeforeTheRoundIsSentThrows()
    {
        await using var kit = await SessionTestKit.CreateStartedAsync();
        kit.Transport.ReceiveEvent(Created("resp_1"));
        kit.Transport.ReceiveEvent(FunctionCall("del_1_c1", "first", "{}"));
        kit.Transport.ReceiveEvent(FunctionCall("del_1_c2", "second", "{}"));
        await kit.ReceiveAndWaitAsync(Completed("resp_1"), "resp_1:completed");

        await kit.Session.SendToolResultAsync("del_1_c1", ToolOutput.Text("one"));

        await Assert.ThrowsAsync<InvalidOperationException>(() => kit.Session.SendToolResultAsync("del_1_c1", ToolOutput.Text("again")));
        Assert.Empty(kit.Transport.Sent);
    }

    [Fact]
    public async Task CompletingResultWithACancelledTokenStillSendsTheWholeRound()
    {
        await using var kit = await SessionTestKit.CreateStartedAsync();
        kit.Transport.ReceiveEvent(Created("resp_1"));
        kit.Transport.ReceiveEvent(FunctionCall("del_1_c1", "first", "{}"));
        kit.Transport.ReceiveEvent(FunctionCall("del_1_c2", "second", "{}"));
        await kit.ReceiveAndWaitAsync(Completed("resp_1"), "resp_1:completed");
        await kit.Session.SendToolResultAsync("del_1_c1", ToolOutput.Text("one"));
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await kit.Session.SendToolResultAsync("del_1_c2", ToolOutput.Text("two"), cancellationToken: cancelled.Token);

        Assert.Equal(
            [
                """{"type":"response.item.create","item":{"type":"function_call_output","call_id":"del_1_c1","output":"one"}}""",
                """{"type":"response.item.create","item":{"type":"function_call_output","call_id":"del_1_c2","output":"two"}}""",
                """{"type":"response.create"}""",
            ],
            kit.Transport.Sent.Select(s => s.Text));
        Assert.Empty(kit.Errors.Items);
    }

    [Fact]
    public async Task FailedSendOfATakenRoundRaisesBackgroundErrorAndRethrows()
    {
        await using var kit = await SessionTestKit.CreateStartedAsync();
        kit.Transport.ReceiveEvent(Created("resp_1"));
        kit.Transport.ReceiveEvent(FunctionCall("del_1_c1", "get_weather", "{}"));
        await kit.ReceiveAndWaitAsync(Completed("resp_1"), "resp_1:completed");
        var failure = new IOException("link down");
        kit.Transport.PublishFailure = failure;

        var thrown = await Assert.ThrowsAsync<IOException>(() => kit.Session.SendToolResultAsync("del_1_c1", Weather()));

        Assert.Same(failure, thrown);
        Assert.Same(failure, Assert.Single(kit.Errors.Items));
    }

    [Fact]
    public async Task ACallRepeatedAfterItsResultSendFailedIsRaisedAgain()
    {
        await using var kit = await SessionTestKit.CreateStartedAsync();
        kit.Transport.ReceiveEvent(Created("resp_1"));
        kit.Transport.ReceiveEvent(FunctionCall("del_1_c1", "get_weather", "{}"));
        await kit.ReceiveAndWaitAsync(Completed("resp_1"), "resp_1:completed");
        kit.Transport.PublishFailure = new IOException("link down");
        await Assert.ThrowsAsync<IOException>(() => kit.Session.SendToolResultAsync("del_1_c1", Weather()));
        kit.Transport.PublishFailure = null;

        kit.Transport.ReceiveEvent(Created("resp_2"));
        kit.Transport.ReceiveEvent(FunctionCall("del_1_c1", "get_weather", "{}"));
        await kit.ReceiveAndWaitAsync(Completed("resp_2"), "resp_2:completed");
        await kit.Session.SendToolResultAsync("del_1_c1", Weather());

        Assert.Equal(2, kit.Calls.Items.Count);
        Assert.Equal(2, kit.Transport.Sent.Count);
    }

    [Fact]
    public async Task SentAndFailedRoundsForgetTheirCalls()
    {
        await using var kit = await SessionTestKit.CreateStartedAsync();
        kit.Transport.ReceiveEvent(Created("resp_1"));
        kit.Transport.ReceiveEvent(FunctionCall("del_1_c1", "get_weather", "{}"));
        await kit.ReceiveAndWaitAsync(Completed("resp_1"), "resp_1:completed");
        await kit.Session.SendToolResultAsync("del_1_c1", Weather());
        kit.Transport.ReceiveEvent(Created("resp_2"));
        kit.Transport.ReceiveEvent(FunctionCall("del_1_c2", "get_weather", "{}"));
        kit.Transport.ReceiveEvent(Failed());
        await kit.Failures.WaitForAsync(_ => true);

        await Assert.ThrowsAsync<InvalidOperationException>(() => kit.Session.SendToolResultAsync("del_1_c1", Weather()));
        await Assert.ThrowsAsync<ArgumentException>(() => kit.Session.SendToolResultAsync("del_1_c2", Weather()));
        Assert.Equal(2, kit.Transport.Sent.Count);
    }

    [Fact]
    public async Task ACallRepeatedAfterItsRoundFailedIsRaisedAgain()
    {
        await using var kit = await SessionTestKit.CreateStartedAsync();
        kit.Transport.ReceiveEvent(Created("resp_1"));
        kit.Transport.ReceiveEvent(FunctionCall("del_1_c1", "get_weather", "{}"));
        kit.Transport.ReceiveEvent(Failed());
        await kit.Failures.WaitForAsync(_ => true);

        kit.Transport.ReceiveEvent(Created("resp_2"));
        kit.Transport.ReceiveEvent(FunctionCall("del_1_c1", "get_weather", "{}"));
        await kit.ReceiveAndWaitAsync(Completed("resp_2"), "resp_2:completed");
        await kit.Session.SendToolResultAsync("del_1_c1", Weather());

        Assert.Equal(2, kit.Calls.Items.Count);
        Assert.Equal(2, kit.Transport.Sent.Count);
    }

    [Fact]
    public async Task ACallRepeatedAfterItsRoundWasAnsweredIsNotRaisedAgain()
    {
        await using var kit = await SessionTestKit.CreateStartedAsync();
        kit.Transport.ReceiveEvent(Created("resp_1"));
        kit.Transport.ReceiveEvent(FunctionCall("del_1_c1", "get_weather", "{}"));
        await kit.ReceiveAndWaitAsync(Completed("resp_1"), "resp_1:completed");
        await kit.Session.SendToolResultAsync("del_1_c1", Weather());

        kit.Transport.ReceiveEvent(Created("resp_2"));
        kit.Transport.ReceiveEvent(FunctionCall("del_1_c1", "get_weather", "{}"));
        await kit.ReceiveAndWaitAsync(Completed("resp_2"), "resp_2:completed");

        Assert.Single(kit.Calls.Items);
        Assert.Equal(2, kit.Transport.Sent.Count);
    }

    [Fact]
    public async Task ToolHandlerFinishingAfterTheRoundFailedSendsNothingAndRaisesNoError()
    {
        await using var kit = await SessionTestKit.CreateStartedAsync();
        var release = new TaskCompletionSource<ToolOutput>(TaskCreationOptions.RunContinuationsAsynchronously);
        var handled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        kit.Session.ToolHandler = async (_, _) =>
        {
            var output = await release.Task;
            handled.TrySetResult();
            return output;
        };
        kit.Transport.ReceiveEvent(Created("resp_1"));
        kit.Transport.ReceiveEvent(FunctionCall("del_1_c1", "get_weather", "{}"));
        kit.Transport.ReceiveEvent(Failed());
        await kit.Failures.WaitForAsync(_ => true);

        release.SetResult(Weather());
        await handled.Task.WaitAsync(TestTimeouts.Wait);
        await Task.Delay(50);

        Assert.Empty(kit.Transport.Sent);
        Assert.Empty(kit.Errors.Items);
    }

    [Fact]
    public async Task ToolHandlerRunsEachCallAndSendsItsResult()
    {
        await using var kit = await SessionTestKit.CreateStartedAsync();
        kit.Session.ToolHandler = (call, _) =>
            Task.FromResult(ToolOutput.Json(new JsonObject { ["sky"] = "light rain", ["temperature_c"] = 14 }));

        kit.Transport.ReceiveEvent(Created("resp_1"));
        kit.Transport.ReceiveEvent(FunctionCall("del_1_c1", "get_weather", """{"city":"Paris"}"""));
        kit.Transport.ReceiveEvent(Completed("resp_1"));
        var sent = await kit.Transport.WaitForSentAsync(2);

        Assert.Equal([WeatherResult, """{"type":"response.create"}"""], sent.Select(s => s.Text));
        Assert.Single(kit.Calls.Items);
    }

    [Fact]
    public async Task ToolHandlerExceptionSendsAnErrorResult()
    {
        await using var kit = await SessionTestKit.CreateStartedAsync();
        kit.Session.ToolHandler = (_, _) => throw new InvalidOperationException("boom");

        kit.Transport.ReceiveEvent(Created("resp_1"));
        kit.Transport.ReceiveEvent(FunctionCall("del_1_c1", "get_weather", "{}"));
        kit.Transport.ReceiveEvent(Completed("resp_1"));
        var sent = await kit.Transport.WaitForSentAsync(2);
        var error = await kit.Errors.WaitForAsync(_ => true);

        Assert.Equal("boom", error.Message);
        Assert.Equal(
            [
                """{"type":"response.item.create","item":{"type":"function_call_output","call_id":"del_1_c1","output":"{\"error\":{\"message\":\"That tool failed.\"}}"}}""",
                """{"type":"response.create"}""",
            ],
            sent.Select(s => s.Text));
    }

    private static ToolOutput Weather() => ToolOutput.Json(new JsonObject { ["sky"] = "light rain", ["temperature_c"] = 14 });

    private static string Created(string responseId) =>
        $$"""{ "type": "response.event", "event_id": "{{responseId}}:created", "delegation_id": "del_1", "event": { "type": "response.created", "response": { "id": "{{responseId}}", "status": "in_progress" } } }""";

    private static string Completed(string responseId) =>
        $$"""{ "type": "response.event", "event_id": "{{responseId}}:completed", "delegation_id": "del_1", "event": { "type": "response.completed", "response": { "id": "{{responseId}}", "status": "completed" } } }""";

    private static string Failed() =>
        """{ "type": "response.event", "delegation_id": "del_1", "event": { "type": "response.failed", "response": { "id": "resp_1", "status": "failed", "error": { "code": "backend_error" } } } }""";

    private static string FunctionCall(string callId, string name, string arguments) =>
        new JsonObject
        {
            ["type"] = "response.event",
            ["delegation_id"] = "del_1",
            ["event"] = new JsonObject
            {
                ["type"] = "response.output_item.done",
                ["item"] = new JsonObject
                {
                    ["type"] = "function_call",
                    ["call_id"] = callId,
                    ["name"] = name,
                    ["arguments"] = arguments,
                },
            },
        }.ToJsonString();

    [Fact]
    public async Task CancellingTheWaitStillSendsTheRound()
    {
        await using var kit = await SessionTestKit.CreateStartedAsync();
        kit.Transport.ReceiveEvent(Created("resp_1"));
        kit.Transport.ReceiveEvent(FunctionCall("del_1_c1", "get_weather", "{}"));
        await kit.ReceiveAndWaitAsync(Completed("resp_1"), "resp_1:completed");
        kit.Transport.PublishGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var stop = new CancellationTokenSource();

        var sending = kit.Session.SendToolResultAsync("del_1_c1", Weather(), cancellationToken: stop.Token);
        await stop.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => sending);
        kit.Transport.PublishGate.SetResult();

        await kit.Transport.WaitForSentAsync(2);
        Assert.Equal("response.create", kit.Transport.Sent[1].Json["type"]!.GetValue<string>());
    }

    [Fact]
    public async Task ACallAnsweredAgainAfterAFailedSendIsRememberedForAFullWindow()
    {
        await using var kit = await SessionTestKit.CreateStartedAsync();
        kit.Transport.ReceiveEvent(Created("resp_0"));
        kit.Transport.ReceiveEvent(FunctionCall("del_0_c", "get_weather", "{}"));
        await kit.ReceiveAndWaitAsync(Completed("resp_0"), "resp_0:completed");
        kit.Transport.PublishFailure = new IOException("link down");
        await Assert.ThrowsAsync<IOException>(() => kit.Session.SendToolResultAsync("del_0_c", Weather()));
        kit.Transport.PublishFailure = null;

        kit.Transport.ReceiveEvent(Created("resp_1"));
        kit.Transport.ReceiveEvent(FunctionCall("del_0_c", "get_weather", "{}"));
        await kit.ReceiveAndWaitAsync(Completed("resp_1"), "resp_1:completed");
        await kit.Session.SendToolResultAsync("del_0_c", Weather());

        for (var i = 2; i <= 1_024; i++)
        {
            kit.Transport.ReceiveEvent(Created($"resp_{i}"));
            kit.Transport.ReceiveEvent(FunctionCall($"del_{i}_c", "get_weather", "{}"));
            await kit.ReceiveAndWaitAsync(Completed($"resp_{i}"), $"resp_{i}:completed");
            await kit.Session.SendToolResultAsync($"del_{i}_c", Weather());
        }

        await Assert.ThrowsAsync<InvalidOperationException>(() => kit.Session.SendToolResultAsync("del_0_c", Weather()));
    }
}
