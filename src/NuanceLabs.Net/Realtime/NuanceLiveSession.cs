using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Channels;
using NuanceLabs.Net.Realtime.Transport;
using NuanceLabs.Net.Serialization;
using NuanceLabs.Net.Tools;

namespace NuanceLabs.Net.Realtime;

/// <summary>
/// The Nuance Live event protocol over a joined room: answers clock pings, joins <c>message.part</c> series, raises
/// each event, tracks tool requests, and sends events.
/// </summary>
/// <remarks>
/// The session does not own the transport: disposing the session stops it and unsubscribes, but leaves the room
/// connected.
/// </remarks>
public sealed class NuanceLiveSession : IAsyncDisposable
{
    private const int MaxInstructionLength = 2_000;
    private const int MaxTypedLength = 24_000;
    private const int MaxHoldSeconds = 3_600;
    private const int MaxHoldReasonLength = 200;
    private const string ToolFailedMessage = "That tool failed.";

    private readonly IRoomTransport _transport;
    private readonly TimeProvider _time;
    private readonly int _maxPacketBytes;
    private readonly Channel<byte[]?> _inbound = Channel.CreateUnbounded<byte[]?>(new UnboundedChannelOptions { SingleReader = true });
    private readonly MessagePartAssembler _assembler = new();
    private readonly SemaphoreSlim _sendGate = new(1, 1);
    private readonly CancellationTokenSource _lifetime = new();
    private readonly CancellationToken _stopping;
    private const int MaxRememberedCallIds = 1_024;

    private readonly Lock _toolGate = new();
    private readonly Dictionary<string, ToolRound> _openRounds = new(StringComparer.Ordinal);
    private readonly HashSet<string> _finishedCallIds = new(StringComparer.Ordinal);
    private readonly Queue<string> _finishedOrder = new();
    private readonly Dictionary<string, PendingCall> _calls = new(StringComparer.Ordinal);
    private readonly TaskCompletionSource<SessionStartedEvent> _started = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource<SessionClosedEvent?> _closed = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly Lock _lifecycleGate = new();
    private Task? _pump;
    private volatile bool _isStarted;
    private int _disposed;

    /// <summary>
    /// Subscribes to <paramref name="transport"/> and, unless <see cref="NuanceLiveSessionOptions.AutoStart"/> is
    /// <see langword="false"/>, starts raising its events at once.
    /// </summary>
    public NuanceLiveSession(IRoomTransport transport, NuanceLiveSessionOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(transport);
        options ??= new NuanceLiveSessionOptions();
        if (options.TimeProvider is null)
        {
            throw new ArgumentException("The time provider is null.", nameof(options));
        }

        if (options.MaxPacketBytes <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(options), options.MaxPacketBytes, "The packet size must be positive.");
        }

        _transport = transport;
        _time = options.TimeProvider;
        _maxPacketBytes = options.MaxPacketBytes;
        _stopping = _lifetime.Token;
        _transport.DataReceived += OnDataReceived;
        _transport.Disconnected += OnDisconnected;
        if (options.AutoStart)
        {
            Start();
        }
    }

    /// <summary>
    /// Raised for every whole event on <see cref="NuanceLiveTopics.Events"/>, in arrival order, one at a time.
    /// </summary>
    public event EventHandler<LiveEvent>? EventReceived;

    /// <summary>
    /// Raised for each tool call as soon as it arrives. Answer every call with <see cref="SendToolResultAsync"/>,
    /// or set <see cref="ToolHandler"/>.
    /// </summary>
    public event EventHandler<ToolCall>? ToolCallReceived;

    /// <summary>
    /// Raised when a tool request fails on Nuance's side: a nested <c>response.failed</c>. The round's results are dropped.
    /// </summary>
    public event EventHandler<ResponseEvent>? ToolRequestFailed;

    /// <summary>
    /// Raised for failures with no caller to throw to: clock-ping replies, automatic sends, and handlers.
    /// May be raised from any thread.
    /// </summary>
    public event EventHandler<Exception>? BackgroundError;

    /// <summary>
    /// When set, runs each tool call and sends its result. A handler that throws sends
    /// <c>ToolOutput.Error("That tool failed.")</c> instead.
    /// </summary>
    public Func<ToolCall, CancellationToken, Task<ToolOutput>>? ToolHandler { get; set; }

    /// <summary>
    /// Completes when <c>session.started</c> arrives. Canceled when the conversation ends first or the session is disposed.
    /// </summary>
    public Task<SessionStartedEvent> Started => _started.Task;

    /// <summary>
    /// Completes with <c>session.closed</c>, or with <see langword="null"/> when the room disconnects without one
    /// or the session is disposed.
    /// </summary>
    public Task<SessionClosedEvent?> Closed => _closed.Task;

    /// <summary>Whether <c>session.started</c> has arrived. Nothing can be sent before it.</summary>
    public bool IsStarted => _isStarted;

    /// <summary>
    /// Starts raising events, beginning with any held since the session was created. Later calls do nothing.
    /// </summary>
    /// <exception cref="ObjectDisposedException">The session is disposed.</exception>
    public void Start()
    {
        lock (_lifecycleGate)
        {
            ObjectDisposedException.ThrowIf(_disposed != 0, this);
            _pump ??= Task.Run(PumpAsync);
        }
    }

    /// <summary>
    /// Sends one event: as a packet, or as a text stream when its UTF-8 JSON is larger than
    /// <see cref="NuanceLiveSessionOptions.MaxPacketBytes"/>.
    /// </summary>
    public Task SendAsync(JsonObject message, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(message);
        EnsureStarted();
        return SendInOrderAsync([message], cancellationToken);
    }

    /// <summary>
    /// Asks the persona to speak now: <c>response.create</c>, with <paramref name="instructions"/> for this reply.
    /// </summary>
    public Task CreateResponseAsync(string? instructions = null, CancellationToken cancellationToken = default)
    {
        EnsureMaxLength(instructions, MaxInstructionLength, nameof(instructions));
        EnsureStarted();

        var message = new JsonObject { ["type"] = "response.create" };
        if (instructions is not null)
        {
            message["response"] = new JsonObject { ["instructions"] = instructions };
        }

        return SendInOrderAsync([message], cancellationToken);
    }

    /// <summary>
    /// Gives the persona a line without asking it to answer: <c>session.thinking.append</c>,
    /// <c>session.instructions.append</c> or <c>session.commentary.append</c>.
    /// </summary>
    public Task AppendAsync(
        AppendKind kind,
        string content,
        string? delegationId = null,
        WhileSpeaking? whileSpeaking = null,
        CancellationToken cancellationToken = default)
    {
        var type = kind switch
        {
            AppendKind.Thinking => "session.thinking.append",
            AppendKind.Instructions => "session.instructions.append",
            AppendKind.Commentary => "session.commentary.append",
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown append kind."),
        };
        var whileSpeakingValue = whileSpeaking switch
        {
            null => null,
            WhileSpeaking.Finish => "finish",
            WhileSpeaking.Revise => "revise",
            _ => throw new ArgumentOutOfRangeException(nameof(whileSpeaking), whileSpeaking, "Unknown while-speaking value."),
        };
        ArgumentNullException.ThrowIfNull(content);
        EnsureMaxLength(content, MaxInstructionLength, nameof(content));
        EnsureStarted();

        var message = new JsonObject
        {
            ["type"] = type,
            ["delegation_id"] = delegationId,
            ["content"] = content,
        };
        if (whileSpeakingValue is not null)
        {
            message["while_speaking"] = whileSpeakingValue;
        }

        return SendInOrderAsync([message], cancellationToken);
    }

    /// <summary>
    /// Passes on words the user typed, and asks the persona to answer them. Needs tools on (<c>responses</c>).
    /// </summary>
    public Task SendUserMessageAsync(string text, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(text);
        EnsureMaxLength(text, MaxTypedLength, nameof(text));
        EnsureStarted();

        var item = new JsonObject
        {
            ["type"] = "response.item.create",
            ["item"] = new JsonObject { ["type"] = "message", ["role"] = "user", ["content"] = text },
        };
        return SendInOrderAsync([item, new JsonObject { ["type"] = "response.create" }], cancellationToken);
    }

    /// <summary>Stops the persona's reply at once: <c>session.output_audio.interrupt</c>.</summary>
    public Task InterruptAsync(CancellationToken cancellationToken = default) =>
        SendTypeAsync("session.output_audio.interrupt", cancellationToken);

    /// <summary>
    /// Keeps the persona from speaking up on its own: <c>session.floor.hold</c>.
    /// </summary>
    /// <param name="seconds">How long the hold lasts at most, 1 to 3,600.</param>
    /// <param name="reason">Why the persona waits, up to 200 characters.</param>
    /// <param name="endsOnSpeech">Whether the user speaking ends the hold.</param>
    /// <param name="cancellationToken">Cancels the send.</param>
    public Task HoldFloorAsync(
        int? seconds = null,
        string? reason = null,
        bool? endsOnSpeech = null,
        CancellationToken cancellationToken = default)
    {
        if (seconds is < 1 or > MaxHoldSeconds)
        {
            throw new ArgumentOutOfRangeException(nameof(seconds), seconds, $"A hold lasts 1 to {MaxHoldSeconds} seconds.");
        }

        EnsureMaxLength(reason, MaxHoldReasonLength, nameof(reason));
        EnsureStarted();

        var message = new JsonObject { ["type"] = "session.floor.hold" };
        if (seconds is not null)
        {
            message["seconds"] = seconds.Value;
        }

        if (reason is not null)
        {
            message["reason"] = reason;
        }

        if (endsOnSpeech is not null)
        {
            message["ends_on_speech"] = endsOnSpeech.Value;
        }

        return SendInOrderAsync([message], cancellationToken);
    }

    /// <summary>Ends a floor hold: <c>session.floor.release</c>.</summary>
    public Task ReleaseFloorAsync(CancellationToken cancellationToken = default) =>
        SendTypeAsync("session.floor.release", cancellationToken);

    /// <summary>Makes the persona hear the microphone as silence: <c>session.input_audio.mute</c>.</summary>
    public Task MuteUserAsync(CancellationToken cancellationToken = default) =>
        SendTypeAsync("session.input_audio.mute", cancellationToken);

    /// <summary>Lets the persona hear the microphone again: <c>session.input_audio.unmute</c>.</summary>
    public Task UnmuteUserAsync(CancellationToken cancellationToken = default) =>
        SendTypeAsync("session.input_audio.unmute", cancellationToken);

    /// <summary>
    /// Replaces the tools the persona may call: <c>session.update</c>. Pass every tool that can run now, each exactly as
    /// the session token listed it.
    /// </summary>
    /// <exception cref="ArgumentException">The update does not fit in one packet.</exception>
    public Task SetToolsAsync(IEnumerable<NuanceTool> tools, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(tools);

        var list = new JsonArray();
        foreach (var tool in tools)
        {
            if (tool is null)
            {
                throw new ArgumentException("A tool is null.", nameof(tools));
            }

            list.Add(JsonSerializer.SerializeToNode(tool, NuanceJson.Options));
        }

        var message = new JsonObject
        {
            ["type"] = "session.update",
            ["session"] = new JsonObject
            {
                ["delegation"] = new JsonObject
                {
                    ["type"] = "responses",
                    ["responses"] = new JsonObject { ["tools"] = list },
                },
            },
        };
        var size = Encoding.UTF8.GetByteCount(LiveJson.Serialize(message));
        if (size > _maxPacketBytes)
        {
            throw new ArgumentException(
                $"A session.update must fit in one packet of {_maxPacketBytes} bytes; this one is {size}.",
                nameof(tools));
        }

        EnsureStarted();
        return SendInOrderAsync([message], cancellationToken);
    }

    /// <summary>
    /// Answers a tool call. A round's results go out together once the round is complete and each of its calls has a
    /// result; the call that completes the round sends them before its task completes.
    /// </summary>
    /// <param name="callId">The call's <see cref="ToolCall.CallId"/>.</param>
    /// <param name="output">The result.</param>
    /// <param name="reply">Whether the persona speaks about the result.</param>
    /// <param name="cancellationToken">
    /// Stops waiting for the send. A recorded result is not withdrawn, and a complete round's results are still sent
    /// unless the session is disposed.
    /// </param>
    /// <exception cref="ArgumentException">
    /// The call is unknown (including one whose round or result send failed, or one answered more than 1,024 calls ago),
    /// or the output is over 24,000 characters or has more than 4 images.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// The call already has a result, its round was already sent, or the session has not started.
    /// </exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> stopped the wait.</exception>
    /// <remarks>
    /// When sending the round's results fails, <see cref="BackgroundError"/> is raised and the exception is rethrown.
    /// A round whose send failed is not sent again; its calls are forgotten, so a call the service sends again is raised
    /// again. When the send failed part way, some results may already have been delivered, so a handler raised again
    /// for the same call should be safe to repeat. A call sent again while the failing send is still in progress is
    /// ignored.
    /// </remarks>
    public Task SendToolResultAsync(
        string callId,
        ToolOutput output,
        bool reply = true,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(callId);
        ArgumentNullException.ThrowIfNull(output);
        output.EnsureWithinLimits(nameof(output));
        EnsureStarted();

        if (!TryRecordResult(callId, output, reply, out var batch))
        {
            bool finished;
            lock (_toolGate)
            {
                finished = _finishedCallIds.Contains(callId);
            }

            throw finished
                ? new InvalidOperationException($"The tool call '{callId}' was already answered.")
                : new ArgumentException($"No tool call has the id '{callId}'.", nameof(callId));
        }

        if (batch is null)
        {
            return Task.CompletedTask;
        }

        var send = SendTakenResultsAsync(batch);
        _ = send.ContinueWith(
            static task => _ = task.Exception,
            CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
        return send.WaitAsync(cancellationToken);
    }

    /// <summary>
    /// Hangs up: <c>session.close</c>. Before <c>session.started</c> it sends nothing.
    /// </summary>
    public Task CloseAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed != 0, this);
        return _isStarted ? SendTypeAsync("session.close", cancellationToken) : Task.CompletedTask;
    }

    /// <summary>
    /// Stops following the transport and unsubscribes from it. The transport stays connected.
    /// </summary>
    public async ValueTask DisposeAsync()
    {
        Task? pump;
        lock (_lifecycleGate)
        {
            if (_disposed != 0)
            {
                return;
            }

            _disposed = 1;
            pump = _pump;
        }

        _transport.DataReceived -= OnDataReceived;
        _transport.Disconnected -= OnDisconnected;
        _inbound.Writer.TryComplete();
        await _lifetime.CancelAsync().ConfigureAwait(false);
        if (pump is not null)
        {
            await pump.ConfigureAwait(false);
        }

        _started.TrySetCanceled();
        _closed.TrySetResult(null);
    }

    private void OnDataReceived(object? sender, RoomDataReceivedEventArgs e)
    {
        if (e.Topic == NuanceLiveTopics.ClockSync)
        {
            AnswerClockPing(e.Payload);
        }
        else if (e.Topic == NuanceLiveTopics.Events)
        {
            _inbound.Writer.TryWrite(e.Payload.ToArray());
        }
    }

    private void OnDisconnected(object? sender, RoomDisconnectedEventArgs e)
    {
        _inbound.Writer.TryWrite(null);
        _inbound.Writer.TryComplete();
    }

    private void AnswerClockPing(ReadOnlyMemory<byte> payload)
    {
        try
        {
            var arrivedAt = _time.GetUtcNow();
            if (JsonNode.Parse(payload.Span) is not JsonObject ping)
            {
                return;
            }

            var pong = ClockSyncResponder.CreatePong(ping, arrivedAt, _time);
            if (pong is null)
            {
                return;
            }

            var bytes = Encoding.UTF8.GetBytes(LiveJson.Serialize(pong));
            _ = ObserveAsync(_transport.PublishDataAsync(NuanceLiveTopics.ClockSync, bytes, CancellationToken.None));
        }
        catch (Exception ex)
        {
            ReportBackgroundError(ex);
        }
    }

    private async Task PumpAsync()
    {
        try
        {
            await foreach (var payload in _inbound.Reader.ReadAllAsync(_stopping).ConfigureAwait(false))
            {
                if (payload is null)
                {
                    _started.TrySetCanceled();
                    _closed.TrySetResult(null);
                    continue;
                }

                try
                {
                    HandlePacket(payload);
                }
                catch (Exception ex)
                {
                    ReportBackgroundError(ex);
                }
            }
        }
        catch (OperationCanceledException) when (_stopping.IsCancellationRequested)
        {
        }
    }

    private void HandlePacket(byte[] payload)
    {
        if (JsonNode.Parse(payload) is not JsonObject message)
        {
            return;
        }

        var whole = _assembler.Accept(message);
        if (whole is null)
        {
            return;
        }

        var liveEvent = LiveEvent.Parse(whole);
        switch (liveEvent)
        {
            case SessionStartedEvent started:
                _isStarted = true;
                _started.TrySetResult(started);
                break;
            case SessionClosedEvent closed:
                _started.TrySetCanceled();
                _closed.TrySetResult(closed);
                break;
        }

        var response = liveEvent as ResponseEvent;
        var toolUpdate = response is null ? default : TrackToolRequest(response);
        Notify(EventReceived, liveEvent);
        if (toolUpdate.Call is not null)
        {
            Notify(ToolCallReceived, toolUpdate.Call);
            var handler = ToolHandler;
            if (handler is not null)
            {
                var call = toolUpdate.Call;
                _ = Task.Run(() => RunToolHandlerAsync(handler, call));
            }
        }

        if (toolUpdate.Failed)
        {
            Notify(ToolRequestFailed, response!);
        }

        if (toolUpdate.ReadyResults is not null)
        {
            _ = SendReadyResultsAsync(toolUpdate.ReadyResults);
        }
    }

    private ToolUpdate TrackToolRequest(ResponseEvent response)
    {
        var delegationId = response.DelegationId;
        if (delegationId is null)
        {
            return default;
        }

        lock (_toolGate)
        {
            switch (response.EventType)
            {
                case "response.created":
                    _openRounds[delegationId] = new ToolRound(delegationId);
                    return default;
                case "response.output_item.done":
                    return new ToolUpdate(TrackToolCall(ToolCall.FromItem(response.Event["item"] as JsonObject, delegationId)), false, null);
                case "response.completed":
                    if (!_openRounds.TryGetValue(delegationId, out var round))
                    {
                        return default;
                    }

                    round.Completed = true;
                    return new ToolUpdate(null, false, TakeReadyResults(round));
                case "response.failed":
                    if (_openRounds.Remove(delegationId, out var failed))
                    {
                        failed.Dropped = true;
                        ForgetCalls(failed, remember: false);
                    }

                    return new ToolUpdate(null, true, null);
                default:
                    return default;
            }
        }
    }

    private ToolCall? TrackToolCall(ToolCall? call)
    {
        if (call is null || _calls.ContainsKey(call.CallId) || _finishedCallIds.Contains(call.CallId))
        {
            return null;
        }

        if (!_openRounds.TryGetValue(call.DelegationId, out var round))
        {
            round = new ToolRound(call.DelegationId);
            _openRounds[call.DelegationId] = round;
        }

        var pending = new PendingCall(call, round);
        round.Calls.Add(pending);
        _calls[call.CallId] = pending;
        return call;
    }

    private async Task RunToolHandlerAsync(Func<ToolCall, CancellationToken, Task<ToolOutput>> handler, ToolCall call)
    {
        var stopping = _stopping;
        ToolOutput output;
        try
        {
            output = await handler(call, stopping).ConfigureAwait(false)
                ?? throw new InvalidOperationException($"The tool handler returned no output for '{call.Name}'.");
            output.EnsureWithinLimits(nameof(output));
        }
        catch (Exception ex)
        {
            if (stopping.IsCancellationRequested)
            {
                return;
            }

            ReportBackgroundError(ex);
            output = ToolOutput.Error(ToolFailedMessage);
        }

        if (stopping.IsCancellationRequested)
        {
            return;
        }

        List<JsonObject>? batch;
        try
        {
            if (!TryRecordResult(call.CallId, output, reply: true, out batch))
            {
                return;
            }
        }
        catch (InvalidOperationException ex)
        {
            ReportBackgroundError(ex);
            return;
        }

        if (batch is not null)
        {
            await SendReadyResultsAsync(batch).ConfigureAwait(false);
        }
    }

    private bool TryRecordResult(string callId, ToolOutput output, bool reply, out List<JsonObject>? batch)
    {
        lock (_toolGate)
        {
            if (!_calls.TryGetValue(callId, out var pending))
            {
                batch = null;
                return false;
            }

            if (pending.Output is not null)
            {
                throw new InvalidOperationException($"The tool call '{callId}' already has a result.");
            }

            pending.Output = output;
            pending.Reply = reply;
            batch = TakeReadyResults(pending.Round);
            return true;
        }
    }

    private async Task SendTakenResultsAsync(List<JsonObject> batch)
    {
        try
        {
            await SendInOrderAsync(batch, _stopping).ConfigureAwait(false);
        }
        catch (Exception ex) when (!_stopping.IsCancellationRequested)
        {
            ForgetUnsentCalls(batch);
            ReportBackgroundError(ex);
            throw;
        }
    }

    private void ForgetUnsentCalls(List<JsonObject> batch)
    {
        lock (_toolGate)
        {
            var forgotten = batch
                .Select(message => message["item"]?["call_id"]?.GetValue<string>())
                .OfType<string>()
                .Where(_finishedCallIds.Remove)
                .ToHashSet(StringComparer.Ordinal);
            if (forgotten.Count == 0)
            {
                return;
            }

            var kept = _finishedOrder.Where(id => !forgotten.Contains(id)).ToList();
            _finishedOrder.Clear();
            foreach (var id in kept)
            {
                _finishedOrder.Enqueue(id);
            }
        }
    }

    private async Task SendReadyResultsAsync(List<JsonObject> batch)
    {
        try
        {
            await SendTakenResultsAsync(batch).ConfigureAwait(false);
        }
        catch (Exception)
        {
            // Already raised as BackgroundError, or the session is being disposed.
        }
    }

    private void ForgetCalls(ToolRound round, bool remember)
    {
        foreach (var pending in round.Calls)
        {
            _calls.Remove(pending.Call.CallId);
            if (remember && _finishedCallIds.Add(pending.Call.CallId))
            {
                _finishedOrder.Enqueue(pending.Call.CallId);
                if (_finishedOrder.Count > MaxRememberedCallIds)
                {
                    _finishedCallIds.Remove(_finishedOrder.Dequeue());
                }
            }
        }
    }

    private List<JsonObject>? TakeReadyResults(ToolRound round)
    {
        if (!round.Completed || round.Sent || round.Dropped || round.Calls.Count == 0
            || round.Calls.Exists(pending => pending.Output is null))
        {
            return null;
        }

        round.Sent = true;
        ForgetCalls(round, remember: true);
        if (_openRounds.TryGetValue(round.DelegationId, out var open) && ReferenceEquals(open, round))
        {
            _openRounds.Remove(round.DelegationId);
        }

        var batch = new List<JsonObject>(round.Calls.Count + 1);
        foreach (var pending in round.Calls)
        {
            var item = new JsonObject
            {
                ["type"] = "function_call_output",
                ["call_id"] = pending.Call.CallId,
                ["output"] = pending.Output!.ToWire(),
            };
            if (!pending.Reply)
            {
                item["reply"] = false;
            }

            batch.Add(new JsonObject { ["type"] = "response.item.create", ["item"] = item });
        }

        batch.Add(new JsonObject { ["type"] = "response.create" });
        return batch;
    }

    private Task SendTypeAsync(string type, CancellationToken cancellationToken)
    {
        EnsureStarted();
        return SendInOrderAsync([new JsonObject { ["type"] = type }], cancellationToken);
    }

    private async Task SendInOrderAsync(IReadOnlyList<JsonObject> messages, CancellationToken cancellationToken)
    {
        await _sendGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            foreach (var message in messages)
            {
                var text = LiveJson.Serialize(message);
                var bytes = Encoding.UTF8.GetBytes(text);
                if (bytes.Length > _maxPacketBytes)
                {
                    await _transport.SendTextStreamAsync(NuanceLiveTopics.Events, text, cancellationToken).ConfigureAwait(false);
                }
                else
                {
                    await _transport.PublishDataAsync(NuanceLiveTopics.Events, bytes, cancellationToken).ConfigureAwait(false);
                }
            }
        }
        finally
        {
            _sendGate.Release();
        }
    }

    private void EnsureStarted()
    {
        ObjectDisposedException.ThrowIf(_disposed != 0, this);
        if (!_isStarted)
        {
            throw new InvalidOperationException("Nothing can be sent before session.started arrives.");
        }
    }

    private static void EnsureMaxLength(string? value, int maxLength, string paramName)
    {
        if (value is not null && value.Length > maxLength)
        {
            throw new ArgumentException($"Limited to {maxLength} characters; this has {value.Length}.", paramName);
        }
    }

    private async Task ObserveAsync(Task task)
    {
        try
        {
            await task.ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            if (!_stopping.IsCancellationRequested)
            {
                ReportBackgroundError(ex);
            }
        }
    }

    private void Notify<T>(EventHandler<T>? handler, T args)
    {
        if (handler is null)
        {
            return;
        }

        try
        {
            handler(this, args);
        }
        catch (Exception ex)
        {
            ReportBackgroundError(ex);
        }
    }

    private void ReportBackgroundError(Exception exception)
    {
        try
        {
            BackgroundError?.Invoke(this, exception);
        }
        catch (Exception)
        {
            // A throwing error handler must not stop the event pump or a transport callback.
        }
    }

    private readonly record struct ToolUpdate(ToolCall? Call, bool Failed, List<JsonObject>? ReadyResults);

    private sealed class ToolRound(string delegationId)
    {
        public string DelegationId { get; } = delegationId;

        public List<PendingCall> Calls { get; } = [];

        public bool Completed { get; set; }

        public bool Sent { get; set; }

        public bool Dropped { get; set; }
    }

    private sealed class PendingCall(ToolCall call, ToolRound round)
    {
        public ToolCall Call { get; } = call;

        public ToolRound Round { get; } = round;

        public ToolOutput? Output { get; set; }

        public bool Reply { get; set; } = true;
    }
}
