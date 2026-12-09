using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using FoxideDisk.Ui;
using Color = FoxideDisk.Ui.Color;
using Rectangle = System.Drawing.Rectangle;
using RectangleF = System.Drawing.RectangleF;
using Point = System.Drawing.Point;
using PointF = System.Drawing.PointF;
using Size = System.Drawing.Size;
using Control = System.Windows.FrameworkElement;

namespace FoxideDisk
{
    /// <summary>Settings of one controllable fan: automatic (chip / driver), fixed speed or a "temperature → %" curve.</summary>
    public class FanCfg
    {
        public string Mode = "auto";            // auto | fixed | curve
        public int Pct = 60;                    // fixed speed
        public string Src = "cpu";              // cpu | gpu | max | ram | b:<board sensor name>
        public int Min = 0;                     // the curve never goes below this
        public List<int[]> Curve = FanCurves.Preset("balanced");

        public FanCfg Clone()
        {
            return new FanCfg { Mode = Mode, Pct = Pct, Src = Src, Min = Min, Curve = Curve.Select(p => new[] { p[0], p[1] }).ToList() };
        }
    }

    /// <summary>
    /// Fan curves (the same mechanics as the fLink node agent): every sensor poll the program reads the chosen temperature
    /// and sets the fan speed from the curve — spin-up is fast (up to +20 % per step), slow-down is smooth (−4 % per step),
    /// cooling by less than 3 °C does not lower the speed, an unreadable sensor means 100 %. Settings are kept in
    /// settings.ini (Settings.FanCurves); control works while the program is open (also when it sits in the tray).
    /// </summary>
    public static class FanCurves
    {
        public const int StepUp = 20, StepDown = 4;
        public const double Hyst = 3.0;
        public const int TMin = 20, TMax = 100;
        public static readonly object Sync = new object();
        static readonly Dictionary<string, FanCfg> cfg = new Dictionary<string, FanCfg>();
        static bool loaded;

        public static List<int[]> Preset(string name)
        {
            int[][] p;
            switch (name)
            {
                case "quiet": p = new[] { new[] { 45, 20 }, new[] { 60, 35 }, new[] { 70, 55 }, new[] { 80, 80 }, new[] { 88, 100 } }; break;
                case "cool": p = new[] { new[] { 35, 35 }, new[] { 50, 55 }, new[] { 60, 75 }, new[] { 70, 95 }, new[] { 75, 100 } }; break;
                default: p = new[] { new[] { 40, 25 }, new[] { 55, 40 }, new[] { 65, 60 }, new[] { 75, 85 }, new[] { 82, 100 } }; break;
            }
            return p.ToList();
        }

        /// <summary>Speed for a temperature: linear between points, flat before the first and after the last one.</summary>
        public static int At(List<int[]> pts, double t)
        {
            if (pts == null || pts.Count == 0) return 100;
            if (t <= pts[0][0]) return pts[0][1];
            for (int i = 1; i < pts.Count; i++)
            {
                if (t <= pts[i][0])
                {
                    var a = pts[i - 1]; var b = pts[i];
                    double k = b[0] > a[0] ? (t - a[0]) / (b[0] - a[0]) : 1;
                    return (int)Math.Round(a[1] + (b[1] - a[1]) * k);
                }
            }
            return pts[pts.Count - 1][1];
        }

        static void Load()
        {
            if (loaded) return;
            loaded = true;
            string src = Settings.FanCurves ?? "";
            if (Demo.On) src = "board.0#curve#60#cpu#30#35:35,50:55,60:75,70:95,75:100;board.1#fixed#45#cpu#0#40:25,55:40,65:60,75:85,82:100";
            foreach (var e in src.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var f = e.Split('#');
                if (f.Length < 6) continue;
                try
                {
                    var c = new FanCfg
                    {
                        Mode = f[1] == "fixed" || f[1] == "curve" ? f[1] : "auto",
                        Pct = Clamp(int.Parse(f[2], CultureInfo.InvariantCulture), 20, 100),
                        Src = Uri.UnescapeDataString(f[3]),
                        Min = Clamp(int.Parse(f[4], CultureInfo.InvariantCulture), 0, 100),
                    };
                    var pts = new List<int[]>();
                    foreach (var q in f[5].Split(','))
                    {
                        var tp = q.Split(':');
                        int t, p;
                        if (tp.Length == 2 && int.TryParse(tp[0], out t) && int.TryParse(tp[1], out p)) pts.Add(new[] { Clamp(t, 0, 110), Clamp(p, 0, 100) });
                    }
                    if (pts.Count >= 2) c.Curve = pts.OrderBy(p => p[0]).ToList();
                    cfg[f[0]] = c;
                }
                catch { }
            }
        }

        static void Save()
        {
            Settings.FanCurves = string.Join(";", cfg
                .Select(kv => kv.Key + "#" + kv.Value.Mode + "#" + kv.Value.Pct + "#" + Uri.EscapeDataString(kv.Value.Src ?? "cpu") + "#" + kv.Value.Min + "#" +
                              string.Join(",", kv.Value.Curve.Select(p => p[0] + ":" + p[1]).ToArray())).ToArray());
            if (!Demo.On) Settings.Save();
        }

        public static FanCfg Get(string key)
        {
            lock (Sync) { Load(); FanCfg c; return cfg.TryGetValue(key, out c) ? c.Clone() : new FanCfg(); }
        }

        public static void Set(string key, FanCfg c)
        {
            lock (Sync) { Load(); cfg[key] = c.Clone(); Save(); }
        }

        public static Dictionary<string, FanCfg> Snapshot()
        {
            lock (Sync) { Load(); return cfg.ToDictionary(kv => kv.Key, kv => kv.Value.Clone()); }
        }

        public static bool AnyManual { get { lock (Sync) { Load(); return cfg.Values.Any(c => c.Mode != "auto"); } } }

        static int Clamp(int v, int lo, int hi) { return Math.Max(lo, Math.Min(hi, v)); }
    }

    /// <summary>
    /// Curve editor: X — temperature 20…100 °C, Y — speed 0…100 %. Drag points with the mouse; double-click on the empty
    /// field adds a point, double-click (or right-click) on a point removes it. The current temperature is a dashed line.
    /// The curve stays non-decreasing and its last point is at least 80 %.
    /// </summary>
    public class FanCurveEditor : FxControl
    {
        public List<int[]> Points = FanCurves.Preset("balanced");
        public double? Temp;                    // current sensor reading
        public int? Target;                     // speed the program has set
        public event EventHandler CurveChanged; // after a drag / add / remove
        int drag = -1, hot = -1;

        public FanCurveEditor() { Height = Theme.Dp(230); SetStyle(ControlStyles.Selectable, false); }

        RectangleF Plot
        {
            get
            {
                float l = Theme.Dpf(40), r = Theme.Dpf(14), t = Theme.Dpf(12), b = Theme.Dpf(26);
                return new RectangleF(l, t, Math.Max(10, Width - l - r), Math.Max(10, Height - t - b));
            }
        }
        PointF XY(double t, double p)
        {
            var r = Plot;
            t = Math.Max(FanCurves.TMin, Math.Min(FanCurves.TMax, t));
            return new PointF(r.X + (float)((t - FanCurves.TMin) / (FanCurves.TMax - FanCurves.TMin)) * r.Width, r.Y + (float)(1 - p / 100.0) * r.Height);
        }
        void TP(Point m, out int t, out int p)
        {
            var r = Plot;
            t = (int)Math.Round(FanCurves.TMin + (m.X - r.X) / r.Width * (FanCurves.TMax - FanCurves.TMin));
            p = (int)Math.Round((1 - (m.Y - r.Y) / r.Height) * 100 / 5.0) * 5;
            t = Math.Max(0, Math.Min(110, t)); p = Math.Max(0, Math.Min(100, p));
        }
        int Hit(Point m)
        {
            float rr = Theme.Dpf(11);
            for (int i = Points.Count - 1; i >= 0; i--)
            {
                var c = XY(Points[i][0], Points[i][1]);
                if (Math.Abs(c.X - m.X) <= rr && Math.Abs(c.Y - m.Y) <= rr) return i;
            }
            return -1;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            int i = Hit(e.Location);
            if (e.Button == MouseButtons.Right && i >= 0) { Remove(i); return; }
            if (e.Button == MouseButtons.Left && i >= 0) { drag = i; Capture = true; Invalidate(); }
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (drag < 0)
            {
                int h = Hit(e.Location);
                if (h != hot) { hot = h; Cursor = h >= 0 ? Cursors.Hand : Cursors.Default; Invalidate(); }
                return;
            }
            int t, p; TP(e.Location, out t, out p);
            int lo = drag > 0 ? Points[drag - 1][0] + 1 : 0, hi = drag < Points.Count - 1 ? Points[drag + 1][0] - 1 : 110;
            int plo = drag > 0 ? Points[drag - 1][1] : 0, phi = drag < Points.Count - 1 ? Points[drag + 1][1] : 100;
            if (drag == Points.Count - 1) plo = Math.Max(plo, 80);
            Points[drag] = new[] { Math.Max(lo, Math.Min(hi, t)), Math.Max(plo, Math.Min(phi, p)) };
            Invalidate();
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (drag < 0) return;
            drag = -1; Capture = false; Invalidate();
            if (CurveChanged != null) CurveChanged(this, EventArgs.Empty);
        }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); if (hot >= 0) { hot = -1; Invalidate(); } }
        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            if (e.Button != MouseButtons.Left) return;
            int i = Hit(e.Location);
            if (i >= 0) { Remove(i); return; }
            if (Points.Count >= 10) return;
            int t, p; TP(e.Location, out t, out p);
            if (Points.Any(q => q[0] == t)) return;
            int at = Points.Count(q => q[0] < t);
            int plo = at > 0 ? Points[at - 1][1] : 0, phi = at < Points.Count ? Points[at][1] : 100;
            if (at == Points.Count) plo = Math.Max(plo, 80);
            Points.Insert(at, new[] { t, Math.Max(plo, Math.Min(phi, p)) });
            Invalidate();
            if (CurveChanged != null) CurveChanged(this, EventArgs.Empty);
        }
        void Remove(int i)
        {
            if (Points.Count <= 2) return;
            Points.RemoveAt(i);
            var last = Points[Points.Count - 1];
            if (last[1] < 80) Points[Points.Count - 1] = new[] { last[0], 80 };
            hot = -1; Invalidate();
            if (CurveChanged != null) CurveChanged(this, EventArgs.Empty);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = Prep(e); var P = Theme.P;
            var r = Plot;
            Color grid = Theme.Mix(BackColor, P.Text, P.Dark ? .10f : .09f);
            using (var pen = new Pen(grid))
            {
                for (int p = 0; p <= 100; p += 25)
                {
                    var a = XY(FanCurves.TMin, p);
                    g.DrawLine(pen, r.X, a.Y, r.Right, a.Y);
                    DrawT(g, p + "%", Theme.Small, new Rectangle(0, (int)a.Y - Theme.Dp(8), (int)r.X - Theme.Dp(6), Theme.Dp(16)), P.Muted, TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
                }
                for (int t = FanCurves.TMin; t <= FanCurves.TMax; t += 10)
                {
                    var a = XY(t, 0);
                    g.DrawLine(pen, a.X, r.Y, a.X, r.Bottom);
                    DrawT(g, t + "°", Theme.Small, new Rectangle((int)a.X - Theme.Dp(20), (int)r.Bottom + Theme.Dp(4), Theme.Dp(40), Theme.Dp(18)), P.Muted, CenterMid);
                }
            }
            if (Points.Count == 0) return;
            var line = new List<PointF> { XY(FanCurves.TMin, Points[0][1]) };
            line.AddRange(Points.Select(q => XY(q[0], q[1])));
            line.Add(XY(FanCurves.TMax, Points[Points.Count - 1][1]));
            using (var area = new GraphicsPath())
            {
                area.AddLines(line.ToArray());
                area.AddLine(line[line.Count - 1], new PointF(r.Right, r.Bottom));
                area.AddLine(new PointF(r.Right, r.Bottom), new PointF(r.X, r.Bottom));
                area.CloseFigure();
                using (var b = new SolidBrush(Color.FromArgb(P.Dark ? 40 : 30, P.Accent))) g.FillPath(b, area);
            }
            using (var pen = new Pen(P.Accent, Theme.Dpf(2.5f)) { LineJoin = LineJoin.Round }) g.DrawLines(pen, line.ToArray());

            if (Temp.HasValue)
            {
                var a = XY(Temp.Value, 0);
                using (var pen = new Pen(P.Warning, Theme.Dpf(1.2f)) { DashStyle = DashStyle.Dash }) g.DrawLine(pen, a.X, r.Y, a.X, r.Bottom);
                int tp = FanCurves.At(Points, Temp.Value);
                var c = XY(Temp.Value, tp);
                using (var b = new SolidBrush(P.Warning)) g.FillEllipse(b, c.X - Theme.Dpf(4), c.Y - Theme.Dpf(4), Theme.Dpf(8), Theme.Dpf(8));
                string lbl = Temp.Value.ToString("0") + " °C" + (Target.HasValue ? " → " + Target.Value + " %" : "");
                int lw = TextRenderer.MeasureText(lbl, Theme.Small).Width + Theme.Dp(6);
                int lx = a.X + lw + Theme.Dp(6) > r.Right ? (int)a.X - lw - Theme.Dp(4) : (int)a.X + Theme.Dp(5);
                DrawT(g, lbl, Theme.Small, new Rectangle(lx, (int)r.Y, lw, Theme.Dp(16)), P.Warning, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
            }
            for (int i = 0; i < Points.Count; i++)
            {
                var c = XY(Points[i][0], Points[i][1]);
                float rad = Theme.Dpf(i == drag || i == hot ? 7.5f : 6f);
                using (var b = new SolidBrush(P.Accent)) g.FillEllipse(b, c.X - rad, c.Y - rad, rad * 2, rad * 2);
                using (var pen = new Pen(P.Surface, Theme.Dpf(2))) g.DrawEllipse(pen, c.X - rad, c.Y - rad, rad * 2, rad * 2);
            }
            int show = drag >= 0 ? drag : hot;
            if (show >= 0)
            {
                var c = XY(Points[show][0], Points[show][1]);
                string s = Points[show][0] + " °C → " + Points[show][1] + " %";
                var sz = TextRenderer.MeasureText(s, Theme.Small);
                var box = new RectangleF(Math.Min(c.X + Theme.Dpf(10), r.Right - sz.Width - Theme.Dpf(12)), Math.Max(r.Y, c.Y - Theme.Dpf(30)), sz.Width + Theme.Dpf(12), sz.Height + Theme.Dpf(6));
                Theme.FillRound(g, P.Surface2, box, Theme.Dpf(4));
                Theme.DrawRound(g, P.Border, box, Theme.Dpf(4));
                DrawT(g, s, Theme.Small, Rectangle.Round(box), P.Text, CenterMid);
            }
        }
    }
}
