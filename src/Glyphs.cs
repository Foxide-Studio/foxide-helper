using System.Collections.Generic;
using System.Windows.Media;

namespace FoxideDisk
{
    /// <summary>Icons of the app: outlines on a 24x24 grid (stroke, round caps). Map — codes of the old icon font used across the pages.</summary>
    public static class Glyphs
    {
        public static readonly Dictionary<string, string> Data = new Dictionary<string, string>
        {
            { "back", "M15 5l-7 7l7 7" },
            { "battery", "M4 8H17A2 2 0 0 1 19 10V14A2 2 0 0 1 17 16H4A2 2 0 0 1 2 14V10A2 2 0 0 1 4 8ZM22 11V13M5.5 11V13M9 11V13M12.5 11V13" },
            { "bell", "M18 9a6 6 0 0 0 -12 0c0 6 -2.5 7 -2.5 7h17S18 15 18 9 M10 20a2.2 2.2 0 0 0 4 0" },
            { "bolt", "M13 3L5 13.5H11L10 21L19 10H13Z" },
            { "chart", "M4 20H20M5 15L9 10L13 13L19 6" },
            { "check", "M5 12.5l4.5 4.5L19 7.5" },
            { "checkc", "M3 12A9 9 0 1 0 21 12A9 9 0 1 0 3 12ZM8 12.3L11 15.2L16 9.3" },
            { "chevron", "M6 9 L12 15 L18 9" },
            { "chevup", "M6 15L12 9L18 15" },
            { "chip", "M7 5H17A2 2 0 0 1 19 7V17A2 2 0 0 1 17 19H7A2 2 0 0 1 5 17V7A2 2 0 0 1 7 5ZM10 10H14V14H10ZM9 2V5M15 2V5M9 19V22M15 19V22M2 9H5M2 15H5M19 9H22M19 15H22" },
            { "clipboard", "M8 5H6A2 2 0 0 0 4 7V19A2 2 0 0 0 6 21H18A2 2 0 0 0 20 19V7A2 2 0 0 0 18 5H16M10 3H14A1 1 0 0 1 15 4V6A1 1 0 0 1 14 7H10A1 1 0 0 1 9 6V4A1 1 0 0 1 10 3Z" },
            { "clock", "M3.5 12A8.5 8.5 0 1 0 20.5 12A8.5 8.5 0 1 0 3.5 12Z M12 7v5l3.2 2" },
            { "cloud", "M7 18.5a4.5 4.5 0 0 1 -0.6 -9A6 6 0 0 1 17.5 9a4.8 4.8 0 0 1 3.3 7M3.5 3.5l17 17" },
            { "copy", "M10.5 8.5H17.5A2 2 0 0 1 19.5 10.5V17.5A2 2 0 0 1 17.5 19.5H10.5A2 2 0 0 1 8.5 17.5V10.5A2 2 0 0 1 10.5 8.5Z M15.5 8.5V6a1.5 1.5 0 0 0 -1.5 -1.5H6A1.5 1.5 0 0 0 4.5 6v8A1.5 1.5 0 0 0 6 15.5h2.5" },
            { "download", "M21 15v4a2 2 0 0 1 -2 2H5a2 2 0 0 1 -2 -2v-4 M7 10 L12 15 L17 10 M12 15L12 3" },
            { "edit", "M12 20h8 M16 4.5a2.1 2.1 0 0 1 3 3L8 18.5l-4 1l1 -4z" },
            { "eject", "M12 5L19 14H5ZM5 19H19" },
            { "errc", "M3 12A9 9 0 1 0 21 12A9 9 0 1 0 3 12ZM12 7.5V12.5M12 16H12.01" },
            { "eye", "M2.5 12S6 5.5 12 5.5S21.5 12 21.5 12S18 18.5 12 18.5S2.5 12 2.5 12z M9.2 12A2.8 2.8 0 1 0 14.8 12A2.8 2.8 0 1 0 9.2 12Z" },
            { "fan", "M12 10.5C8.5 8.5 9 3 12.5 3C15.5 3 15 8 12 10.5ZM13.5 12C15.5 8.5 21 9 21 12.5C21 15.5 16 15 13.5 12ZM12 13.5C15.5 15.5 15 21 11.5 21C8.5 21 9 16 12 13.5ZM10.5 12C8.5 15.5 3 15 3 11.5C3 8.5 8 9 10.5 12Z" },
            { "folder", "M3.5 7A1.5 1.5 0 0 1 5 5.5h4.3l2 2.3H19A1.5 1.5 0 0 1 20.5 9.3V17A1.5 1.5 0 0 1 19 18.5H5A1.5 1.5 0 0 1 3.5 17z" },
            { "fwd", "M9 5l7 7l-7 7" },
            { "gamepad", "M7.5 7H16.5A5 5 0 0 1 21.4 11.2L22 16A2.6 2.6 0 0 1 17.6 18L15.5 15.5H8.5L6.4 18A2.6 2.6 0 0 1 2 16L2.6 11.2A5 5 0 0 1 7.5 7ZM8 10V13M6.5 11.5H9.5M15.5 10.3H15.51M17.5 12.5H17.51" },
            { "globe", "M2 12A10 10 0 1 0 22 12A10 10 0 1 0 2 12Z M2 12h20 M12 2a15.3 15.3 0 0 1 4 10a15.3 15.3 0 0 1 -4 10a15.3 15.3 0 0 1 -4 -10a15.3 15.3 0 0 1 4 -10z" },
            { "gpu", "M5 6.5H19A2 2 0 0 1 21 8.5V14.5A2 2 0 0 1 19 16.5H5A2 2 0 0 1 3 14.5V8.5A2 2 0 0 1 5 6.5Z M6.5 11.5A2.5 2.5 0 1 0 11.5 11.5A2.5 2.5 0 1 0 6.5 11.5Z M13 11.5A2.5 2.5 0 1 0 18 11.5A2.5 2.5 0 1 0 13 11.5Z M6 16.5V19M3 5v14" },
            { "grid", "M4.5 3H8.5A1.5 1.5 0 0 1 10 4.5V8.5A1.5 1.5 0 0 1 8.5 10H4.5A1.5 1.5 0 0 1 3 8.5V4.5A1.5 1.5 0 0 1 4.5 3Z M15.5 3H19.5A1.5 1.5 0 0 1 21 4.5V8.5A1.5 1.5 0 0 1 19.5 10H15.5A1.5 1.5 0 0 1 14 8.5V4.5A1.5 1.5 0 0 1 15.5 3Z M15.5 14H19.5A1.5 1.5 0 0 1 21 15.5V19.5A1.5 1.5 0 0 1 19.5 21H15.5A1.5 1.5 0 0 1 14 19.5V15.5A1.5 1.5 0 0 1 15.5 14Z M4.5 14H8.5A1.5 1.5 0 0 1 10 15.5V19.5A1.5 1.5 0 0 1 8.5 21H4.5A1.5 1.5 0 0 1 3 19.5V15.5A1.5 1.5 0 0 1 4.5 14Z" },
            { "hdd", "M5.5 13L7.6 6.4A2 2 0 0 1 9.5 5H14.5A2 2 0 0 1 16.4 6.4L18.5 13M5 13H19A2 2 0 0 1 21 15V17A2 2 0 0 1 19 19H5A2 2 0 0 1 3 17V15A2 2 0 0 1 5 13ZM7 16H7.01M17 16H14" },
            { "heart", "M12 20.5S3.5 15.5 3.5 9.3A4.6 4.6 0 0 1 12 6.8A4.6 4.6 0 0 1 20.5 9.3C20.5 15.5 12 20.5 12 20.5Z" },
            { "home", "M4 11L12 4L20 11M6 9.5V19A1 1 0 0 0 7 20H17A1 1 0 0 0 18 19V9.5M10 20V14H14V20" },
            { "info", "M3 12A9 9 0 1 0 21 12A9 9 0 1 0 3 12Z M12 11v5M12 7.8h0.01" },
            { "keyboard", "M5 6H19A2 2 0 0 1 21 8V16A2 2 0 0 1 19 18H5A2 2 0 0 1 3 16V8A2 2 0 0 1 5 6ZM7 10H7.6M10.2 10H10.8M13.2 10H13.8M16.4 10H17M8 14H16" },
            { "laptop", "M6.5 5H17.5A1.5 1.5 0 0 1 19 6.5V13.5A1.5 1.5 0 0 1 17.5 15H6.5A1.5 1.5 0 0 1 5 13.5V6.5A1.5 1.5 0 0 1 6.5 5Z M2.5 19h19" },
            { "light", "M9.5 21H14.5M9 17.5H15M12 3A6.5 6.5 0 0 0 8 14.6C8.7 15.2 9 15.8 9 16.5V17.5H15V16.5C15 15.8 15.3 15.2 16 14.6A6.5 6.5 0 0 0 12 3Z" },
            { "link", "M10 13a5 5 0 0 0 7.54 0.54l3 -3a5 5 0 0 0 -7.07 -7.07l-1.72 1.71 M14 11a5 5 0 0 0 -7.54 -0.54l-3 3a5 5 0 0 0 7.07 7.07l1.71 -1.71" },
            { "minus", "M5 12H19" },
            { "more", "M5 12h0.01M12 12h0.01M19 12h0.01" },
            { "mouse", "M12 3A6 6 0 0 1 18 9V15A6 6 0 0 1 6 15V9A6 6 0 0 1 12 3ZM12 7V10" },
            { "palette", "M12 3A9 9 0 1 0 12 21C13.7 21 14 19.8 13.4 18.8C12.7 17.5 13.5 16 15 16H17.5A3.5 3.5 0 0 0 21 12.5C21 7 17 3 12 3ZM7.5 11H7.51M10.5 7.5H10.51M15 7.5H15.01" },
            { "pc", "M5 4H19A2 2 0 0 1 21 6V14A2 2 0 0 1 19 16H5A2 2 0 0 1 3 14V6A2 2 0 0 1 5 4Z M9 20h6M12 16v4" },
            { "play", "M8 5.5L18.5 12L8 18.5Z" },
            { "plus", "M12 5v14M5 12h14" },
            { "power", "M12 3v8 M7 6.5a8 8 0 1 0 10 0" },
            { "ram", "M3 7H21V16H3ZM7 10V13M12 10V13M17 10V13M6 16V19M10 16V19M14 16V19M18 16V19" },
            { "refresh", "M20 11a8 8 0 1 0 -0.7 4.5 M20.5 5v6h-6" },
            { "search", "M4 11A7 7 0 1 0 18 11A7 7 0 1 0 4 11Z M20 20l-4 -4" },
            { "settings", "M9 12A3 3 0 1 0 15 12A3 3 0 1 0 9 12Z M19.4 15a1.65 1.65 0 0 0 0.33 1.82l0.06 0.06a2 2 0 1 1 -2.83 2.83l-0.06 -0.06a1.65 1.65 0 0 0 -1.82 -0.33a1.65 1.65 0 0 0 -1 1.51V21a2 2 0 1 1 -4 0v-0.09A1.65 1.65 0 0 0 9 19.4a1.65 1.65 0 0 0 -1.82 0.33l-0.06 0.06a2 2 0 1 1 -2.83 -2.83l0.06 -0.06A1.65 1.65 0 0 0 4.68 15a1.65 1.65 0 0 0 -1.51 -1H3a2 2 0 1 1 0 -4h0.09A1.65 1.65 0 0 0 4.6 9a1.65 1.65 0 0 0 -0.33 -1.82l-0.06 -0.06a2 2 0 1 1 2.83 -2.83l0.06 0.06A1.65 1.65 0 0 0 9 4.68a1.65 1.65 0 0 0 1 -1.51V3a2 2 0 1 1 4 0v0.09a1.65 1.65 0 0 0 1 1.51a1.65 1.65 0 0 0 1.82 -0.33l0.06 -0.06a2 2 0 1 1 2.83 2.83l-0.06 0.06A1.65 1.65 0 0 0 19.4 9a1.65 1.65 0 0 0 1.51 1H21a2 2 0 1 1 0 4h-0.09a1.65 1.65 0 0 0 -1.51 1z" },
            { "shield", "M12 22s8 -4 8 -10V5l-8 -3l-8 3v7c0 6 8 10 8 10z" },
            { "sidebar", "M5 4H19A2 2 0 0 1 21 6V18A2 2 0 0 1 19 20H5A2 2 0 0 1 3 18V6A2 2 0 0 1 5 4ZM9 4V20" },
            { "ssd", "M6 3H18A2 2 0 0 1 20 5V19A2 2 0 0 1 18 21H6A2 2 0 0 1 4 19V5A2 2 0 0 1 6 3ZM12.8 7L9.5 12.3H14.3L11.2 17.2" },
            { "stop", "M7 7H17V17H7Z" },
            { "thermo", "M14 14.8V5A2 2 0 0 0 10 5V14.8A4 4 0 1 0 14 14.8ZM12 9V17" },
            { "trash", "M4 7h16M9 7V4h6v3M6.5 7l1 13h9l1 -13M10 11v5M14 11v5" },
            { "upload", "M21 15v4a2 2 0 0 1 -2 2H5a2 2 0 0 1 -2 -2v-4M7 8L12 3L17 8M12 3V15" },
            { "usb", "M9 3H15V8H9ZM7 8H17V18A3 3 0 0 1 14 21H10A3 3 0 0 1 7 18Z" },
            { "vibrate", "M8 5H16V19H8ZM4 9V15M20 9V15" },
            { "warn", "M12 4L2.8 19.5h18.4z M12 10v4.5M12 17h0.01" },
            { "x", "M6 6l12 12M18 6L6 18" },
        };

        static readonly Dictionary<int, string> Map = new Dictionary<int, string>
        {
            { 0xE700, "sidebar" }, { 0xE70D, "chevron" }, { 0xE70E, "chevup" }, { 0xE70F, "edit" }, { 0xE710, "plus" }, { 0xE713, "settings" },
            { 0xE72C, "refresh" }, { 0xE73E, "check" }, { 0xE74D, "trash" }, { 0xE753, "cloud" }, { 0xE765, "keyboard" }, { 0xE768, "play" },
            { 0xE774, "globe" }, { 0xE783, "errc" }, { 0xE790, "palette" }, { 0xE7BA, "warn" }, { 0xE7E7, "bell" }, { 0xE7E8, "power" },
            { 0xE7F4, "gpu" }, { 0xE7F8, "laptop" }, { 0xE7FC, "gamepad" }, { 0xE80F, "home" }, { 0xE814, "errc" }, { 0xE838, "folder" },
            { 0xE877, "vibrate" }, { 0xE88E, "usb" }, { 0xE895, "refresh" }, { 0xE896, "download" }, { 0xE898, "upload" }, { 0xE8A9, "grid" },
            { 0xE8B7, "folder" }, { 0xE8C8, "copy" }, { 0xE945, "ssd" }, { 0xE946, "info" }, { 0xE950, "chip" }, { 0xE962, "mouse" },
            { 0xE964, "ram" }, { 0xE9CA, "fan" }, { 0xE9D9, "chart" }, { 0xEA8F, "bell" }, { 0xEB51, "heart" }, { 0xEB90, "errc" },
            { 0xEBA7, "battery" }, { 0xEC61, "checkc" }, { 0xEDA2, "hdd" }, { 0xEEA0, "ram" },
        };

        /// <summary>Outline name for an icon: the name itself or a code of the icon font; null when unknown.</summary>
        public static string Name(string glyph)
        {
            if (string.IsNullOrEmpty(glyph)) return null;
            if (Data.ContainsKey(glyph)) return glyph;
            string n;
            return glyph.Length == 1 && Map.TryGetValue(glyph[0], out n) ? n : null;
        }

        static readonly Dictionary<string, Geometry> cache = new Dictionary<string, Geometry>();
        public static Geometry Geo(string name)
        {
            Geometry g;
            if (cache.TryGetValue(name, out g)) return g;
            string d;
            g = Geometry.Parse(Data.TryGetValue(name, out d) ? d : "M0 0");
            g.Freeze();
            return cache[name] = g;
        }
        /// <summary>Stroke width in units of the 24x24 grid: dots of "more" are thicker, big icons are thinner.</summary>
        public static double Weight(string name, double size) { return name == "more" ? 3.4 : size >= 30 ? 1.5 : size >= 19 ? 1.8 : 2; }
    }
}
