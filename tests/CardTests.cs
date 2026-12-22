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
        CardBuilder.Build(Assembler.Build(w.ToList(), p, new ExplorerTab[0]), query, state ?? new TreeState());

    static ChromeProfile Work(params ChromeWindow[] w) => new ChromeProfile { Id = "a", Label = "Work", Windows = w.ToList() };

    [Fact]
    public void Unconnected_chrome_says_so_and_offers_to_connect()
    {
        var card = Assert.Single(Build(new[] { Win(1, "Mail - Google Chrome", "chrome"), Win(2, "Docs - Google Chrome", "chrome") }, new ChromeProfile[0]).Cards);
        Assert.Equal(CardKind.ChromeNotConnected, card.Kind);
        Assert.Equal(new[] { RowKind.Item, RowKind.Item, RowKind.Connect }, card.Rows.Select(r => r.Kind));
        Assert.Equal(new[] { false, false, true }, card.Rows.Select(r => r.IsLast));
    }

    [Fact]
    public void Connected_profile_has_no_connect_row_and_an_unconnected_one_still_does()
    {
        var o = Build(new[] { Win(1, "w1t0 - Google Chrome", "chrome"), Win(2, "Docs - Google Chrome", "chrome") }, new[] { Work(Tabs(1, 3)) });
        Assert.Equal(new[] { "Work", "Chrome" }, o.Cards.Select(c => c.Title));
        Assert.Equal("Chrome, 3 tabs", o.Cards[0].Subtitle);
        Assert.DoesNotContain(o.Cards[0].Rows, r => r.Kind == RowKind.Connect);
        Assert.Contains(o.Cards[1].Rows, r => r.Kind == RowKind.Connect);
    }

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
