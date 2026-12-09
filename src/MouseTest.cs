using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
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
    /// <summary>
    /// Mouse test area: every button with its click count, the wheel in all four directions, false double clicks
    /// (a new press within 80 ms of the release — a worn switch), the interval between real double clicks and the
    /// polling rate measured from raw input while the mouse moves over the area.
    /// </summary>
    public class MouseView : FxControl, IAutoHeight
    {
        public static readonly string[] Ids = { "L", "R", "M", "X1", "X2" };
        public readonly Dictionary<string, int> Clicks = new Dictionary<string, int>(), Bounces = new Dictionary<string, int>();
        public readonly HashSet<string> Held = new HashSet<string>();
        readonly Dictionary<string, long> upAt = new Dictionary<string, long>(), downAt = new Dictionary<string, long>();
        public int WheelUp, WheelDown, WheelLeft, WheelRight;
        public int LastDoubleMs = -1;
        public int RateNow, RateMax;
        readonly Stopwatch sw = Stopwatch.StartNew();
        readonly List<PointF> trail = new List<PointF>();
        int rawMoves;
        long rateFrom;
        readonly UiTimer rateTimer = new UiTimer { Interval = 250 };
        public event EventHandler Changed;
        public const int BounceMs = 80;

        public MouseView()
        {
            Cursor = Cursors.Cross;
            SetStyle(ControlStyles.Selectable, true);
            foreach (var id in Ids) { Clicks[id] = 0; Bounces[id] = 0; }
            rateTimer.Tick += (s, e) => TickRate();
            Loaded += (s, e) => Attach();
            Unloaded += (s, e) => Detach();
        }

        public int HeightFor(int width) { return Theme.Dp(300); }

        public void Reset()
        {
            foreach (var id in Ids) { Clicks[id] = 0; Bounces[id] = 0; }
            Held.Clear(); upAt.Clear(); downAt.Clear(); trail.Clear();
            WheelUp = WheelDown = WheelLeft = WheelRight = 0; LastDoubleMs = -1; RateNow = RateMax = 0;
            Invalidate(); Fire();
        }

        void Fire() { var h = Changed; if (h != null) h(this, EventArgs.Empty); }

        static string IdOf(MouseButtons b)
        {
            switch (b)
            {
                case MouseButtons.Left: return "L";
                case MouseButtons.Right: return "R";
                case MouseButtons.Middle: return "M";
                case MouseButtons.XButton1: return "X1";
                case MouseButtons.XButton2: return "X2";
            }
            return null;
        }

        public void Press(string id, bool down)
        {
            if (id == null) return;
            long now = sw.ElapsedMilliseconds;
            if (down)
            {
                long u;
                if (upAt.TryGetValue(id, out u) && now - u < BounceMs) Bounces[id]++;
                long d;
                if (id == "L" && downAt.TryGetValue(id, out d) && now - d < System.Windows.Forms.SystemInformation.DoubleClickTime) LastDoubleMs = (int)(now - d);
                downAt[id] = now;
                Held.Add(id);
                Clicks[id]++;
            }
            else { Held.Remove(id); upAt[id] = now; }
            Invalidate(); Fire();
        }

        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); Focus(); Press(IdOf(e.Button), true); }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); Press(IdOf(e.Button), false); }
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if (e.Delta > 0) WheelUp++; else if (e.Delta < 0) WheelDown++;
            e.Handled = true;   // don't scroll the page while testing
            Invalidate(); Fire();
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            trail.Add(e.Location);
            if (trail.Count > 120) trail.RemoveAt(0);
            Invalidate();
        }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); trail.Clear(); Invalidate(); }

        // ---------------------------------------------------------------- raw input (polling rate)
        [StructLayout(LayoutKind.Sequential)]
        struct RAWINPUTDEVICE { public ushort usUsagePage, usUsage; public uint dwFlags; public IntPtr hwndTarget; }
        [DllImport("user32.dll", SetLastError = true)] static extern bool RegisterRawInputDevices(RAWINPUTDEVICE[] d, uint n, uint size);
        [DllImport("user32.dll")] static extern uint GetRawInputData(IntPtr h, uint cmd, IntPtr data, ref uint size, uint headerSize);
        IntPtr rawBuf = IntPtr.Zero;
        uint rawBufSize;
        bool rawOn;

        System.Windows.Interop.HwndSource src;

        void Attach()
        {
            if (src != null) return;
            src = System.Windows.PresentationSource.FromVisual(this) as System.Windows.Interop.HwndSource;
            if (src == null) return;
            src.AddHook(Hook);
            var d = new[] { new RAWINPUTDEVICE { usUsagePage = 1, usUsage = 2, dwFlags = 0, hwndTarget = src.Handle } };
            rawOn = RegisterRawInputDevices(d, 1, (uint)Marshal.SizeOf(typeof(RAWINPUTDEVICE)));
            rateFrom = sw.ElapsedMilliseconds;
            rateTimer.Start();
        }

        void Detach()
        {
            rateTimer.Stop();
            if (src != null) { src.RemoveHook(Hook); src = null; }
            if (rawOn)
            {
                var d = new[] { new RAWINPUTDEVICE { usUsagePage = 1, usUsage = 2, dwFlags = 1 /*RIDEV_REMOVE*/, hwndTarget = IntPtr.Zero } };
                RegisterRawInputDevices(d, 1, (uint)Marshal.SizeOf(typeof(RAWINPUTDEVICE)));
                rawOn = false;
            }
        }

        protected override void Dispose(bool disposing)
        {
            Detach();
            if (disposing) rateTimer.Dispose();
            if (rawBuf != IntPtr.Zero) { Marshal.FreeHGlobal(rawBuf); rawBuf = IntPtr.Zero; }
            base.Dispose(disposing);
        }

        IntPtr Hook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == 0x00FF /*WM_INPUT*/) { if (IsMouseOver) OnRaw(lParam); return IntPtr.Zero; }
            if (msg == 0x020E /*WM_MOUSEHWHEEL*/ && IsMouseOver)
            {
                int delta = (short)((wParam.ToInt64() >> 16) & 0xFFFF);
                if (delta > 0) WheelRight++; else if (delta < 0) WheelLeft++;
                Invalidate(); Fire();
                handled = true;
                return (IntPtr)1;
            }
            return IntPtr.Zero;
        }

        void OnRaw(IntPtr h)
        {
            int hdr = 8 + IntPtr.Size * 2;      // RAWINPUTHEADER: dwType, dwSize, hDevice, wParam
            uint size = 0;
            GetRawInputData(h, 0x10000003 /*RID_INPUT*/, IntPtr.Zero, ref size, (uint)hdr);
            if (size == 0 || size > 4096) return;
            if (size > rawBufSize) { if (rawBuf != IntPtr.Zero) Marshal.FreeHGlobal(rawBuf); rawBuf = Marshal.AllocHGlobal((int)size); rawBufSize = size; }
            if (GetRawInputData(h, 0x10000003, rawBuf, ref size, (uint)hdr) != size) return;
            if (Marshal.ReadInt32(rawBuf, 0) != 0 /*RIM_TYPEMOUSE*/) return;
            // RAWMOUSE: usFlags(2) pad(2) usButtonFlags(2) usButtonData(2) ulRawButtons(4) lLastX(4) lLastY(4)
            int dx = Marshal.ReadInt32(rawBuf, hdr + 12), dy = Marshal.ReadInt32(rawBuf, hdr + 16);
            if (dx != 0 || dy != 0) rawMoves++;
        }

        void TickRate()
        {
            long now = sw.ElapsedMilliseconds, span = Math.Max(1, now - rateFrom);
            int moves = rawMoves; rawMoves = 0; rateFrom = now;
            int rate = (int)Math.Round(moves * 1000.0 / span);
            // a rate only means something while the mouse is moving the whole interval
            RateNow = moves >= 20 ? rate : 0;
            if (RateNow > RateMax) RateMax = RateNow;
            Fire();
        }

        // ---------------------------------------------------------------- paint: a schematic mouse + the trail
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = Prep(e);
            var P = Theme.P;
            var area = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            Theme.FillRound(g, P.Surface2, area, Theme.Dpf(10));
            Theme.DrawRound(g, P.Border, area, Theme.Dpf(10));
            DrawT(g, L.T("Нажимайте кнопки и крутите колесо здесь, водите мышью для замера частоты опроса"), Theme.Small,
                new Rectangle(Theme.Dp(12), Height - Theme.Dp(28), Width - Theme.Dp(24), Theme.Dp(20)), P.Muted, CenterMid | TextFormatFlags.EndEllipsis);

            if (trail.Count > 1)
                using (var pen = new Pen(Color.FromArgb(120, P.Info), Theme.Dpf(1.5f))) g.DrawLines(pen, trail.ToArray());

            // mouse body
            float mw = Theme.Dpf(130), mh = Theme.Dpf(200), mx = Width / 2f - mw / 2, my = Theme.Dpf(30);
            var body = new RectangleF(mx, my, mw, mh);
            Func<string, Color> fill = id => Held.Contains(id) ? P.Accent : Bounces[id] > 0 ? Theme.Mix(P.Back, P.Warning, 0.45f) : Clicks[id] > 0 ? Theme.Mix(P.Back, P.Success, 0.4f) : P.Back;
            float split = my + mh * 0.42f, gapW = Theme.Dpf(26);
            var lb = new RectangleF(mx, my, mw / 2 - gapW / 2, split - my);
            var rb = new RectangleF(mx + mw / 2 + gapW / 2, my, mw / 2 - gapW / 2, split - my);
            using (var path = Theme.Round(body, mw / 2.2f))
            {
                using (var b = new SolidBrush(P.Surface)) g.FillPath(b, path);
                var clip = g.Clip;
                g.SetClip(path);
                using (var b = new SolidBrush(fill("L"))) g.FillRectangle(b, lb);
                using (var b = new SolidBrush(fill("R"))) g.FillRectangle(b, rb);
                using (var pen = new Pen(P.Border, Theme.Dpf(1.5f)))
                {
                    g.DrawLine(pen, mx, split, mx + mw, split);
                    g.DrawLine(pen, lb.Right, my, lb.Right, split);
                    g.DrawLine(pen, rb.Left, my, rb.Left, split);
                }
                g.Clip = clip;
                using (var pen = new Pen(P.Border, Theme.Dpf(1.5f))) g.DrawPath(pen, path);
            }
            var wheel = new RectangleF(mx + mw / 2 - Theme.Dpf(8), my + Theme.Dpf(24), Theme.Dpf(16), Theme.Dpf(38));
            Theme.FillRound(g, fill("M"), wheel, Theme.Dpf(8));
            Theme.DrawRound(g, P.Border, wheel, Theme.Dpf(8));
            // side buttons
            var x2 = new RectangleF(mx - Theme.Dpf(14), my + mh * 0.45f, Theme.Dpf(12), Theme.Dpf(26));
            var x1 = new RectangleF(mx - Theme.Dpf(14), my + mh * 0.45f + Theme.Dpf(30), Theme.Dpf(12), Theme.Dpf(26));
            Theme.FillRound(g, fill("X2"), x2, Theme.Dpf(4)); Theme.DrawRound(g, P.Border, x2, Theme.Dpf(4));
            Theme.FillRound(g, fill("X1"), x1, Theme.Dpf(4)); Theme.DrawRound(g, P.Border, x1, Theme.Dpf(4));
            DrawT(g, "4", Theme.Small, new Rectangle((int)x1.X - Theme.Dp(22), (int)x1.Y, Theme.Dp(18), (int)x1.Height), P.Muted, RightMid);
            DrawT(g, "5", Theme.Small, new Rectangle((int)x2.X - Theme.Dp(22), (int)x2.Y, Theme.Dp(18), (int)x2.Height), P.Muted, RightMid);
            DrawT(g, Clicks["L"].ToString(), Theme.Bold, Rectangle.Round(new RectangleF(lb.X, lb.Bottom - Theme.Dpf(30), lb.Width, Theme.Dpf(24))), Held.Contains("L") ? P.AccentText : P.Text, CenterMid);
            DrawT(g, Clicks["R"].ToString(), Theme.Bold, Rectangle.Round(new RectangleF(rb.X, rb.Bottom - Theme.Dpf(30), rb.Width, Theme.Dpf(24))), Held.Contains("R") ? P.AccentText : P.Text, CenterMid);
            // wheel arrows lit for a moment are overkill: show the counters beside the wheel instead
            DrawT(g, "▲ " + WheelUp, Theme.Small, new Rectangle((int)(mx + mw + Theme.Dp(14)), (int)my + Theme.Dp(18), Theme.Dp(120), Theme.Dp(18)), P.Text, LeftMid);
            DrawT(g, "▼ " + WheelDown, Theme.Small, new Rectangle((int)(mx + mw + Theme.Dp(14)), (int)my + Theme.Dp(38), Theme.Dp(120), Theme.Dp(18)), P.Text, LeftMid);
            DrawT(g, "◀ " + WheelLeft + "   ▶ " + WheelRight, Theme.Small, new Rectangle((int)(mx + mw + Theme.Dp(14)), (int)my + Theme.Dp(58), Theme.Dp(160), Theme.Dp(18)), P.Muted, LeftMid);
        }
    }
}
