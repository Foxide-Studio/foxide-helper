using System;
using System.Windows;
using System.Windows.Media;
using FoxideDisk.Ui;
using Color = FoxideDisk.Ui.Color;
using RectangleF = System.Drawing.RectangleF;

namespace FoxideDisk
{
    /// <summary>Solid colours for the drawn views (charts, tables, cards). They follow the Fluent brushes of Fluent.Apply():
    /// theme of Windows (or the one chosen in Settings) and the system accent colour.</summary>
    public class Palette
    {
        public bool Dark;
        public Color Back, Sidebar, ListBack, Surface, Surface2, Inset, Border, Text, Muted;
        public Color Outline;
        public Color Accent, AccentHover, AccentText, Danger, Warning, Success, Info;
        public Color[] Series;
    }

    public interface IThemed { void ApplyTheme(); }
    public interface IAutoHeight { int HeightFor(int width); }

    public static class Theme
    {
        public static Palette P = new Palette();
        public static float Scale = 1f;          // WPF works in device-independent pixels: no manual DPI scaling
        public static float FontScale = 1f;
        public static Font Body, Small, Bold, Title, Subtitle, Big, Section, Mono, Caption;

        public static event EventHandler Changed;

        public static void Init(float ignored)
        {
            Body = new Font(Fluent.Ui, 14);
            Small = new Font(Fluent.Ui, 12);
            Caption = new Font(Fluent.Ui, 12);
            Bold = new Font(Fluent.Ui, 14, true);
            Section = new Font(Fluent.Ui, 14, true);
            Subtitle = new Font(Fluent.Ui, 14);
            Title = new Font(Fluent.Display, 20, true);
            Big = new Font(Fluent.Display, 22, true);
            Mono = new Font(Fluent.Mono, 13);
        }

        /// <summary>Icons: Graphics.Text draws the outlines of Glyphs.cs instead of the characters of this font. Sizes in the old code are points: 11 pt ≈ 14.7 px.</summary>
        public static Font Glyph(float pt)
        {
            Font f;
            if (!glyphs.TryGetValue(pt, out f)) glyphs[pt] = f = new Font(Fluent.Icons, Math.Round(pt * 4 / 3.0 * 2) / 2);
            return f;
        }
        static readonly System.Collections.Generic.Dictionary<float, Font> glyphs = new System.Collections.Generic.Dictionary<float, Font>();

        public static int Dp(int v) { return v; }
        public static float Dpf(float v) { return v; }

        public static bool SystemIsDark() { return Fluent.SystemDark(); }

        /// <summary>mode: 0 = system, 1 = light, 2 = dark</summary>
        public static void Set(int mode)
        {
            if (Application.Current != null) Fluent.Apply(mode == 2 ? "dark" : mode == 1 ? "light" : "system");
            else Fluent.Dark = mode == 2 || (mode == 0 && Fluent.SystemDark());
            Build();
            if (Changed != null) Changed(null, EventArgs.Empty);
        }

        static Color Solid(string key, Color under)
        {
            var b = Application.Current != null ? Application.Current.Resources[key] as SolidColorBrush : null;
            if (b == null) return under;
            return Over(b.Color, under);
        }
        /// <summary>Alpha-blends a translucent Fluent colour over an opaque background.</summary>
        public static Color Over(Color top, Color under)
        {
            double a = top.A / 255.0;
            return Color.FromArgb(255, (int)Math.Round(under.R + (top.R - under.R) * a), (int)Math.Round(under.G + (top.G - under.G) * a), (int)Math.Round(under.B + (top.B - under.B) * a));
        }
        static Color H(uint argb) { return Color.FromArgb(argb); }

        /// <summary>Recomputes the palette from the Fluent brushes (call after Fluent.Apply).</summary>
        public static void Build()
        {
            bool dark = Fluent.Dark;
            var p = new Palette { Dark = dark };
            p.Back = Solid("B.Back", dark ? H(0xFF161618) : H(0xFFF2F2F7));
            p.Sidebar = Solid("B.Side", p.Back);
            p.ListBack = p.Back;
            p.Surface = Solid("B.Card", p.Back);
            p.Inset = Solid("B.Inset", p.Surface);            // tiles and fields inside a card
            p.Surface2 = Solid("B.Fill", p.Surface);          // tracks, chips
            p.Border = Solid("B.Sep", p.Surface);             // hairlines inside cards
            p.Outline = Solid("B.Fill2", p.Surface);
            p.Text = Solid("B.Text", p.Surface);
            p.Muted = Solid("B.Text2", p.Surface);
            p.Accent = Solid("B.Btn", p.Surface);
            p.AccentHover = Solid("B.Acc", p.Surface);
            p.AccentText = H(0xFFFFFFFF);
            p.Danger = Solid("B.Bad", p.Surface);
            p.Warning = Solid("B.Warn", p.Surface);
            p.Success = Solid("B.Ok", p.Surface);
            p.Info = p.AccentHover;
            p.Series = dark
                ? new[] { p.AccentHover, H(0xFF64B5FF), H(0xFF30D158), H(0xFFC58BF2), H(0xFFFF6961) }
                : new[] { p.AccentHover, H(0xFF0A6ED1), H(0xFF1F7D36), H(0xFF8944AB), H(0xFFC9201A) };
            P = p;
        }

        /// <summary>Opaque colour under an element: the card it sits in, else the content layer.</summary>
        public static Color BackOf(DependencyObject d)
        {
            for (var x = d == null ? null : VisualTreeHelper.GetParent(d); x != null; x = VisualTreeHelper.GetParent(x))
            {
                var s = x as Stack;
                if (s != null && s.Card) return P.Surface;
            }
            return P.ListBack;
        }

        public static Color Mix(Color a, Color b, float t)
        {
            return Color.FromArgb(255, (int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
        }

        public static GraphicsPath Round(RectangleF r, float rad)
        {
            var p = new GraphicsPath();
            float d = Math.Min(rad * 2, Math.Min(r.Width, r.Height));
            if (d <= 0.5f) { p.AddRectangle(r); return p; }
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        static Rect WR(RectangleF r) { return new Rect(r.X, r.Y, Math.Max(0, r.Width), Math.Max(0, r.Height)); }

        public static void FillRound(Graphics g, Color c, RectangleF r, float rad)
        {
            if (r.Width <= 0 || r.Height <= 0) return;
            rad = Math.Min(rad, Math.Min(r.Width, r.Height) / 2);
            g.Dc.DrawRoundedRectangle(c.Brush(), null, WR(r), rad, rad);
        }

        public static void DrawRound(Graphics g, Color c, RectangleF r, float rad)
        {
            if (r.Width <= 0 || r.Height <= 0) return;
            rad = Math.Min(rad, Math.Min(r.Width, r.Height) / 2);
            var pen = new System.Windows.Media.Pen(c.Brush(), 1); pen.Freeze();
            g.Dc.DrawRoundedRectangle(null, pen, WR(r), rad, rad);
        }

        public static void Apply(DependencyObject root) { Refresh(root); }

        /// <summary>Repaints every drawn view below the element (after a theme or accent change).</summary>
        public static void Refresh(DependencyObject root)
        {
            if (root == null) return;
            var t = root as IThemed; if (t != null) t.ApplyTheme();
            var u = root as UIElement; if (u != null) u.InvalidateVisual();
            int n = 0;
            try { n = VisualTreeHelper.GetChildrenCount(root); } catch { }
            for (int i = 0; i < n; i++) Refresh(VisualTreeHelper.GetChild(root, i));
        }
    }
}
