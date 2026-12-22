namespace WoWBoxer.Layouts.Core.Tests;

/// <summary>"Hide the Windows taskbar while WoWBoxer runs": the user's own state is saved first and always comes back.</summary>
public class TaskbarHidingTests
{
    private sealed class Bar(bool? hides) : ITaskbar
    {
        public bool? Hides = hides;
        public bool Refuses;
        public int Writes;
        public Action? OnWrite;

        public bool? AutoHides() => Hides;

        public bool SetAutoHide(bool on)
        {
            OnWrite?.Invoke();
            if (Refuses || Hides is null) return false;
            Writes++;
            Hides = on;
            return true;
        }
    }

    private bool? _saved;
    private TaskbarHiding On(Bar bar) => new(bar, () => _saved, v => _saved = v);

    [Fact]
    public void Saves_the_own_state_before_the_change_and_puts_it_back()
    {
        var bar = new Bar(false);
        bool? atWrite = null;
        bar.OnWrite = () => atWrite ??= _saved;
        var h = On(bar);
        Assert.True(h.Hide());
        Assert.True(bar.Hides);
        Assert.False(atWrite);          // saved (as "always shown") before Windows was changed
        Assert.True(h.PutBack());
        Assert.False(bar.Hides);
        Assert.Null(_saved);
    }

    [Fact]
    public void A_taskbar_that_already_hides_is_never_written_and_stays_hidden()
    {
        var bar = new Bar(true);
        var h = On(bar);
        Assert.True(h.Hide());
        Assert.True(_saved);
        Assert.True(h.PutBack());
        Assert.True(bar.Hides);
        Assert.Equal(0, bar.Writes);
    }

    [Fact]
    public void After_a_crash_the_first_saved_state_is_the_one_that_comes_back()
    {
        _saved = false;                 // the run that crashed left the taskbar hidden
        var bar = new Bar(true);
        var h = On(bar);
        Assert.True(h.Hide());
        Assert.False(_saved);
        Assert.True(h.PutBack());
        Assert.False(bar.Hides);
    }

    [Fact]
    public void Nothing_saved_means_nothing_is_touched()
    {
        var bar = new Bar(true);
        Assert.True(On(bar).PutBack());
        Assert.Equal(0, bar.Writes);
    }

    [Fact]
    public void A_refusal_leaves_nothing_to_restore_and_a_failed_restore_keeps_the_state()
    {
        var bar = new Bar(false) { Refuses = true };
        var h = On(bar);
        Assert.False(h.Hide());
        Assert.Null(_saved);
        bar.Refuses = false;
        Assert.True(h.Hide());
        bar.Refuses = true;
        Assert.False(h.PutBack());
        Assert.False(_saved);           // the next exit, start or the uninstaller tries again
        bar.Hides = null;
        Assert.False(h.PutBack());
        Assert.False(_saved);
    }

    [Fact]
    public void Shown_by_the_user_in_Windows_counts_after_two_looks()
    {
        var bar = new Bar(false);
        var h = On(bar);
        h.Hide();
        Assert.Equal(TaskbarHiding.Seen.Fine, h.Check());
        bar.Hides = false;
        Assert.Equal(TaskbarHiding.Seen.Fine, h.Check());
        Assert.Equal(TaskbarHiding.Seen.ShownByUser, h.Check());
        Assert.Null(_saved);
        Assert.False(bar.Hides);        // left as the user set it
    }

    [Fact]
    public void A_restarted_Explorer_is_not_the_user_and_is_hidden_again()
    {
        var bar = new Bar(false);
        var h = On(bar);
        h.Hide();
        bar.Hides = null;
        h.Check();
        bar.Hides = false;
        Assert.Equal(TaskbarHiding.Seen.Fine, h.Check());
        Assert.True(bar.Hides);
        Assert.False(_saved);
    }

    [Fact]
    public void Without_a_taskbar_at_sign_in_it_is_hidden_when_it_comes()
    {
        var bar = new Bar(null);
        var h = On(bar);
        Assert.False(h.Hide());
        Assert.Null(_saved);
        bar.Hides = false;
        h.Check();
        Assert.True(bar.Hides);
        Assert.False(_saved);
    }

    private static readonly MonitorInfo[] Two =
    [
        new(1, "A", true, new PixelRect(0, 0, 2560, 1440), new PixelRect(0, 0, 2560, 1392)),
        new(2, "B", false, new PixelRect(2560, 0, 1920, 1080), new PixelRect(2560, 0, 1920, 1032)),
    ];

    [Fact]
    public void Only_a_different_work_area_counts_as_a_taskbar_change()
    {
        MonitorInfo[] hidden = [.. Two.Select(m => m with { WorkArea = m.Bounds })];
        Assert.True(WorkAreas.OnlyTheseChanged(Two, hidden));
        Assert.True(WorkAreas.OnlyTheseChanged(Two, [Two[0], hidden[1]]));      // only the second monitor's
        Assert.False(WorkAreas.OnlyTheseChanged(Two, [.. Two]));
        Assert.False(WorkAreas.OnlyTheseChanged(Two, [hidden[0]]));
        Assert.False(WorkAreas.OnlyTheseChanged(Two, [hidden[0], hidden[1] with { Dpi = 120 }]));
        Assert.False(WorkAreas.OnlyTheseChanged(Two, [hidden[0], hidden[1] with { Bounds = new PixelRect(2560, 0, 2560, 1440) }]));
    }
}
