using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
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
    public void Profile_names_come_from_chromes_own_list()
    {
        var file = "{\"x\":[1],\"profile\":{\"info_cache\":{\"Default\":{\"user_name\":\"a@b.c\",\"name\":\"Kişisel\"},\"Profile 3\":{\"name\":\"Work\"}},\"last_used\":\"Default\"}}";
        var names = ChromeNames.ReadProfileNames(new MemoryStream(Encoding.UTF8.GetBytes(file)));
        Assert.Equal(new[] { "Default=Kişisel", "Profile 3=Work" }, names.Select(n => n.Key + "=" + n.Value));
        Assert.Empty(ChromeNames.ReadProfileNames(new MemoryStream(Encoding.UTF8.GetBytes("{}"))));
    }

    static KeyValuePair<string, string> Page(string title, string url) => new KeyValuePair<string, string>(title, url);

    [Fact]
    public void Sites_are_found_for_open_tabs_only_and_the_latest_visit_wins()
    {
        var wanted = new HashSet<string> { Sites.Key("Trip ideas"), Sites.Key("(3) Inbox"), Sites.Key("Home"), Sites.Key("Never visited") };
        var found = Sites.Match(wanted, new[]
        {
            Page("Closed page", "https://secret.example/"), Page("Trip ideas", "https://chatgpt.com/c/123"),
            Page("(12) Inbox", "https://www.mail.example/u/0"), Page("Home", "https://new.example/"), Page("Home", "https://old.example/"),
        });
        Assert.Equal(new[] { "Home=new.example", "Inbox=mail.example", "Trip ideas=chatgpt.com" }, found.Select(f => f.Key + "=" + f.Value).OrderBy(x => x));
    }

    [Theory]
    [InlineData("https://www.github.com/a", "github.com")]
    [InlineData("file:///C:/x.html", "")]
    [InlineData("nonsense", "")]
    public void Site_of_an_address(string url, string expected) => Assert.Equal(expected, Sites.SiteOf(url));

    [Fact]
    public void Reads_a_real_history_file()
    {
        // The app uses the SQLite built into Windows; here the same calls go to the Linux build of it.
        try { NativeLibrary.SetDllImportResolver(Assembly.GetExecutingAssembly(), (name, a, p) => name == "winsqlite3" ? NativeLibrary.Load("libsqlite3.so.0") : System.IntPtr.Zero); }
        catch (System.InvalidOperationException) { }
        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        try
        {
            var script = "import sqlite3,sys\nd=sqlite3.connect(sys.argv[1])\nd.execute('create table urls(id integer primary key,url text,title text,last_visit_time integer)')\n"
                + "d.executemany('insert into urls(url,title,last_visit_time) values(?,?,?)',[('https://a/','Eski',1),('https://b/','Yeni ş😀',2),('https://c/','',3)])\nd.commit()";
            var python = Process.Start(new ProcessStartInfo("python3") { ArgumentList = { "-c", script, path } })!;
            python.WaitForExit();
            Assert.Equal(0, python.ExitCode);
            Assert.Equal(new[] { Page("Yeni ş😀", "https://b/"), Page("Eski", "https://a/") }, HistoryFile.Pages(path).ToArray());
            File.WriteAllText(path, "this is not a database, but it is long enough to be mistaken for one");
            Assert.Throws<IOException>(() => HistoryFile.Pages(path).ToList());
        }
        finally { File.Delete(path); }
    }
}
