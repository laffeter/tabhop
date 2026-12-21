using System.Collections.Generic;

namespace Everytab.Core
{
    public enum ItemKind { Window, ChromeTab, ExplorerTab }

    /// <summary>A top-level window, as the taskbar would show it.</summary>
    public sealed class WindowInfo
    {
        public long Handle;
        public string Title = "";
        public string ClassName = "";
        public string ProcessName = "";
        public string AppName = "";
        public string ExePath = "";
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
        public int BadgeColor;
        public string ExePath = "";
        public bool IsActive;

        /// <summary>Window to bring forward, or 0 when it cannot be identified with certainty.</summary>
        public long WindowHandle;
        public string ProfileId = "";
        public int ChromeTabId;
        public int ChromeWindowId;
        public ExplorerTab? Explorer;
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

        /// <summary>A Chrome window whose tabs we cannot see, because no extension reported it.</summary>
        public bool TabsUnknown;
        public List<Item> Items = new List<Item>();
    }
}
