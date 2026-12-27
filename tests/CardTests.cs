using System.Collections.Generic;
using System.Linq;
using Everytab.Core;
using Xunit;

public class CardTests
{
    static WindowInfo Win(long h, string title, string process) =>
        new WindowInfo { Handle = h, Title = title, ProcessName = process, AppName = process, ClassName = process == "explorer" ? "CabinetWClass" : "" };

    static ChromeWindow Tabs(int id, int count, int active = 0) => new ChromeWindow
    {
        Id = id,
        Tabs = Enumerable.Range(0, count).Select(i => new ChromeTab { Id = id * 100 + i, Title = "w" + id + "t" + i, Active = i == active }).ToList(),
    };

    static Overview Build(IEnumerable<WindowInfo> w, ChromeProfile[] p, string query = "", TreeState? state = null) =>
        CardBuilder.Build(Assembler.Build(w.ToList(), p, new ExplorerTab[0], new SeenTab[0]), query, state ?? new TreeState());

    static ChromeProfile Work(params ChromeWindow[] w) => new ChromeProfile { Id = "a", Label = "Work", Windows = w.ToList() };

    static WindowInfo Chrome(long h, string title, string taskbarId = "Chrome") =>
        new WindowInfo { Handle = h, Title = title + " - Google Chrome", ProcessName = "chrome", AppName = "Google Chrome", TaskbarId = taskbarId };

    static IEnumerable<SeenTab> Seen(long h, int count) =>
        Enumerable.Range(0, count).Select(i => new SeenTab { WindowHandle = h, Index = i, Title = "h" + h + "t" + i, IsActive = i == 0 });

    static Overview BuildSeen(WindowInfo[] w, IEnumerable<SeenTab> seen, params ChromeProfile[] p) =>
        CardBuilder.Build(Assembler.Build(w, p, new ExplorerTab[0], seen), "", new TreeState());

    [Fact]
    public void Tabs_read_from_the_tab_bar_get_a_card_per_profile()
    {
        var o = BuildSeen(
            new[] { Chrome(1, "h1t0"), Chrome(2, "h2t0", "Chrome.UserData.Profile3"), Chrome(3, "h3t0") },
            Seen(1, 2).Concat(Seen(2, 3)).Concat(Seen(3, 1)));
        Assert.Equal(new[] { "Chrome", "Chrome, Profile 3" }, o.Cards.Select(c => c.Title));
        Assert.Equal(new[] { "3 tabs", "3 tabs" }, o.Cards.Select(c => c.Subtitle));
        Assert.Equal(2, o.Cards.Select(c => c.Color).Distinct().Count());
        Assert.Equal(new[] { "Window 1  (2)", "h1t0", "h1t1", "Window 2  (1)", "h3t0" }, o.Cards[0].Rows.Select(r => r.Text));
        Assert.Equal(6, o.TabCount);
    }

    [Fact]
    public void Unreadable_chrome_window_shows_its_current_tab_and_says_so()
    {
        var card = Assert.Single(BuildSeen(new[] { Chrome(1, "Mail") }, new SeenTab[0]).Cards);
        Assert.Equal("current tab only", card.Subtitle);
        Assert.Equal("Mail", Assert.Single(card.Rows).Text);
        Assert.Equal(ItemKind.Window, card.Rows[0].Item!.Kind);

        var both = Assert.Single(BuildSeen(new[] { Chrome(1, "Mail"), Chrome(2, "h2t0") }, Seen(2, 2)).Cards);
        Assert.Contains(both.Rows, r => r.Text == "Window 1  (current tab only)");
    }

    [Fact]
    public void The_extension_wins_where_it_is_installed()
    {
        var o = BuildSeen(new[] { Chrome(1, "w1t0"), Chrome(2, "h2t0") }, Seen(1, 3).Concat(Seen(2, 2)), Work(Tabs(1, 3)));
        Assert.Equal(new[] { "Work", "Chrome" }, o.Cards.Select(c => c.Title));
        Assert.Equal(new[] { 0, 1 }, o.Cards.Select(c => c.Color));
        Assert.All(o.Cards[0].Rows, r => Assert.Equal(ItemKind.ChromeTab, r.Item!.Kind));
    }

    [Theory]
    [InlineData("Inbox - Memory usage - 214 MB", "Inbox")]
    [InlineData("Inbox - High memory usage - 1.2 GB", "Inbox")]
    [InlineData("How memory usage works - Docs", "How memory usage works - Docs")]
    public void Tab_names_lose_the_memory_note(string name, string expected) => Assert.Equal(expected, ChromeNames.CleanTitle(name));

    [Theory]
    [InlineData("Chrome.UserData.Profile3", "Profile 3")]
    [InlineData("Chrome.UserData.Profile_12", "Profile 12")]
    [InlineData("Chrome.UserData.Default", "")]
    [InlineData("", "")]
    public void Profile_comes_from_the_taskbar_id(string id, string expected) => Assert.Equal(expected, ChromeNames.ProfileName(id));

    [Fact]
    public void Several_windows_become_branches()
    {
        var card = Assert.Single(Build(new WindowInfo[0], new[] { Work(Tabs(2, 2), Tabs(1, 1)) }).Cards);
        Assert.Equal(new[] { "Window 1  (1)", "w1t0", "Window 2  (2)", "w2t0", "w2t1" }, card.Rows.Select(r => r.Text));
        Assert.Equal(new[] { 1, 2, 1, 2, 2 }, card.Rows.Select(r => r.Depth));
        Assert.Equal(new[] { false, true, true, false, true }, card.Rows.Select(r => r.IsLast));
        Assert.Equal(new[] { true, false, false }, card.Rows.Where(r => r.Depth == 2).Select(r => r.ParentContinues));
    }

    [Fact]
    public void Long_cards_are_shortened_but_keep_the_active_tab_and_can_expand()
    {
        var state = new TreeState();
        var profile = new[] { Work(Tabs(1, 60, active: 50)) };
        var rows = Build(new WindowInfo[0], profile, "", state).Cards[0].Rows;
        Assert.Equal(CardBuilder.RowLimit + 2, rows.Count);
        Assert.Contains(rows, r => r.Text == "w1t50");
        Assert.Equal("45 more…", rows.Last().Text);
        state.ShowAll.Add(rows.Last().Key);
        Assert.Equal(60, Build(new WindowInfo[0], profile, "", state).Cards[0].Rows.Count);
    }

    [Fact]
    public void Collapsing_hides_rows_except_while_searching()
    {
        var state = new TreeState();
        state.Collapsed.Add("chrome:a");
        var profile = new[] { Work(Tabs(1, 3)) };
        Assert.Empty(Build(new WindowInfo[0], profile, "", state).Cards[0].Rows);
        Assert.Equal("w1t2", Assert.Single(Build(new WindowInfo[0], profile, "t2", state).Cards[0].Rows).Text);
    }

    [Fact]
    public void Search_suggests_the_best_match_and_drops_empty_cards()
    {
        var o = Build(new[] { Win(1, "my w1t1 notes", "notepad"), Win(2, "calc", "calc") }, new[] { Work(Tabs(1, 3)) }, "w1t1");
        Assert.Equal(2, o.Cards.Count);
        Assert.Equal("chrome:a:101", o.SuggestedId);
        Assert.Empty(Build(new[] { Win(2, "calc", "calc") }, new ChromeProfile[0], "zzz").Cards);
    }

    [Fact]
    public void Single_window_apps_share_a_card_and_the_previous_window_is_suggested()
    {
        var o = Build(new[] { Win(1, "a", "notepad"), Win(2, "b", "calc"), Win(3, "c1", "code"), Win(4, "c2", "code"), Win(5, "Home", "explorer") }, new ChromeProfile[0]);
        Assert.Equal(new[] { CardKind.Explorer, CardKind.App, CardKind.OtherApps }, o.Cards.Select(c => c.Kind));
        Assert.Equal("window:2", o.SuggestedId);
        Assert.Null(Build(new WindowInfo[0], new ChromeProfile[0]).SuggestedId);
    }

    [Fact]
    public void Columns_are_balanced_and_never_empty()
    {
        Card Rows(int n) => new Card { Rows = Enumerable.Range(0, n).Select(_ => new TreeRow()).ToList() };
        var columns = CardBuilder.Arrange(new[] { Rows(14), Rows(3), Rows(4), Rows(2) }, 3);
        Assert.Equal(new[] { 1, 2, 1 }, columns.Select(c => c.Count));
        Assert.Single(CardBuilder.Arrange(new[] { Rows(1) }, 3));
        Assert.Empty(Assert.Single(CardBuilder.Arrange(new Card[0], 3)));
    }
}
