using System.Collections.Generic;
using System.Linq;
using Everytab.Core;
using Xunit;

public class CardTests
{
    static WindowInfo Win(long h, string title, string process) =>
        new WindowInfo { Handle = h, Title = title, ProcessName = process, AppName = process, ClassName = process == "explorer" ? "CabinetWClass" : "" };

    static WindowInfo Chrome(long h, string title = "x", string taskbarId = "Chrome", string profile = "") => new WindowInfo
    { Handle = h, Title = title + " - Google Chrome", ProcessName = "chrome", AppName = "Google Chrome", TaskbarId = taskbarId, ProfileName = profile };

    static IEnumerable<SeenTab> Tabs(long h, int count, int active = 0, string site = "") =>
        Enumerable.Range(0, count).Select(i => new SeenTab { WindowHandle = h, Index = i, Title = "h" + h + "t" + i, IsActive = i == active, Site = site });

    static Overview Build(WindowInfo[] w, IEnumerable<SeenTab>? tabs = null, string query = "", TreeState? state = null) =>
        CardBuilder.Build(Assembler.Build(w, new ExplorerTab[0], tabs ?? new SeenTab[0]), query, state ?? new TreeState());

    [Fact]
    public void Each_profile_gets_a_named_card()
    {
        var o = Build(new[] { Chrome(1), Chrome(2, "y", "Chrome.UserData.Profile3", "Work"), Chrome(3) },
            Tabs(1, 2).Concat(Tabs(2, 3)).Concat(Tabs(3, 1)));
        Assert.Equal(new[] { "Chrome", "Work" }, o.Cards.Select(c => c.Title));
        Assert.Equal(new[] { "3 tabs", "Chrome, 3 tabs" }, o.Cards.Select(c => c.Subtitle));
        Assert.Equal(new[] { 0, 1 }, o.Cards.Select(c => c.Color));
        Assert.Equal(6, o.TabCount);
    }

    [Fact]
    public void Several_windows_become_branches()
    {
        var card = Assert.Single(Build(new[] { Chrome(2), Chrome(1) }, Tabs(2, 2).Concat(Tabs(1, 1))).Cards);
        Assert.Equal(new[] { "Window 1  (1)", "h1t0", "Window 2  (2)", "h2t0", "h2t1" }, card.Rows.Select(r => r.Text));
        Assert.Equal(new[] { 1, 2, 1, 2, 2 }, card.Rows.Select(r => r.Depth));
        Assert.Equal(new[] { false, true, true, false, true }, card.Rows.Select(r => r.IsLast));
        Assert.Equal(new[] { true, false, false }, card.Rows.Where(r => r.Depth == 2).Select(r => r.ParentContinues));
    }

    [Fact]
    public void Unreadable_chrome_window_shows_its_current_tab_and_says_so()
    {
        var card = Assert.Single(Build(new[] { Chrome(1, "Mail") }).Cards);
        Assert.Equal("current tab only", card.Subtitle);
        Assert.Equal("Mail", Assert.Single(card.Rows).Text);
        Assert.Equal(ItemKind.Window, card.Rows[0].Item!.Kind);
        var both = Assert.Single(Build(new[] { Chrome(1, "Mail"), Chrome(2) }, Tabs(2, 2)).Cards);
        Assert.Contains(both.Rows, r => r.Text == "Window 1  (current tab only)");
    }

    [Fact]
    public void Installed_web_apps_and_lookalike_titles_are_plain_windows()
    {
        var app = new WindowInfo { Handle = 1, Title = "Spotify", ProcessName = "chrome", AppName = "Google Chrome" };
        var o = Build(new[] { app, Win(2, "Mail - Google Chrome", "notepad") });
        Assert.Equal(CardKind.OtherApps, Assert.Single(o.Cards).Kind);
    }

    [Fact]
    public void Long_cards_are_shortened_but_keep_the_active_tab_and_can_expand()
    {
        var state = new TreeState();
        List<TreeRow> Rows() => Build(new[] { Chrome(1) }, Tabs(1, 60, active: 50), "", state).Cards[0].Rows;
        var rows = Rows();
        Assert.Equal(CardBuilder.RowLimit + 1, rows.Count);
        Assert.Equal(new[] { "h1t50", "h1t0" }, rows.Take(2).Select(r => r.Text));
        Assert.Equal("46 more…", rows.Last().Text);
        state.ShowAll.Add(rows.Last().Key);
        Assert.Equal(60, Rows().Count);
    }

    [Fact]
    public void Tabs_are_listed_by_last_use()
    {
        var tabs = Tabs(1, 6, active: 4).ToList();
        tabs[1].LastUsed = new System.DateTime(2026, 12, 28, 9, 0, 0);
        tabs[5].LastUsed = new System.DateTime(2026, 12, 28, 10, 0, 0);
        var card = Assert.Single(Build(new[] { Chrome(1) }, tabs).Cards);
        Assert.Equal(new[] { "h1t4", "h1t5", "h1t1", "h1t0", "h1t2", "h1t3" }, card.Rows.Select(r => r.Text));
    }

    [Fact]
    public void Collapsing_hides_rows_except_while_searching()
    {
        var state = new TreeState();
        state.Collapsed.Add("chrome:Chrome");
        Assert.Empty(Build(new[] { Chrome(1) }, Tabs(1, 3), "", state).Cards[0].Rows);
        Assert.Equal("h1t2", Assert.Single(Build(new[] { Chrome(1) }, Tabs(1, 3), "t2", state).Cards[0].Rows).Text);
    }

    [Fact]
    public void Search_finds_tabs_by_site_and_suggests_the_best_match()
    {
        var o = Build(new[] { Win(1, "ChatGPT notes", "notepad"), Win(2, "calc", "calc"), Chrome(3) }, Tabs(3, 5, site: "chatgpt.com"), "chatgpt");
        Assert.Equal(2, o.Cards.Count);
        Assert.Equal(5, o.Cards[0].Rows.Count);
        Assert.Equal("window:1", o.SuggestedId);
        Assert.Empty(Build(new[] { Win(2, "calc", "calc") }, null, "zzz").Cards);
    }

    [Fact]
    public void Single_window_apps_share_a_card_and_the_previous_window_is_suggested()
    {
        var o = Build(new[] { Win(1, "a", "notepad"), Win(2, "b", "calc"), Win(3, "c1", "code"), Win(4, "c2", "code"), Win(5, "Home", "explorer") });
        Assert.Equal(new[] { CardKind.Explorer, CardKind.App, CardKind.OtherApps }, o.Cards.Select(c => c.Kind));
        Assert.Equal("window:2", o.SuggestedId);
        Assert.Null(Build(new WindowInfo[0]).SuggestedId);
    }

    [Fact]
    public void Fingerprint_changes_only_when_something_visible_does()
    {
        string Print(int tabs, int active = 0, string site = "", string profile = "") =>
            Build(new[] { Chrome(1, "x", "Chrome", profile) }, Tabs(1, tabs, active, site)).Fingerprint();
        Assert.Equal(Print(3), Print(3));
        Assert.Equal(5, new[] { Print(3), Print(4), Print(3, 1), Print(3, 0, "a.com"), Print(3, 0, "", "Work") }.Distinct().Count());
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
