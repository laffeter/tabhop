using System;

namespace Everytab.Core
{
    /// <summary>Parses text such as "Alt+Q" into what RegisterHotKey expects.</summary>
    public sealed class Hotkey
    {
        public uint Modifiers;
        public uint Key;

        public static Hotkey? Parse(string? text)
        {
            var result = new Hotkey();
            foreach (var raw in (text ?? "").Split('+'))
            {
                var part = raw.Trim().ToUpperInvariant();
                switch (part)
                {
                    case "ALT": result.Modifiers |= 1; continue;
                    case "CTRL": case "CONTROL": result.Modifiers |= 2; continue;
                    case "SHIFT": result.Modifiers |= 4; continue;
                    case "WIN": result.Modifiers |= 8; continue;
                }
                uint key = KeyCode(part);
                if (key == 0 || result.Key != 0) return null;
                result.Key = key;
            }
            // A bare key would be swallowed in every app.
            return result.Key != 0 && (result.Modifiers & ~4u) != 0 ? result : null;
        }

        private static uint KeyCode(string part)
        {
            if (part.Length == 1 && (part[0] >= 'A' && part[0] <= 'Z' || part[0] >= '0' && part[0] <= '9')) return part[0];
            if (part == "SPACE") return 0x20;
            if (part == "TAB") return 0x09;
            if (part == "`") return 0xC0;
            if (part.Length > 1 && part[0] == 'F' && int.TryParse(part.Substring(1), out int f) && f >= 1 && f <= 24)
                return (uint)(0x70 + f - 1);
            return 0;
        }
    }
}
