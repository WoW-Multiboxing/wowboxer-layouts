using WoWBoxer.Layouts.Win32;

namespace WoWBoxer.Layouts.Win32.Tests;

/// <summary>#help 2026-12-15 (Twiks): "it spins and nothing opens" – a second start must never end in nothing.</summary>
public class SingleInstanceTests
{
    private static readonly TimeSpan Short = TimeSpan.FromMilliseconds(300);
    private static string NewName() => "WoWBoxer.Test." + Guid.NewGuid().ToString("N");

    /// <summary>Runs a "process" on its own thread: the lock belongs to the thread that made it, as in the app.</summary>
    private static Thread FirstCopy(string name, bool answers, ManualResetEventSlim ready, ManualResetEventSlim quit, Action? called = null)
    {
        var t = new Thread(() =>
        {
            using var first = new SingleInstance(name);
            Assert.Equal(SingleInstance.Outcome.First, first.Result);
            if (answers) first.Listen(() => { called?.Invoke(); first.Answer(); });
            ready.Set();
            quit.Wait();
        });
        t.Start();
        ready.Wait();
        return t;
    }

    [Fact]
    public void A_second_start_hands_over_its_arguments_and_gets_an_answer()
    {
        var name = NewName();
        using var ready = new ManualResetEventSlim();
        using var quit = new ManualResetEventSlim();
        var handed = false;
        var seen = false;
        var t = FirstCopy(name, answers: true, ready, quit, () => seen = handed);
        for (var i = 0; i < 2; i++)   // every time, not only once
        {
            handed = seen = false;
            using var second = new SingleInstance(name, () => handed = true, TimeSpan.FromSeconds(5));
            Assert.Equal(SingleInstance.Outcome.Answered, second.Result);
            Assert.True(seen);        // the arguments were there before the first copy was woken
        }
        quit.Set();
        t.Join();
    }

    [Fact]
    public void A_running_copy_that_hangs_is_noticed()
    {
        var name = NewName();
        using var ready = new ManualResetEventSlim();
        using var quit = new ManualResetEventSlim();
        var t = FirstCopy(name, answers: false, ready, quit);
        using (var second = new SingleInstance(name, answerTime: Short)) Assert.Equal(SingleInstance.Outcome.NoAnswer, second.Result);
        quit.Set();
        t.Join();
    }

    [Fact]
    public void A_start_while_the_old_copy_is_closing_takes_over()
    {
        var name = NewName();
        using var ready = new ManualResetEventSlim();
        using var quit = new ManualResetEventSlim();
        var t = FirstCopy(name, answers: false, ready, quit);
        using var second = new SingleInstance(name, quit.Set, TimeSpan.FromSeconds(10));
        Assert.Equal(SingleInstance.Outcome.First, second.Result);
        t.Join();
    }
}
