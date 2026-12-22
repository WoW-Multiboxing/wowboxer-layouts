using WoWBoxer.Layouts.Core;

namespace WoWBoxer.Layouts.Win32;

/// <summary>
/// Notes four times a second how many bytes each WoW client has written in all (<see cref="ProcessInfo.WrittenBytes"/>,
/// a Windows counter as in Task Manager; the game is not touched) and keeps the last minute, so that
/// <see cref="ClientAccounts.WriterOf"/> can tell which client saved an account's files.
/// </summary>
public sealed class ClientWriteSampler : IDisposable
{
    private static readonly TimeSpan Step = TimeSpan.FromMilliseconds(250);
    private static readonly TimeSpan Keep = TimeSpan.FromMinutes(1);

    private readonly object _gate = new();
    private readonly Dictionary<ClientKey, List<WriteSample>> _samples = [];
    private readonly Timer _timer;
    private IReadOnlyList<ClientKey> _clients = [];
    private bool _disposed;

    public ClientWriteSampler() => _timer = new Timer(_ => Sample());

    /// <summary>
    /// The clients to measure (none = the timer stops). One that closed keeps its samples for a minute: a save it may
    /// have written must not be put down to another client.
    /// </summary>
    public void Follow(IReadOnlyList<ClientKey> clients)
    {
        lock (_gate)
        {
            if (_disposed || clients.SequenceEqual(_clients)) return;
            _clients = clients;
            _timer.Change(clients.Count == 0 ? Timeout.InfiniteTimeSpan : TimeSpan.Zero, Step);
        }
    }

    /// <summary>A copy of the last minute's samples per client, oldest first.</summary>
    public IReadOnlyDictionary<ClientKey, IReadOnlyList<WriteSample>> Samples()
    {
        lock (_gate) return _samples.ToDictionary(kv => kv.Key, kv => (IReadOnlyList<WriteSample>)kv.Value.ToList());
    }

    private void Sample()
    {
        lock (_gate)
        {
            if (_disposed) return;
            foreach (var client in _clients)
            {
                if (ProcessInfo.WrittenBytes(client.Pid) is not { } written) continue;
                if (!_samples.TryGetValue(client, out var list)) _samples[client] = list = [];
                list.Add(new WriteSample(DateTime.UtcNow, written));
            }
            var old = DateTime.UtcNow - Keep;
            foreach (var (client, list) in _samples.ToList())
            {
                list.RemoveAll(s => s.At < old);
                if (list.Count == 0) _samples.Remove(client);
            }
        }
    }

    public void Dispose()
    {
        lock (_gate) _disposed = true;
        _timer.Dispose();
    }
}
