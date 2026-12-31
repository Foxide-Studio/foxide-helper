using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using Rectangle = System.Drawing.Rectangle;
using RectangleF = System.Drawing.RectangleF;
using PointF = System.Drawing.PointF;
using Point = System.Drawing.Point;
using Size = System.Drawing.Size;
using WColor = System.Windows.Media.Color;
using WPoint = System.Windows.Point;

// GDI+-like drawing over a WPF DrawingContext. The views of Foxide Helper were written for WinForms (System.Drawing);
// these small types keep their drawing code nearly unchanged while the window itself is WPF (Fluent styles of Foxide Agent).
namespace FoxideDisk.Ui
{
    /// <summary>Colour with the System.Drawing surface (FromArgb, White, Empty…) that converts to a WPF colour.</summary>
    public struct Color : IEquatable<Color>
    {
        readonly WColor c; readonly bool set;
        public Color(WColor w) { c = w; set = true; }
        public byte A { get { return c.A; } }
        public byte R { get { return c.R; } }
        public byte G { get { return c.G; } }
        public byte B { get { return c.B; } }
        public bool IsEmpty { get { return !set; } }
        public WColor W { get { return c; } }
        static byte B8(int v) { return (byte)Math.Max(0, Math.Min(255, v)); }
        public static Color FromArgb(int a, int r, int g, int b) { return new Color(WColor.FromArgb(B8(a), B8(r), B8(g), B8(b))); }
        public static Color FromArgb(int r, int g, int b) { return FromArgb(255, r, g, b); }
        public static Color FromArgb(int a, Color baseColor) { return FromArgb(a, baseColor.R, baseColor.G, baseColor.B); }
        public static Color FromArgb(uint argb) { return FromArgb((int)(argb >> 24), (int)((argb >> 16) & 255), (int)((argb >> 8) & 255), (int)(argb & 255)); }
        public static Color FromHtml(string hex)
        {
            hex = hex.TrimStart('#');
            uint v = uint.Parse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            return hex.Length <= 6 ? FromArgb(0xFF000000u | v) : FromArgb(v);
        }
        public static readonly Color Empty = new Color();
        public static Color White { get { return FromArgb(255, 255, 255, 255); } }
        public static Color Black { get { return FromArgb(255, 0, 0, 0); } }
        public static Color Transparent { get { return FromArgb(0, 255, 255, 255); } }
        public static implicit operator WColor(Color x) { return x.c; }
        public static implicit operator Color(WColor x) { return new Color(x); }
        public bool Equals(Color o) { return o.set == set && o.c == c; }
        public override bool Equals(object o) { return o is Color && Equals((Color)o); }
        public override int GetHashCode() { return c.GetHashCode(); }
        public static bool operator ==(Color a, Color b) { return a.Equals(b); }
        public static bool operator !=(Color a, Color b) { return !a.Equals(b); }
        public SolidColorBrush Brush() { var b = new SolidColorBrush(c); b.Freeze(); return b; }
        public override string ToString() { return c.ToString(); }
    }

    public enum DashStyle { Solid, Dash, Dot, DashDot }
    public enum LineJoin { Miter, Round, Bevel }
    public enum LineCap { Flat, Round, Square }
    public enum SmoothingMode { Default, AntiAlias, HighQuality, None }
    public enum PixelOffsetMode { Default, HighQuality, Half, None }

    public abstract class Brush : IDisposable
    {
        public abstract System.Windows.Media.Brush W(RectangleF hint);
        public void Dispose() { }
    }

    public class SolidBrush : Brush
    {
        public Color Color;
        public SolidBrush(Color c) { Color = c; }
        public override System.Windows.Media.Brush W(RectangleF hint) { return Color.Brush(); }
    }

    public class ColorBlend { public Color[] Colors; public float[] Positions; }

    public class LinearGradientBrush : Brush
    {
        readonly RectangleF r; readonly Color a, b; readonly float angle;
        public ColorBlend InterpolationColors;
        public LinearGradientBrush(RectangleF rect, Color c1, Color c2, float angleDeg) { r = rect; a = c1; b = c2; angle = angleDeg; }
        public override System.Windows.Media.Brush W(RectangleF hint)
        {
            double rad = angle * Math.PI / 180;
            double cx = r.X + r.Width / 2.0, cy = r.Y + r.Height / 2.0;
            double dx = Math.Cos(rad), dy = Math.Sin(rad);
            double half = Math.Abs(r.Width / 2.0 * dx) + Math.Abs(r.Height / 2.0 * dy);
            var g = new System.Windows.Media.LinearGradientBrush { MappingMode = BrushMappingMode.Absolute,
                StartPoint = new WPoint(cx - dx * half, cy - dy * half), EndPoint = new WPoint(cx + dx * half, cy + dy * half) };
            if (InterpolationColors != null)
                for (int i = 0; i < InterpolationColors.Colors.Length; i++) g.GradientStops.Add(new GradientStop(InterpolationColors.Colors[i], InterpolationColors.Positions[i]));
            else { g.GradientStops.Add(new GradientStop(a, 0)); g.GradientStops.Add(new GradientStop(b, 1)); }
            g.Freeze();
            return g;
        }
    }

    public class Pen : IDisposable
    {
        public Color Color; public float Width;
        public DashStyle DashStyle = DashStyle.Solid;
        public LineJoin LineJoin = LineJoin.Miter;
        public LineCap StartCap = LineCap.Flat, EndCap = LineCap.Flat;
        public Pen(Color c, float width = 1f) { Color = c; Width = width; }
        public void Dispose() { }
        static PenLineCap Cap(LineCap c) { return c == LineCap.Round ? PenLineCap.Round : c == LineCap.Square ? PenLineCap.Square : PenLineCap.Flat; }
        public System.Windows.Media.Pen W()
        {
            var p = new System.Windows.Media.Pen(Color.Brush(), Width)
            {
                LineJoin = LineJoin == LineJoin.Round ? PenLineJoin.Round : LineJoin == LineJoin.Bevel ? PenLineJoin.Bevel : PenLineJoin.Miter,
                StartLineCap = Cap(StartCap), EndLineCap = Cap(EndCap),
            };
            if (DashStyle == DashStyle.Dash) p.DashStyle = new System.Windows.Media.DashStyle(new double[] { 4, 3 }, 0);
            else if (DashStyle == DashStyle.Dot) p.DashStyle = new System.Windows.Media.DashStyle(new double[] { 1, 2 }, 0);
            else if (DashStyle == DashStyle.DashDot) p.DashStyle = new System.Windows.Media.DashStyle(new double[] { 4, 2, 1, 2 }, 0);
            p.Freeze();
            return p;
        }
    }

    /// <summary>Path built like a GDI+ GraphicsPath (arcs, lines, figures) — turned into a WPF geometry.</summary>
    public class GraphicsPath : IDisposable
    {
        readonly List<List<WPoint>> polys = new List<List<WPoint>>();
        readonly List<bool> closed = new List<bool>();
        List<WPoint> cur;
        public void Dispose() { }
        List<WPoint> Cur() { if (cur == null) { cur = new List<WPoint>(); polys.Add(cur); closed.Add(false); } return cur; }
        public void AddLine(PointF a, PointF b) { var c = Cur(); c.Add(new WPoint(a.X, a.Y)); c.Add(new WPoint(b.X, b.Y)); }
        public void AddLine(float x1, float y1, float x2, float y2) { AddLine(new PointF(x1, y1), new PointF(x2, y2)); }
        public void AddLines(PointF[] pts) { var c = Cur(); foreach (var p in pts) c.Add(new WPoint(p.X, p.Y)); }
        /// <summary>Elliptic arc, angles in degrees clockwise from +X (GDI+ convention); approximated by short segments.</summary>
        public void AddArc(float x, float y, float w, float h, float start, float sweep)
        {
            var c = Cur();
            int n = Math.Max(2, (int)Math.Ceiling(Math.Abs(sweep) / 6));
            double cx = x + w / 2.0, cy = y + h / 2.0;
            for (int i = 0; i <= n; i++)
            {
                double a = (start + sweep * i / n) * Math.PI / 180;
                c.Add(new WPoint(cx + w / 2.0 * Math.Cos(a), cy + h / 2.0 * Math.Sin(a)));
            }
        }
        public void AddArc(RectangleF r, float start, float sweep) { AddArc(r.X, r.Y, r.Width, r.Height, start, sweep); }
        public void AddRectangle(RectangleF r)
        {
            CloseFigure();
            AddLines(new[] { new PointF(r.X, r.Y), new PointF(r.Right, r.Y), new PointF(r.Right, r.Bottom), new PointF(r.X, r.Bottom) });
            CloseFigure();
        }
        public void AddEllipse(RectangleF r) { CloseFigure(); AddArc(r, 0, 360); CloseFigure(); }
        public void AddPolygon(PointF[] pts) { CloseFigure(); AddLines(pts); CloseFigure(); }
        public void CloseFigure() { if (cur != null) { closed[polys.Count - 1] = true; cur = null; } }
        public void StartFigure() { cur = null; }
        public Geometry Geometry(bool filled)
        {
            var g = new StreamGeometry();
            using (var ctx = g.Open())
                for (int i = 0; i < polys.Count; i++)
                {
                    var p = polys[i];
                    if (p.Count == 0) continue;
                    ctx.BeginFigure(p[0], filled, closed[i] || filled);
                    if (p.Count > 1) ctx.PolyLineTo(p.GetRange(1, p.Count - 1), true, true);
                }
            g.Freeze();
            return g;
        }
    }

    /// <summary>Font of the drawn views: size in device-independent pixels.</summary>
    public class Font
    {
        public readonly FontFamily Family; public readonly double Px; public readonly FontWeight Weight;
        Typeface face;
        public Font(FontFamily family, double px, bool semibold = false) { Family = family; Px = px; Weight = semibold ? FontWeights.SemiBold : FontWeights.Normal; }
        public Typeface Face { get { return face ?? (face = new Typeface(Family, FontStyles.Normal, Weight, FontStretches.Normal)); } }
        public float Size { get { return (float)Px; } }
    }

    [Flags]
    public enum TextFormatFlags
    {
        Default = 0, Left = 0, Top = 0,
        HorizontalCenter = 1, Right = 2, VerticalCenter = 4, Bottom = 8,
        WordBreak = 16, SingleLine = 32, EndEllipsis = 64, NoPadding = 128, NoPrefix = 256, WordEllipsis = 512,
    }

    public static class TextRenderer
    {
        public static double PixelsPerDip = 1.0;

        static FormattedText Fmt(string s, Font f, Color c, double maxW, TextFormatFlags fl)
        {
            var ft = new FormattedText(s ?? "", CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, f.Face, f.Px,
                c.IsEmpty ? Brushes.Black : c.Brush(), PixelsPerDip);
            bool single = (fl & TextFormatFlags.SingleLine) != 0 || (fl & TextFormatFlags.WordBreak) == 0;
            if (maxW > 0 && !double.IsInfinity(maxW)) ft.MaxTextWidth = Math.Max(1, maxW);
            if (single)
            {
                ft.MaxLineCount = 1;
                if ((fl & (TextFormatFlags.EndEllipsis | TextFormatFlags.WordEllipsis)) != 0 || maxW > 0) ft.Trimming = TextTrimming.CharacterEllipsis;
            }
            if ((fl & TextFormatFlags.HorizontalCenter) != 0) ft.TextAlignment = TextAlignment.Center;
            else if ((fl & TextFormatFlags.Right) != 0) ft.TextAlignment = TextAlignment.Right;
            return ft;
        }

        public static Size MeasureText(string s, Font f)
        {
            if (string.IsNullOrEmpty(s)) return new Size(0, (int)Math.Ceiling(f.Px * 1.33));
            var ft = Fmt(s, f, Color.Black, 0, TextFormatFlags.SingleLine);
            return new Size((int)Math.Ceiling(ft.WidthIncludingTrailingWhitespace), (int)Math.Ceiling(ft.Height));
        }
        public static Size MeasureText(string s, Font f, Size proposed, TextFormatFlags fl)
        {
            if (string.IsNullOrEmpty(s)) return new Size(0, (int)Math.Ceiling(f.Px * 1.33));
            bool wrap = (fl & TextFormatFlags.WordBreak) != 0 && (fl & TextFormatFlags.SingleLine) == 0;
            var ft = Fmt(s, f, Color.Black, wrap && proposed.Width > 0 && proposed.Width < 100000 ? proposed.Width : 0, wrap ? TextFormatFlags.WordBreak : TextFormatFlags.SingleLine);
            return new Size((int)Math.Ceiling(wrap ? ft.Width : ft.WidthIncludingTrailingWhitespace), (int)Math.Ceiling(ft.Height));
        }
        public static Size MeasureText(Graphics g, string s, Font f, Size proposed, TextFormatFlags fl) { return MeasureText(s, f, proposed, fl); }
        public static Size MeasureText(Graphics g, string s, Font f) { return MeasureText(s, f); }

        public static void DrawText(Graphics g, string s, Font f, Rectangle r, Color c, TextFormatFlags fl) { g.Text(s, f, r, c, fl); }
        public static void DrawText(Graphics g, string s, Font f, Point p, Color c) { g.Text(s, f, new Rectangle(p.X, p.Y, 100000, 100000), c, TextFormatFlags.SingleLine); }

        /// <summary>Outline icon of Glyphs.cs, size x size, placed in r by the alignment flags.</summary>
        public static void DrawIcon(DrawingContext dc, string name, double size, RectangleF r, Color c, TextFormatFlags fl)
        {
            double x = (fl & TextFormatFlags.HorizontalCenter) != 0 ? r.X + (r.Width - size) / 2 : (fl & TextFormatFlags.Right) != 0 ? r.Right - size : r.X;
            double y = (fl & TextFormatFlags.VerticalCenter) != 0 ? r.Y + (r.Height - size) / 2 : r.Y;
            var pen = new System.Windows.Media.Pen(c.Brush(), Glyphs.Weight(name, size)) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
            pen.Freeze();
            var m = new MatrixTransform(size / 24, 0, 0, size / 24, x, y); m.Freeze();
            dc.PushTransform(m); dc.DrawGeometry(null, pen, Glyphs.Geo(name)); dc.Pop();
        }

        internal static void Draw(DrawingContext dc, string s, Font f, RectangleF r, Color c, TextFormatFlags fl)
        {
            if (string.IsNullOrEmpty(s) || r.Width <= 0) return;
            string icon = f.Family == Fluent.Icons ? Glyphs.Name(s) : null;
            if (icon != null) { DrawIcon(dc, icon, f.Px * 1.15, r, c, fl); return; }
            var ft = Fmt(s, f, c, r.Width, fl);
            if ((fl & TextFormatFlags.WordBreak) != 0 && (fl & TextFormatFlags.SingleLine) == 0 && r.Height > 0 && r.Height < 100000)
            {
                ft.MaxTextHeight = Math.Max(f.Px * 1.4, r.Height + 1);
                if ((fl & TextFormatFlags.EndEllipsis) != 0) ft.Trimming = TextTrimming.CharacterEllipsis;
            }
            double y = r.Y;
            if ((fl & TextFormatFlags.VerticalCenter) != 0) y = r.Y + (r.Height - ft.Height) / 2;
            else if ((fl & TextFormatFlags.Bottom) != 0) y = r.Bottom - ft.Height;
            dc.DrawText(ft, new WPoint(r.X, Math.Round(y * 2) / 2));
        }
    }

    /// <summary>The part of System.Drawing.Graphics the views use, drawing into a WPF DrawingContext.</summary>
    public class Graphics
    {
        public readonly DrawingContext Dc;
        public readonly double W, H;
        int depth;
        public SmoothingMode SmoothingMode { get; set; }
        public PixelOffsetMode PixelOffsetMode { get; set; }
        public Graphics(DrawingContext dc, double w, double h) { Dc = dc; W = w; H = h; }

        static Rect R(float x, float y, float w, float h) { return new Rect(x, y, Math.Max(0, w), Math.Max(0, h)); }
        static Rect R(RectangleF r) { return R(r.X, r.Y, r.Width, r.Height); }

        public void Clear(Color c) { Dc.DrawRectangle(c.Brush(), null, new Rect(0, 0, W, H)); }
        public void FillRectangle(Brush b, float x, float y, float w, float h) { Dc.DrawRectangle(b.W(new RectangleF(x, y, w, h)), null, R(x, y, w, h)); }
        public void FillRectangle(Brush b, RectangleF r) { FillRectangle(b, r.X, r.Y, r.Width, r.Height); }
        public void FillRectangle(Brush b, Rectangle r) { FillRectangle(b, r.X, r.Y, r.Width, r.Height); }
        public void DrawRectangle(Pen p, float x, float y, float w, float h) { Dc.DrawRectangle(null, p.W(), R(x + .5f, y + .5f, w, h)); }
        public void DrawRectangle(Pen p, Rectangle r) { DrawRectangle(p, r.X, r.Y, r.Width, r.Height); }
        public void DrawRectangle(Pen p, RectangleF r) { DrawRectangle(p, r.X, r.Y, r.Width, r.Height); }
        public void DrawLine(Pen p, float x1, float y1, float x2, float y2)
        {
            // 1-px lines on pixel centres stay crisp
            if (p.Width <= 1.01f) { if (x1 == x2) { x1 += .5f; x2 += .5f; } if (y1 == y2) { y1 += .5f; y2 += .5f; } }
            Dc.DrawLine(p.W(), new WPoint(x1, y1), new WPoint(x2, y2));
        }
        public void DrawLine(Pen p, PointF a, PointF b) { DrawLine(p, a.X, a.Y, b.X, b.Y); }
        public void DrawLine(Pen p, Point a, Point b) { DrawLine(p, a.X, a.Y, b.X, b.Y); }
        public void FillEllipse(Brush b, float x, float y, float w, float h) { Dc.DrawEllipse(b.W(new RectangleF(x, y, w, h)), null, new WPoint(x + w / 2, y + h / 2), w / 2, h / 2); }
        public void FillEllipse(Brush b, RectangleF r) { FillEllipse(b, r.X, r.Y, r.Width, r.Height); }
        public void FillEllipse(Brush b, Rectangle r) { FillEllipse(b, r.X, r.Y, r.Width, r.Height); }
        public void DrawEllipse(Pen p, float x, float y, float w, float h) { Dc.DrawEllipse(null, p.W(), new WPoint(x + w / 2, y + h / 2), w / 2, h / 2); }
        public void DrawEllipse(Pen p, RectangleF r) { DrawEllipse(p, r.X, r.Y, r.Width, r.Height); }
        public void DrawArc(Pen p, RectangleF r, float start, float sweep)
        {
            if (Math.Abs(sweep) < 0.01f) return;
            var gp = new GraphicsPath(); gp.AddArc(r, start, sweep);
            Dc.DrawGeometry(null, p.W(), gp.Geometry(false));
        }
        public void DrawArc(Pen p, float x, float y, float w, float h, float start, float sweep) { DrawArc(p, new RectangleF(x, y, w, h), start, sweep); }
        public void FillPolygon(Brush b, PointF[] pts)
        {
            if (pts.Length < 3) return;
            var gp = new GraphicsPath(); gp.AddPolygon(pts);
            Dc.DrawGeometry(b.W(Bounds(pts)), null, gp.Geometry(true));
        }
        public void FillPolygon(Brush b, Point[] pts) { FillPolygon(b, Array.ConvertAll(pts, p => new PointF(p.X, p.Y))); }
        public void DrawPolygon(Pen p, PointF[] pts) { var gp = new GraphicsPath(); gp.AddPolygon(pts); Dc.DrawGeometry(null, p.W(), gp.Geometry(false)); }
        public void DrawLines(Pen p, PointF[] pts)
        {
            if (pts.Length < 2) return;
            var gp = new GraphicsPath(); gp.AddLines(pts);
            Dc.DrawGeometry(null, p.W(), gp.Geometry(false));
        }
        public void FillPath(Brush b, GraphicsPath gp) { Dc.DrawGeometry(b.W(new RectangleF(0, 0, (float)W, (float)H)), null, gp.Geometry(true)); }
        public void DrawPath(Pen p, GraphicsPath gp) { Dc.DrawGeometry(null, p.W(), gp.Geometry(false)); }
        public void DrawImage(ImageSource img, float x, float y, float w, float h) { Dc.DrawImage(img, R(x, y, w, h)); }
        public void DrawImage(ImageSource img, RectangleF r) { DrawImage(img, r.X, r.Y, r.Width, r.Height); }
        public void Text(string s, Font f, RectangleF r, Color c, TextFormatFlags fl) { TextRenderer.Draw(Dc, s, f, r, c, fl); }

        static RectangleF Bounds(PointF[] pts)
        {
            float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue;
            foreach (var p in pts) { x0 = Math.Min(x0, p.X); y0 = Math.Min(y0, p.Y); x1 = Math.Max(x1, p.X); y1 = Math.Max(y1, p.Y); }
            return new RectangleF(x0, y0, x1 - x0, y1 - y0);
        }

        // ---- clip / transform: a stack of pushed states; reading Clip remembers the depth, assigning it back pops to it
        public object Clip { get { return depth; } set { int d = value is int ? (int)value : 0; while (depth > d) { Dc.Pop(); depth--; } } }
        public void SetClip(GraphicsPath gp) { Dc.PushClip(gp.Geometry(true)); depth++; }
        public void SetClip(RectangleF r) { Dc.PushClip(new RectangleGeometry(R(r))); depth++; }
        public void SetClip(Rectangle r) { SetClip(new RectangleF(r.X, r.Y, r.Width, r.Height)); }
        public void ResetClip() { Clip = 0; }
        public object Save() { return depth; }
        public void Restore(object state) { Clip = state; }
        public void TranslateTransform(float dx, float dy) { Dc.PushTransform(new TranslateTransform(dx, dy)); depth++; }
        public void RotateTransform(float deg) { Dc.PushTransform(new RotateTransform(deg)); depth++; }
        public void ScaleTransform(float sx, float sy) { Dc.PushTransform(new ScaleTransform(sx, sy)); depth++; }
        public void ResetTransform() { Clip = 0; }
        public void PushOpacity(double o) { Dc.PushOpacity(o); depth++; }
        internal void End() { Clip = 0; }
    }

    public class PaintEventArgs : EventArgs
    {
        public readonly Graphics Graphics; public readonly Rectangle ClipRectangle;
        public PaintEventArgs(Graphics g, Rectangle clip) { Graphics = g; ClipRectangle = clip; }
    }
}
