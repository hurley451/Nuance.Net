namespace NuanceLabs.Net.Tests.Realtime;

internal sealed class Recorder<T>
    where T : class
{
    private readonly Lock _gate = new();
    private readonly List<T> _items = [];
    private readonly List<(Func<T, bool> Match, TaskCompletionSource<T> Signal)> _waiters = [];

    public IReadOnlyList<T> Items
    {
        get
        {
            lock (_gate)
            {
                return [.. _items];
            }
        }
    }

    public void Add(object? sender, T item)
    {
        lock (_gate)
        {
            _items.Add(item);
            foreach (var waiter in _waiters.Where(w => w.Match(item)).ToList())
            {
                waiter.Signal.TrySetResult(item);
                _waiters.Remove(waiter);
            }
        }
    }

    public Task<T> WaitForAsync(Func<T, bool> match)
    {
        lock (_gate)
        {
            var existing = _items.FirstOrDefault(match);
            if (existing is not null)
            {
                return Task.FromResult(existing);
            }

            var signal = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
            _waiters.Add((match, signal));
            return signal.Task.WaitAsync(TestTimeouts.Wait);
        }
    }
}
