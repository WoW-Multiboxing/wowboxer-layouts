namespace WoWBoxer.Layouts.Core.Tests;

/// <summary>Which window plays on which WoW account, from who wrote the account's files. Made-up names only.</summary>
public class ClientAccountsTests
{
    private static readonly DateTime T0 = new(2026, 12, 22, 10, 0, 0, DateTimeKind.Utc);

    // started in this order: windows 1, 2, 3
    private static readonly ClientKey First = new(100, 1), Second = new(200, 2), Third = new(300, 3);

    /// <summary>Samples every 250 ms for 30 s; each client writes a little all the time, and its saves (second, bytes).</summary>
    private static Dictionary<ClientKey, IReadOnlyList<WriteSample>> Samples(params (ClientKey Client, double At, long Bytes)[] saves) =>
        new[] { First, Second, Third }.ToDictionary(c => c, c => (IReadOnlyList<WriteSample>)Enumerable.Range(0, 120).Select(i =>
        {
            var s = i * 0.25;
            return new WriteSample(T0.AddSeconds(s), 1_000_000 + (long)(s * 30_000) + saves.Where(x => x.Client == c && x.At <= s).Sum(x => x.Bytes));
        }).ToList());

    private static AccountSave Save(double at, long bytes) => new(T0.AddSeconds(at - 0.6), T0.AddSeconds(at), bytes);

    [Fact]
    public void The_leader_in_window_3_is_matched_to_window_3()
    {
        // squad slot 1 (leader) runs in the client started last, slot 2 in the first, slot 3 in the second; reloads 1.6 s apart
        var samples = Samples((Third, 10, 7_200_000), (First, 11.6, 6_200_000), (Second, 20, 12_500_000));
        Assert.Equal(Third, ClientAccounts.WriterOf(Save(10, 7_200_000), samples));
        Assert.Equal(First, ClientAccounts.WriterOf(Save(11.6, 6_200_000), samples));
        Assert.Equal(Second, ClientAccounts.WriterOf(Save(20, 12_500_000), samples));
    }

    [Fact]
    public void Two_windows_saving_at_once_give_no_match() =>
        Assert.Null(ClientAccounts.WriterOf(Save(10, 7_000_000), Samples((Third, 10, 7_000_000), (First, 10, 6_000_000))));

    [Fact]
    public void Nobody_wrote_that_much_gives_no_match()
    {
        Assert.Null(ClientAccounts.WriterOf(Save(10, 7_000_000), Samples()));
        Assert.Null(ClientAccounts.WriterOf(Save(10, 7_000_000), Samples((Second, 10, 5_000_000))));   // only a part of it
        Assert.Null(ClientAccounts.WriterOf(Save(10, 0), Samples((Second, 10, 5_000_000))));
        Assert.Null(ClientAccounts.WriterOf(Save(10, 7_000_000), new Dictionary<ClientKey, IReadOnlyList<WriteSample>>()));
    }

    [Fact]
    public void A_client_not_measured_the_whole_time_gives_no_match()
    {
        var samples = Samples((Third, 10, 7_000_000));
        samples[First] = samples[First].Where(s => s.At > T0.AddSeconds(10)).ToList();   // measured too late
        Assert.Null(ClientAccounts.WriterOf(Save(10, 7_000_000), samples));
        samples = Samples((Third, 10, 7_000_000));
        samples[First] = samples[First].Where(s => s.At < T0.AddSeconds(9.5)).ToList();   // closed meanwhile: it may have been the one
        Assert.Null(ClientAccounts.WriterOf(Save(10, 7_000_000), samples));
        Assert.Null(ClientAccounts.WriterOf(Save(-60, 7_000_000), Samples((Third, 10, 7_000_000))));   // saved before WoWBoxer started
    }

    [Fact]
    public void A_save_is_the_files_written_just_before_the_addons()
    {
        var at = T0.AddSeconds(10);
        var save = ClientAccounts.SaveAt(at, [(at, 100), (at.AddSeconds(-0.6), 5000), (at.AddMinutes(-20), 9999), (at.AddSeconds(5), 777)])!.Value;
        Assert.Equal((at.AddSeconds(-0.6), at, 5100L), (save.First, save.Last, save.Bytes));
        Assert.Null(ClientAccounts.SaveAt(at, []));
    }

    [Fact]
    public void Rows_follow_the_windows_not_the_squad_slot() =>
        Assert.Equal(["SECOND", "THIRD", "LEADER"], ClientAccounts.ForRows([], ["SECOND", "THIRD", "LEADER"]));

    [Fact]
    public void The_users_pick_wins_and_is_not_shown_twice()
    {
        Assert.Equal(["MINE", "B", ""], ClientAccounts.ForRows(["MINE", "", ""], ["A", "B", null]));
        Assert.Equal(["C", "B", ""], ClientAccounts.ForRows(["C"], ["A", "B", "c"]));   // C was picked for row 1: not on row 3 too
        Assert.Equal(["", ""], ClientAccounts.ForRows([], [null, null]));   // not matched: no name
    }
}
