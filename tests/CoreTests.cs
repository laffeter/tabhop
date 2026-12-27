using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Everytab.Core;
using Xunit;

public class CoreTests
{
    static WindowInfo Win(long h, string title, string process = "notepad") =>
        new WindowInfo { Handle = h, Title = title, ProcessName = process, AppName = process };

    static ChromeProfile Profile(string id, string label, params ChromeWindow[] windows) =>
        new ChromeProfile { Id = id, Label = label, Windows = windows.ToList() };

    /// First tab is the active one.
    static ChromeWindow Tabs(int id, params string[] titles) => new ChromeWindow
    {
        Id = id,
        Tabs = titles.Select((t, i) => new ChromeTab { Id = id * 100 + i, Title = t, Url = "https://x.com/" + i, Active = i == 0 }).ToList(),
    };

    static List<Group> Build(WindowInfo[] w, ChromeProfile[]? c = null, ExplorerTab[]? e = null) =>
        Assembler.Build(w, c ?? new ChromeProfile[0], e ?? new ExplorerTab[0], new SeenTab[0]);

    [Fact]
    public void Chrome_window_without_extension_is_still_listed()
    {
        var item = Assert.Single(Assert.Single(Build(new[] { Win(1, "Mail - Google Chrome", "chrome") })).Items);
        Assert.Equal(ItemKind.Window, item.Kind);
    }

    [Fact]
    public void Tabs_replace_their_window_and_keep_window_order()
    {
        var groups = Build(
            new[] { Win(1, "notes"), Win(2, "Docs - Google Chrome", "chrome"), Win(3, "Mail - Google Chrome", "chrome") },
            new[] { Profile("a", "Work", Tabs(1, "Mail", "Calendar")), Profile("b", "Home", Tabs(1, "Docs")) });
        Assert.Equal(new[] { "notepad", "Chrome", "Chrome" }, groups.Select(g => g.Title));
        Assert.Equal(new[] { "", "Home", "Work" }, groups.Select(g => g.Badge));
        Assert.Equal(new long[] { 3, 3 }, groups[2].Items.Select(i => i.WindowHandle));
        // Chrome reuses tab ids between profiles.
        Assert.Equal(4, groups.SelectMany(g => g.Items).Select(i => i.Id).Distinct().Count());
    }

    [Fact]
    public void Same_title_in_two_windows_never_claims_a_specific_window()
    {
        var groups = Build(
            new[] { Win(1, "New Tab - Google Chrome", "chrome"), Win(2, "New Tab - Google Chrome", "chrome") },
            new[] { Profile("a", "", Tabs(1, "New Tab")), Profile("b", "", Tabs(1, "New Tab")) });
        Assert.Equal(2, groups.Count);
        Assert.All(groups.SelectMany(g => g.Items), i => Assert.Equal(0, i.WindowHandle));
        Assert.Equal(new[] { "Profile 1", "Profile 2" }, groups.Select(g => g.Badge).OrderBy(b => b));
    }

    [Fact]
    public void Tightest_title_wins()
    {
        var groups = Build(
            new[] { Win(1, "A - B - Google Chrome", "chrome"), Win(2, "A - Google Chrome", "chrome") },
            new[] { Profile("a", "one", Tabs(1, "A")), Profile("b", "two", Tabs(1, "A - B")) });
        Assert.Equal(new[] { "two", "one" }, groups.Select(g => g.Badge));
    }

    [Fact]
    public void Unmatched_chrome_window_is_still_reachable()
    {
        var groups = Build(new[] { Win(1, "Other - Google Chrome", "chrome") }, new[] { Profile("a", "", Tabs(1, "Mail")) });
        Assert.Equal(new[] { ItemKind.Window, ItemKind.ChromeTab }, groups.Select(g => g.Items[0].Kind));
    }

    [Fact]
    public void Another_app_with_a_matching_title_is_not_chrome()
    {
        var groups = Build(new[] { Win(1, "Mail - Google Chrome", "notepad") }, new[] { Profile("a", "", Tabs(1, "Mail")) });
        Assert.Equal(ItemKind.Window, groups[0].Items[0].Kind);
    }

    [Fact]
    public void Explorer_tabs_group_under_their_window()
    {
        var groups = Build(new[] { Win(5, "Downloads", "explorer") }, null, new[]
        {
            new ExplorerTab { WindowHandle = 5, TabHandle = 50, Name = "Downloads", Location = @"C:\Users\me\Downloads" },
            new ExplorerTab { WindowHandle = 5, TabHandle = 51, Name = "Photos", Location = @"D:\Photos" },
            new ExplorerTab { WindowHandle = 9, TabHandle = 90, Name = "Closed" },
        });
        Assert.Equal(new[] { "Downloads", "Photos" }, Assert.Single(groups).Items.Select(i => i.Title));
    }

    [Fact]
    public void Search_needs_every_word_and_ranks_titles_first()
    {
        var items = new[]
        {
            new Item { Title = "Inbox", Detail = "mail.google.com", Badge = "Work" },
            new Item { Title = "Google Mail help", Detail = "support.google.com", Badge = "Home" },
            new Item { Title = "Mail", Detail = "Outlook" },
        };
        Assert.Equal(new[] { "Mail", "Google Mail help", "Inbox" }, Search.Find(items, "mail").Select(i => i.Title));
        Assert.Equal("Inbox", Assert.Single(Search.Find(items, "mail work")).Title);
        Assert.Empty(Search.Find(items, "mail zebra"));
        Assert.Equal(3, Search.Find(items, "  ").Count);
    }

    [Theory]
    [InlineData("Şişli Haritası", "sisli")]
    [InlineData("IŞIK", "isik")]
    [InlineData("ışık", "ISIK")]
    [InlineData("Café", "cafe")]
    public void Search_ignores_accents(string title, string query) =>
        Assert.Single(Search.Find(new[] { new Item { Title = title } }, query));

    [Fact]
    public async Task Frames_round_trip_and_end_cleanly()
    {
        var ms = new MemoryStream();
        await Frames.WriteAsync(ms, Encoding.UTF8.GetBytes("{\"a\":\"ş\"}"));
        await Frames.WriteAsync(ms, new byte[70000]);
        ms.Position = 0;
        Assert.Equal("{\"a\":\"ş\"}", Encoding.UTF8.GetString((await Frames.ReadAsync(ms))!));
        Assert.Equal(70000, (await Frames.ReadAsync(ms))!.Length);
        Assert.Null(await Frames.ReadAsync(ms));
    }

    [Fact]
    public async Task Frames_reject_bad_input()
    {
        await Assert.ThrowsAsync<InvalidDataException>(() => Frames.ReadAsync(new MemoryStream(new byte[] { 255, 255, 255, 255 })));
        await Assert.ThrowsAsync<EndOfStreamException>(() => Frames.ReadAsync(new MemoryStream(new byte[] { 9, 0, 0, 0, 1 })));
    }

    [Fact]
    public void Reads_what_the_extension_sends()
    {
        // Same shape as extension/core.js; field order and extra fields must not matter.
        var m = Json.Read<FromChrome>("{\"type\":\"snapshot\",\"extra\":1,\"profileId\":\"p\",\"label\":\"İş\",\"windows\":[{\"tabs\":[{\"active\":true,\"url\":\"https://a\",\"title\":\"T\",\"id\":7}],\"id\":3}]}");
        Assert.Equal("İş", m.Label);
        Assert.Equal(3, m.Windows![0].Id);
        Assert.Equal(7, m.Windows[0].Tabs![0].Id);
        Assert.True(m.Windows[0].Tabs![0].Active);
        Assert.Equal("{\"type\":\"refresh\"}", Encoding.UTF8.GetString(Json.Write(new ToChrome { Type = "refresh" })));
    }

    [Fact]
    public void Hotkeys()
    {
        var k = Hotkey.Parse("ctrl + Alt+F12")!;
        Assert.Equal((3u, 0x7Bu), (k.Modifiers, k.Key));
        Assert.Equal((1u, (uint)'Q'), (Hotkey.Parse("Alt+Q")!.Modifiers, Hotkey.Parse("Alt+Q")!.Key));
        foreach (var bad in new[] { "", "Q", "Shift+Q", "Alt", "Alt+Q+W", "Alt+Nope", null }) Assert.Null(Hotkey.Parse(bad));
    }
}
