using System.Text;
using System.Text.Json.Nodes;
using NuanceLabs.Net.Realtime;
using NuanceLabs.Net.Realtime.Transport;

namespace NuanceLabs.Net.Tests.Realtime;

internal sealed record SentMessage(string Topic, string Text, bool AsTextStream)
{
    public JsonObject Json => (JsonObject)JsonNode.Parse(Text)!;
}

internal sealed class FakeRoomTransport : IRoomTransport
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    private readonly Lock _gate = new();
    private readonly List<SentMessage> _sent = [];
    private readonly List<(int Count, TaskCompletionSource Signal)> _waiters = [];

    private readonly List<RoomDataReceivedEventArgs> _held = [];
    private EventHandler<RoomDataReceivedEventArgs>? _dataReceived;

    public event EventHandler<RoomDataReceivedEventArgs>? DataReceived
    {
        add
        {
            _dataReceived += value;
            var held = _held.ToList();
            _held.Clear();
            foreach (var args in held)
            {
                value?.Invoke(this, args);
            }
        }

        remove => _dataReceived -= value;
    }

    public event EventHandler<RoomDisconnectedEventArgs>? Disconnected;

    public bool HasSubscribers => _dataReceived is not null || Disconnected is not null;

    public int DisconnectCalls { get; private set; }

    public int DisposeCalls { get; private set; }

    public Exception? PublishFailure { get; set; }

    /// <summary>When set, publishes wait for it before they are recorded.</summary>
    public TaskCompletionSource? PublishGate { get; set; }

    public Exception? DisconnectFailure { get; set; }

    public IReadOnlyList<SentMessage> Sent
    {
        get
        {
            lock (_gate)
            {
                return [.. _sent];
            }
        }
    }

    public async Task PublishDataAsync(string topic, ReadOnlyMemory<byte> payload, CancellationToken cancellationToken = default)
    {
        if (PublishFailure is not null)
        {
            throw PublishFailure;
        }

        var text = Encoding.UTF8.GetString(payload.Span);
        if (PublishGate is { } gate)
        {
            await gate.Task.WaitAsync(Timeout, cancellationToken);
        }

        Record(new SentMessage(topic, text, AsTextStream: false));
    }

    public Task SendTextStreamAsync(string topic, string text, CancellationToken cancellationToken = default)
    {
        Record(new SentMessage(topic, text, AsTextStream: true));
        return Task.CompletedTask;
    }

    public Task DisconnectAsync(CancellationToken cancellationToken = default)
    {
        DisconnectCalls++;
        return DisconnectFailure is null ? Task.CompletedTask : Task.FromException(DisconnectFailure);
    }

    public ValueTask DisposeAsync()
    {
        DisposeCalls++;
        return ValueTask.CompletedTask;
    }

    public void Receive(string topic, string json)
    {
        var args = new RoomDataReceivedEventArgs(topic, Encoding.UTF8.GetBytes(json), null);
        if (_dataReceived is null)
        {
            _held.Add(args);
            return;
        }

        _dataReceived.Invoke(this, args);
    }

    public void ReceiveEvent(string json) => Receive(NuanceLiveTopics.Events, json);

    public void RaiseDisconnected(string? reason = null) =>
        Disconnected?.Invoke(this, new RoomDisconnectedEventArgs(reason));

    public async Task<IReadOnlyList<SentMessage>> WaitForSentAsync(int count)
    {
        TaskCompletionSource signal;
        lock (_gate)
        {
            if (_sent.Count >= count)
            {
                return [.. _sent];
            }

            signal = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            _waiters.Add((count, signal));
        }

        await signal.Task.WaitAsync(Timeout);
        return Sent;
    }

    private void Record(SentMessage message)
    {
        lock (_gate)
        {
            _sent.Add(message);
            foreach (var waiter in _waiters.Where(w => _sent.Count >= w.Count).ToList())
            {
                waiter.Signal.TrySetResult();
                _waiters.Remove(waiter);
            }
        }
    }
}

internal sealed class SteppingTimeProvider(params DateTimeOffset[] times) : TimeProvider
{
    private int _next;

    public override DateTimeOffset GetUtcNow() => times[Math.Min(Interlocked.Increment(ref _next) - 1, times.Length - 1)];
}

internal static class TestTimeouts
{
    public static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
}
