using System.Security.AccessControl;
using System.Security.Principal;

namespace WoWBoxer.Layouts.Win32;

/// <summary>
/// One WoWBoxer at a time. A second start hands its arguments to the first and waits until that one has answered, so a
/// start never ends in nothing (#help 2026-12-15, Twiks: "it spins and nothing opens, also as admin"): WoWBoxer hidden in
/// the tray comes to the front, and one that cannot be reached or does not answer is said in plain words. The lock may be
/// opened by the same Windows user whether either copy runs as administrator or not – with Windows' default rights a
/// normal start next to an administrator copy failed without a word. A first copy that is just closing is waited for, and
/// the new one takes over.
/// </summary>
public sealed class SingleInstance : IDisposable
{
    public enum Outcome { First, Answered, NoAnswer, NoAccess }

    /// <summary>How long a second start waits for the running copy (it may still be starting).</summary>
    public static readonly TimeSpan AnswerTime = TimeSpan.FromSeconds(10);

    private readonly Mutex? _mutex;
    private readonly EventWaitHandle? _show, _answer;

    public Outcome Result { get; }

    /// <param name="name">The instance name (each flavour has its own).</param>
    /// <param name="handOver">A second start: leaves its arguments for the running copy before it is woken.</param>
    /// <param name="answerTime">How long a second start waits (tests: short).</param>
    public SingleInstance(string name, Action? handOver = null, TimeSpan? answerTime = null)
    {
        try
        {
            var user = WindowsIdentity.GetCurrent().User!;
            var mutexRights = new MutexSecurity();
            mutexRights.AddAccessRule(new MutexAccessRule(user, MutexRights.FullControl, AccessControlType.Allow));
            var eventRights = new EventWaitHandleSecurity();
            eventRights.AddAccessRule(new EventWaitHandleAccessRule(user, EventWaitHandleRights.FullControl, AccessControlType.Allow));

            _mutex = MutexAcl.Create(true, name, out var first, mutexRights);
            _show = EventWaitHandleAcl.Create(false, EventResetMode.AutoReset, name + ".Show", out _, eventRights);
            _answer = EventWaitHandleAcl.Create(false, EventResetMode.AutoReset, name + ".Answer", out _, eventRights);
            if (first)
            {
                Result = Outcome.First;
                return;
            }
            handOver?.Invoke();
            _answer.Reset();   // an answer nobody waited for
            _show.Set();
            Result = Wait(answerTime ?? AnswerTime);
            if (Result == Outcome.First) _show.Reset();   // our own call, which nobody took
        }
        catch (Exception e) when (e is UnauthorizedAccessException or WaitHandleCannotBeOpenedException or IOException)
        {
            Result = Outcome.NoAccess;   // a running copy from before this version, started as administrator
        }
    }

    /// <summary>Answered, or – when the running copy ends meanwhile and lets go of the lock – we are the first now.</summary>
    private Outcome Wait(TimeSpan time)
    {
        try
        {
            return WaitHandle.WaitAny([_answer!, _mutex!], time) switch { 0 => Outcome.Answered, 1 => Outcome.First, _ => Outcome.NoAnswer };
        }
        catch (AbandonedMutexException)
        {
            return Outcome.First;   // it ended without letting go: Windows gives the lock to us
        }
    }

    /// <summary>The first copy: <paramref name="onStart"/> runs (on a background thread) for every later start.</summary>
    public void Listen(Action onStart) =>
        new Thread(() =>
        {
            try
            {
                while (_show!.WaitOne()) onStart();
            }
            catch (ObjectDisposedException)
            {
                // the app is closing
            }
        }) { IsBackground = true, Name = "single-instance" }.Start();

    /// <summary>The first copy: "done" – the second start may go.</summary>
    public void Answer() => _answer?.Set();

    public void Dispose()
    {
        _show?.Dispose();
        _answer?.Dispose();
        _mutex?.Dispose();
    }
}
