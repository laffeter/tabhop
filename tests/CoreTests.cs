using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Everytab.Core;
using Xunit;

public class CoreTests
{
    [Fact]
    public void Explorer_tabs_group_under_their_window()
    {
        var window = new WindowInfo { Handle = 5, Title = "Downloads", ProcessName = "explorer", AppName = "Windows Explorer" };
        var groups = Assembler.Build(new[] { window }, new[]
        {
            new ExplorerTab { WindowHandle = 5, TabHandle = 50, Name = "Downloads", Location = @"C:\Users\me\Downloads" },
            new ExplorerTab { WindowHandle = 5, TabHandle = 51, Name = "Photos", Location = @"D:\Photos" },
            new ExplorerTab { WindowHandle = 9, TabHandle = 90, Name = "Closed" },
        }, new SeenTab[0]);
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
    public void Hotkeys()
    {
        var k = Hotkey.Parse("ctrl + Alt+F12")!;
        Assert.Equal((3u, 0x7Bu), (k.Modifiers, k.Key));
        Assert.Equal((1u, (uint)'Q'), (Hotkey.Parse("Alt+Q")!.Modifiers, Hotkey.Parse("Alt+Q")!.Key));
        foreach (var bad in new[] { "", "Q", "Shift+Q", "Alt", "Alt+Q+W", "Alt+Nope", null }) Assert.Null(Hotkey.Parse(bad));
    }

    [Theory]
    [InlineData("Inbox - Memory usage - 214 MB", "Inbox")]
    [InlineData("Inbox - High memory usage - 1.2 GB", "Inbox")]
    [InlineData("How memory usage works - Docs", "How memory usage works - Docs")]
    public void Tab_names_lose_the_memory_note(string name, string expected) => Assert.Equal(expected, ChromeNames.CleanTitle(name));

    [Theory]
    [InlineData("Chrome", "Default")]
    [InlineData("Chrome.UserData.Default", "Default")]
    [InlineData("Chrome.UserData.Profile1", "Profile 1")]
    [InlineData("Chrome.UserData.Profile_11", "Profile 11")]
    [InlineData("Chrome.UserData.Profile9", "")] // not in Chrome's list: do not guess
    [InlineData("Chrome.UserData.GuestProfile", "")]
    [InlineData("", "")]
    public void Profile_folder_comes_from_the_taskbar_id(string id, string expected) =>
        Assert.Equal(expected, ChromeNames.FolderFor(id, new[] { "Default", "Profile 1", "Profile 11" }));

    [Fact]
    public void Profiles_come_from_chromes_own_list()
    {
        var file = "{\"x\":[1],\"profile\":{\"info_cache\":{\"Default\":{\"user_name\":\"a@b.c\",\"name\":\"Kişisel\",\"gaia_given_name\":\"Ada\"},\"Profile 3\":{\"name\":\"Work\"}},\"last_used\":\"Default\"}}";
        var profiles = ChromeNames.ReadProfiles(new MemoryStream(Encoding.UTF8.GetBytes(file)));
        Assert.Equal(new[] { "Default=Kişisel/Ada", "Profile 3=Work/" }, profiles.Select(p => p.Key + "=" + p.Value.Name + "/" + p.Value.GivenName));
        Assert.Empty(ChromeNames.ReadProfiles(new MemoryStream(Encoding.UTF8.GetBytes("{}"))));
    }

    [Theory]
    [InlineData("Ada", true)]
    [InlineData("Ada (Work)", true)]
    [InlineData("Paused Work", true)]
    [InlineData("Incognito", false)]
    [InlineData("Incognito (2) You're Incognito", false)]
    [InlineData("Gizli", false)]
    [InlineData("Guest", false)]
    [InlineData("Adam", false)]
    [InlineData("", false)]
    public void Only_windows_that_name_a_profile_are_trusted(string button, bool expected) =>
        Assert.Equal(expected, ChromeNames.NamesProfile(button, new[]
        { new ChromeProfile { Name = "Work", GivenName = "Ada" }, new ChromeProfile { Name = "Cog", GivenName = " " } }));

    [Theory]
    [InlineData("chatgpt.com/c/123", "chatgpt.com")]
    [InlineData("https://www.github.com/a?b=c d", "github.com")]
    [InlineData("example.org?q=a://b", "example.org")]
    [InlineData("accounts.example.com/signin?continue=https://mail.example.com/", "accounts.example.com")]
    [InlineData("view-source:https://example.com/", "")]
    [InlineData("localhost:3000/x", "localhost")]
    [InlineData("192.168.1.1", "192.168.1.1")]
    [InlineData("şişli.example/yol", "şişli.example")]
    [InlineData("chrome://settings", "")]
    [InlineData("file:///C:/x.html", "")]
    [InlineData("C:/x.html", "")]
    [InlineData("about:blank", "")]
    [InlineData("how to cook rice", "")]
    [InlineData("weather", "")]
    [InlineData("", "")]
    public void Site_in_the_address_bar(string text, string expected) => Assert.Equal(expected, Sites.FromAddressBar(text));

    static readonly System.DateTime Today = new System.DateTime(2026, 12, 28);

    static SiteMemory Reload(byte[] file)
    {
        var memory = new SiteMemory();
        memory.Load(new MemoryStream(file));
        return memory;
    }

    [Fact]
    public void Learned_sites_survive_a_restart_without_readable_titles()
    {
        var memory = new SiteMemory();
        Assert.Null(memory.TakeChanges(Today));
        memory.Learn("(3) Trip ideas", "chatgpt.com", true, Today.AddMinutes(90));
        memory.Learn("Trip ideas", "chatgpt.com", false, Today.AddMinutes(95));
        memory.Learn("New Tab", "", true, Today);
        var file = memory.TakeChanges(Today)!;
        Assert.Null(memory.TakeChanges(Today));
        Assert.DoesNotContain("Trip", Encoding.UTF8.GetString(file));
        var again = Reload(file);
        Assert.Equal("chatgpt.com", again.Find("Trip ideas", Today));
        Assert.Equal("chatgpt.com", again.Find("(12) Trip ideas", Today));
        Assert.Equal("", again.Find("New Tab", Today));
        Assert.Equal(Today.AddMinutes(90), again.LastUsed("Trip ideas")); // being open elsewhere is not use
        Assert.Equal(System.DateTime.MinValue, again.LastUsed("New Tab"));
        again.Clear();
        Assert.Equal("", again.Find("Trip ideas", Today));
    }

    [Fact]
    public void Sites_not_seen_for_a_month_are_forgotten()
    {
        var memory = new SiteMemory();
        memory.Learn("Closed", "a.example", true, Today);
        memory.Learn("Still open", "b.example", false, Today);
        memory.Find("Still open", Today.AddDays(20));
        var later = Reload(memory.TakeChanges(Today.AddDays(31))!);
        Assert.Equal(1, later.Count);
        Assert.Equal("b.example", later.Find("Still open", Today.AddDays(31)));
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"salt\":\"\",\"sites\":{}}")]
    [InlineData("{\"salt\":\"AAAA\",\"sites\":{\"x\":{}}}")]
    [InlineData("not json")]
    public void Damaged_site_file_is_refused(string file) =>
        Assert.Throws<System.Runtime.Serialization.SerializationException>(() => Reload(Encoding.UTF8.GetBytes(file)));
}
