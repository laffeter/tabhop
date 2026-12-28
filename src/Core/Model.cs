using System;
using System.Collections.Generic;

namespace Everytab.Core
{
    public enum ItemKind
    {
        Window,
        ChromeTab,
        ExplorerTab,
    }

    /// <summary>A top-level window, as the taskbar would show it.</summary>
    public sealed class WindowInfo
    {
        public long Handle;
        public string Title = "";
        public string ClassName = "";
        public string ProcessName = "";
        public string AppName = "";
        public string ExePath = "";
        /// <summary>The ID Windows groups taskbar buttons by. Only filled in for Chrome.</summary>
        public string TaskbarId = "";

        /// <summary>For Chrome: the profile's display name, or "" when unknown.</summary>
        public string ProfileName = "";

        public const string ChromeSuffix = " - Google Chrome";

        public bool IsChrome => ProcessName.Equals("chrome", System.StringComparison.OrdinalIgnoreCase);

        /// <summary>Installed web apps are Chrome windows too, but have no tabs and no such suffix.</summary>
        public bool IsChromeBrowser => IsChrome && Title.EndsWith(ChromeSuffix, System.StringComparison.Ordinal);
    }

    /// <summary>One Chrome tab as it appears in a window's tab bar.</summary>
    public sealed class SeenTab
    {
        public long WindowHandle;
        public int Index;
        public string Title = "";
        /// <summary>Such as "github.com". "" when unknown.</summary>
        public string Site = "";
        public bool IsActive;
        /// <summary>When it was last seen in front. DateTime.MinValue when we never saw that.</summary>
        public DateTime LastUsed;
    }

    /// <summary>One File Explorer tab. TabHandle is 0 when Windows does not expose it.</summary>
    public sealed class ExplorerTab
    {
        public long WindowHandle;
        public long TabHandle;
        public string Name = "";
        public string Location = "";
    }

    /// <summary>One thing the user can jump to.</summary>
    public sealed class Item
    {
        public string Id = "";
        public ItemKind Kind;
        public string Title = "";
        public string Detail = "";
        public string AppName = "";
        public string Badge = "";
        public string ExePath = "";
        public bool IsActive;

        public long WindowHandle;
        public ExplorerTab? Explorer;
        public SeenTab? Chrome;
    }

    /// <summary>A window with everything inside it. Plain windows hold a single item.</summary>
    public sealed class Group
    {
        public string Title = "";
        public string Badge = "";
        public int BadgeColor;
        public string ExePath = "";

        /// <summary>Groups with the same key belong on one card, e.g. all windows of a Chrome profile.</summary>
        public string CardKey = "";

        /// <summary>A Chrome window whose tabs could not be read, so only its current tab is known.</summary>
        public bool TabsUnknown;
        public List<Item> Items = new List<Item>();
    }
}
