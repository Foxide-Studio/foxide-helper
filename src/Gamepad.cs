using System;
using System.Collections.Generic;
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
    /// <summary>One game controller: an XInput slot (Xbox-compatible) or a winmm joystick (any other HID gamepad).</summary>
    public class PadState
    {
        public bool XInput;
        public int Index;                 // XInput slot 0..3 or winmm joystick id
        public string Name;
        public bool Connected;
        // XInput
        public ushort Buttons;            // XINPUT_GAMEPAD_* flags
        public float LX, LY, RX, RY;      // -1..1
        public float LT, RT;              // 0..1
        public string Battery;            // XInput 1.4 only
        // winmm
        public float[] Axes = new float[6];   // X Y Z R U V, -1..1
        public int AxisCount;
        public uint WButtons;             // up to 32 buttons
        public int ButtonCount;
        public int Pov = -1;              // hundredths of a degree, -1 = centred
        public bool HasPov;
    }

    public static class Gamepads
    {
        // ---------------------------------------------------------------- XInput
        [StructLayout(LayoutKind.Sequential)]
        struct XINPUT_GAMEPAD { public ushort wButtons; public byte bLeftTrigger, bRightTrigger; public short sThumbLX, sThumbLY, sThumbRX, sThumbRY; }
        [StructLayout(LayoutKind.Sequential)]
        struct XINPUT_STATE { public uint dwPacketNumber; public XINPUT_GAMEPAD Gamepad; }
        [StructLayout(LayoutKind.Sequential)]
        struct XINPUT_VIBRATION { public ushort wLeftMotorSpeed, wRightMotorSpeed; }
        [StructLayout(LayoutKind.Sequential)]
        struct XINPUT_BATTERY_INFORMATION { public byte BatteryType, BatteryLevel; }

        [DllImport("xinput1_4.dll", EntryPoint = "XInputGetState")] static extern int XGet14(int i, out XINPUT_STATE s);
        [DllImport("xinput1_4.dll", EntryPoint = "XInputSetState")] static extern int XSet14(int i, ref XINPUT_VIBRATION v);
        [DllImport("xinput1_4.dll", EntryPoint = "XInputGetBatteryInformation")] static extern int XBat14(int i, byte devType, out XINPUT_BATTERY_INFORMATION b);
        [DllImport("xinput9_1_0.dll", EntryPoint = "XInputGetState")] static extern int XGet9(int i, out XINPUT_STATE s);
        [DllImport("xinput9_1_0.dll", EntryPoint = "XInputSetState")] static extern int XSet9(int i, ref XINPUT_VIBRATION v);

        static int xver = -1;   // 14, 9 or 0 (none)

        static int XGet(int i, out XINPUT_STATE s)
        {
            s = new XINPUT_STATE();
            if (xver != 0 && xver != 9) { try { int r = XGet14(i, out s); xver = 14; return r; } catch (Exception) { xver = 9; } }
            if (xver == 9) { try { return XGet9(i, out s); } catch (Exception) { xver = 0; } }
            return 1167;   // ERROR_DEVICE_NOT_CONNECTED
        }

        public static void Vibrate(int slot, float left, float right)
        {
            var v = new XINPUT_VIBRATION { wLeftMotorSpeed = (ushort)(Math.Max(0, Math.Min(1, left)) * 65535), wRightMotorSpeed = (ushort)(Math.Max(0, Math.Min(1, right)) * 65535) };
            try { if (xver == 9) XSet9(slot, ref v); else XSet14(slot, ref v); } catch (Exception) { }
        }

        static float Stick(short v) { return Math.Max(-1f, v / 32767f); }

        static string BatteryText(int slot)
        {
            if (xver != 14) return null;
            try
            {
                XINPUT_BATTERY_INFORMATION b;
                if (XBat14(slot, 0, out b) != 0) return null;
                if (b.BatteryType == 1) return L.T("проводной");
                if (b.BatteryType == 0 || b.BatteryType == 0xFF) return null;
                switch (b.BatteryLevel)
                {
                    case 0: return L.T("заряд: почти разряжен");
                    case 1: return L.T("заряд: низкий");
                    case 2: return L.T("заряд: средний");
                    default: return L.T("заряд: полный");
                }
            }
            catch (Exception) { return null; }
        }

        // ---------------------------------------------------------------- winmm
        [StructLayout(LayoutKind.Sequential)]
        struct JOYINFOEX { public int dwSize, dwFlags, dwXpos, dwYpos, dwZpos, dwRpos, dwUpos, dwVpos, dwButtons, dwButtonNumber, dwPOV, dwReserved1, dwReserved2; }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct JOYCAPS
        {
            public ushort wMid, wPid;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string szPname;
            public int wXmin, wXmax, wYmin, wYmax, wZmin, wZmax, wNumButtons, wPeriodMin, wPeriodMax, wRmin, wRmax, wUmin, wUmax, wVmin, wVmax, wCaps, wMaxAxes, wNumAxes, wMaxButtons;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string szRegKey;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string szOEMVxD;
        }
        [DllImport("winmm.dll")] static extern int joyGetNumDevs();
        [DllImport("winmm.dll")] static extern int joyGetPosEx(int id, ref JOYINFOEX ji);
        [DllImport("winmm.dll", CharSet = CharSet.Unicode, EntryPoint = "joyGetDevCapsW")] static extern int joyGetDevCaps(IntPtr id, ref JOYCAPS caps, int size);

        static readonly Dictionary<int, JOYCAPS> caps = new Dictionary<int, JOYCAPS>();
        static DateTime capsAt = DateTime.MinValue;

        static float Norm(int v, int min, int max) { return max > min ? Math.Max(-1f, Math.Min(1f, (v - min) * 2f / (max - min) - 1f)) : 0f; }

        /// <summary>All connected controllers. Cheap enough to call 60 times a second.</summary>
        public static List<PadState> Poll()
        {
            var list = new List<PadState>();
            for (int i = 0; i < 4; i++)
            {
                XINPUT_STATE s;
                if (XGet(i, out s) != 0) continue;
                var g = s.Gamepad;
                list.Add(new PadState
                {
                    XInput = true, Index = i, Connected = true, Name = L.F("Контроллер Xbox (XInput) №{0}", i + 1),
                    Buttons = g.wButtons, LX = Stick(g.sThumbLX), LY = Stick(g.sThumbLY), RX = Stick(g.sThumbRX), RY = Stick(g.sThumbRY),
                    LT = g.bLeftTrigger / 255f, RT = g.bRightTrigger / 255f,
                });
            }
            bool anyX = list.Count > 0;
            if ((DateTime.UtcNow - capsAt).TotalSeconds > 3) { caps.Clear(); capsAt = DateTime.UtcNow; }
            int n;
            try { n = Math.Min(16, joyGetNumDevs()); } catch (Exception) { n = 0; }
            for (int id = 0; id < n; id++)
            {
                var ji = new JOYINFOEX { dwSize = Marshal.SizeOf(typeof(JOYINFOEX)), dwFlags = 0xFF /*JOY_RETURNALL*/ };
                if (joyGetPosEx(id, ref ji) != 0) continue;
                JOYCAPS c;
                if (!caps.TryGetValue(id, out c))
                {
                    c = new JOYCAPS();
                    if (joyGetDevCaps((IntPtr)id, ref c, Marshal.SizeOf(typeof(JOYCAPS))) != 0) continue;
                    caps[id] = c;
                }
                // XInput pads are also visible to winmm through the compatibility driver; they are already listed above
                if (anyX && c.wMid == 0x045E) continue;
                var p = new PadState { Index = id, Connected = true, Name = string.IsNullOrEmpty(c.szPname) ? L.F("Игровой контроллер №{0}", id + 1) : c.szPname };
                p.AxisCount = Math.Max(2, Math.Min(6, c.wNumAxes));
                p.Axes[0] = Norm(ji.dwXpos, c.wXmin, c.wXmax);
                p.Axes[1] = Norm(ji.dwYpos, c.wYmin, c.wYmax);
                p.Axes[2] = Norm(ji.dwZpos, c.wZmin, c.wZmax);
                p.Axes[3] = Norm(ji.dwRpos, c.wRmin, c.wRmax);
                p.Axes[4] = Norm(ji.dwUpos, c.wUmin, c.wUmax);
                p.Axes[5] = Norm(ji.dwVpos, c.wVmin, c.wVmax);
                p.WButtons = (uint)ji.dwButtons;
                p.ButtonCount = Math.Max(1, Math.Min(32, c.wNumButtons));
                p.HasPov = (c.wCaps & 0x10 /*JOYCAPS_HASPOV*/) != 0;
                p.Pov = ji.dwPOV == 0xFFFF ? -1 : ji.dwPOV;
                list.Add(p);
            }
            return list;
        }

        public static string BatteryOf(PadState p) { return p.XInput ? BatteryText(p.Index) : null; }

        /// <summary>Demo controller for screenshots.</summary>
        public static PadState DemoPad()
        {
            return new PadState { XInput = true, Index = 0, Connected = true, Name = L.F("Контроллер Xbox (XInput) №{0}", 1), Buttons = 0x1000 | 0x0100 | 0x0001, LX = 0.55f, LY = 0.35f, RX = -0.02f, RY = 0.03f, LT = 0.0f, RT = 0.72f, Battery = L.T("заряд: средний") };
        }
    }

    /// <summary>Schematic controller: sticks with the reached range, triggers, every button; pressed = accent, tested = green.</summary>
    public class GamepadView : FxControl, IAutoHeight
    {
        public PadState Pad;
        public readonly HashSet<string> Tested = new HashSet<string>();
        // per stick: reached extremes (for range) and the largest offset seen while released (drift)
        public readonly float[] Max = new float[4];          // L+X, L+Y... stored as |x| max per stick: [L], [R] radius
        public float LRest, RRest;
        readonly List<PointF> lTrail = new List<PointF>(), rTrail = new List<PointF>();

        public int HeightFor(int width) { return Theme.Dp(Pad != null && !Pad.XInput ? 300 : 280); }

        public void Reset() { Tested.Clear(); lTrail.Clear(); rTrail.Clear(); Array.Clear(Max, 0, Max.Length); LRest = RRest = 0; Invalidate(); }

        public void Feed(PadState p)
        {
            Pad = p;
            if (p == null) { Invalidate(); return; }
            if (p.XInput)
            {
                foreach (var b in XButtons) if ((p.Buttons & b.Key) != 0) Tested.Add("x" + b.Key);
                if (p.LT > 0.95f) Tested.Add("lt"); if (p.RT > 0.95f) Tested.Add("rt");
                Track(lTrail, p.LX, p.LY, 0); Track(rTrail, p.RX, p.RY, 1);
            }
            else
            {
                for (int i = 0; i < p.ButtonCount; i++) if ((p.WButtons & (1u << i)) != 0) Tested.Add("b" + i);
                if (p.Pov >= 0) Tested.Add("pov" + (p.Pov / 9000));
                Track(lTrail, p.Axes[0], -p.Axes[1], 0);
                if (p.AxisCount >= 4) Track(rTrail, p.Axes[2], -p.Axes[3], 1);
            }
            Invalidate();
        }

        void Track(List<PointF> trail, float x, float y, int stick)
        {
            float r = (float)Math.Sqrt(x * x + y * y);
            if (r > Max[stick]) Max[stick] = Math.Min(1.5f, r);
            if (r > 0.2f) { trail.Add(new PointF(x, y)); if (trail.Count > 400) trail.RemoveAt(0); }
        }

        static readonly KeyValuePair<ushort, string>[] XButtons =
        {
            new KeyValuePair<ushort, string>(0x1000, "A"), new KeyValuePair<ushort, string>(0x2000, "B"),
            new KeyValuePair<ushort, string>(0x4000, "X"), new KeyValuePair<ushort, string>(0x8000, "Y"),
            new KeyValuePair<ushort, string>(0x0100, "LB"), new KeyValuePair<ushort, string>(0x0200, "RB"),
            new KeyValuePair<ushort, string>(0x0020, "View"), new KeyValuePair<ushort, string>(0x0010, "Menu"),
            new KeyValuePair<ushort, string>(0x0040, "LS"), new KeyValuePair<ushort, string>(0x0080, "RS"),
            new KeyValuePair<ushort, string>(0x0001, "↑"), new KeyValuePair<ushort, string>(0x0002, "↓"),
            new KeyValuePair<ushort, string>(0x0004, "←"), new KeyValuePair<ushort, string>(0x0008, "→"),
        };
        public int TotalControls { get { return Pad == null ? 0 : Pad.XInput ? XButtons.Length + 2 : Pad.ButtonCount + (Pad.HasPov ? 4 : 0); } }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = Prep(e);
            var P = Theme.P;
            if (Pad == null) return;
            if (Pad.XInput) PaintX(g, P); else PaintGeneric(g, P);
        }

        Color Fill(bool down, string id)
        {
            var P = Theme.P;
            if (down) return P.Accent;
            return Tested.Contains(id) ? Theme.Mix(P.Surface2, P.Success, 0.35f) : P.Surface2;
        }

        void Btn(Graphics g, RectangleF r, string text, bool down, string id, bool round)
        {
            var P = Theme.P;
            var c = Fill(down, id);
            if (round) using (var b = new SolidBrush(c)) g.FillEllipse(b, r); else Theme.FillRound(g, c, r, Theme.Dpf(6));
            var bc = Tested.Contains(id) && !down ? P.Success : P.Border;
            if (round) using (var pen = new Pen(bc, Theme.Dpf(1.2f))) g.DrawEllipse(pen, r); else Theme.DrawRound(g, bc, r, Theme.Dpf(6));
            DrawT(g, text, Theme.Bold, Rectangle.Round(r), down ? P.AccentText : P.Text, CenterMid);
        }

        void StickView(Graphics g, PointF c, float rad, float x, float y, List<PointF> trail, bool click, string clickId, string label, float max)
        {
            var P = Theme.P;
            var rr = new RectangleF(c.X - rad, c.Y - rad, rad * 2, rad * 2);
            using (var b = new SolidBrush(Fill(click, clickId))) g.FillEllipse(b, rr);
            using (var pen = new Pen(Tested.Contains(clickId) && !click ? P.Success : P.Border, Theme.Dpf(1.2f))) g.DrawEllipse(pen, rr);
            using (var pen = new Pen(Theme.Mix(P.Surface2, P.Muted, 0.5f), 1f) { DashStyle = DashStyle.Dot })
            {
                g.DrawLine(pen, c.X - rad, c.Y, c.X + rad, c.Y);
                g.DrawLine(pen, c.X, c.Y - rad, c.X, c.Y + rad);
            }
            if (trail.Count > 1)
                using (var pen = new Pen(Color.FromArgb(110, P.Info), Theme.Dpf(1.5f)))
                {
                    var pts = new PointF[trail.Count];
                    for (int i = 0; i < trail.Count; i++) pts[i] = new PointF(c.X + trail[i].X * rad, c.Y - trail[i].Y * rad);
                    g.DrawLines(pen, pts);
                }
            float dr = Theme.Dpf(9);
            var dot = new PointF(c.X + Math.Max(-1, Math.Min(1, x)) * rad, c.Y - Math.Max(-1, Math.Min(1, y)) * rad);
            using (var b = new SolidBrush(P.Accent)) g.FillEllipse(b, dot.X - dr, dot.Y - dr, dr * 2, dr * 2);
            DrawT(g, label, Theme.Small, new Rectangle((int)(c.X - rad - 40), (int)(c.Y + rad + Theme.Dp(6)), (int)(rad * 2 + 80), Theme.Dp(18)), P.Muted, CenterMid);
            DrawT(g, string.Format("X {0:+0.00;-0.00; 0.00}  Y {1:+0.00;-0.00; 0.00}  ·  {2} {3:0}%", x, y, L.T("макс."), max * 100),
                Theme.Small, new Rectangle((int)(c.X - rad - 60), (int)(c.Y + rad + Theme.Dp(24)), (int)(rad * 2 + 120), Theme.Dp(18)), P.Text, CenterMid);
        }

        void Trigger(Graphics g, RectangleF r, float v, string label, string id)
        {
            var P = Theme.P;
            Theme.FillRound(g, P.Surface2, r, Theme.Dpf(5));
            var f = new RectangleF(r.X, r.Bottom - r.Height * v, r.Width, r.Height * v);
            if (v > 0.01f) Theme.FillRound(g, P.Accent, f, Theme.Dpf(5));
            Theme.DrawRound(g, Tested.Contains(id) ? P.Success : P.Border, r, Theme.Dpf(5));
            DrawT(g, label + "  " + (v * 100).ToString("0") + "%", Theme.Small, new Rectangle((int)r.X - 30, (int)r.Bottom + Theme.Dp(4), (int)r.Width + 60, Theme.Dp(18)), P.Muted, CenterMid);
        }

        void PaintX(Graphics g, Palette P)
        {
            var p = Pad;
            float w = Width, s = Math.Min(1f, w / Theme.Dpf(760));
            float cx = w / 2;
            Func<ushort, bool> d = m => (p.Buttons & m) != 0;
            float bw = Theme.Dpf(64) * s, bh = Theme.Dpf(30);
            // shoulders and triggers
            Trigger(g, new RectangleF(cx - Theme.Dpf(300) * s, Theme.Dpf(10), Theme.Dpf(26), Theme.Dpf(70)), p.LT, "LT", "lt");
            Trigger(g, new RectangleF(cx + Theme.Dpf(274) * s, Theme.Dpf(10), Theme.Dpf(26), Theme.Dpf(70)), p.RT, "RT", "rt");
            Btn(g, new RectangleF(cx - Theme.Dpf(250) * s, Theme.Dpf(20), bw, bh), "LB", d(0x0100), "x256", false);
            Btn(g, new RectangleF(cx + Theme.Dpf(250) * s - bw, Theme.Dpf(20), bw, bh), "RB", d(0x0200), "x512", false);
            Btn(g, new RectangleF(cx - Theme.Dpf(80), Theme.Dpf(30), Theme.Dpf(60), bh), "View", d(0x0020), "x32", false);
            Btn(g, new RectangleF(cx + Theme.Dpf(20), Theme.Dpf(30), Theme.Dpf(60), bh), "Menu", d(0x0010), "x16", false);
            // sticks
            float rad = Theme.Dpf(58), so = Math.Max(Theme.Dpf(172), Theme.Dpf(200) * s);     // never under the d-pad
            StickView(g, new PointF(cx - so, Theme.Dpf(160)), rad, p.LX, p.LY, lTrail, d(0x0040), "x64", L.T("Левый стик (нажатие — LS)"), Max[0]);
            StickView(g, new PointF(cx + so, Theme.Dpf(160)), rad, p.RX, p.RY, rTrail, d(0x0080), "x128", L.T("Правый стик (нажатие — RS)"), Max[1]);
            // d-pad
            float u = Theme.Dpf(30), dx = cx - Theme.Dpf(60), dy = Theme.Dpf(130);
            Btn(g, new RectangleF(dx - u / 2, dy - u, u, u), "↑", d(0x0001), "x1", false);
            Btn(g, new RectangleF(dx - u / 2, dy + u, u, u), "↓", d(0x0002), "x2", false);
            Btn(g, new RectangleF(dx - u * 1.5f, dy, u, u), "←", d(0x0004), "x4", false);
            Btn(g, new RectangleF(dx + u / 2, dy, u, u), "→", d(0x0008), "x8", false);
            // face buttons
            float fx = cx + Theme.Dpf(60), fy = Theme.Dpf(145), fr = Theme.Dpf(17);
            Btn(g, new RectangleF(fx - fr, fy + Theme.Dpf(22) - fr, fr * 2, fr * 2), "A", d(0x1000), "x4096", true);
            Btn(g, new RectangleF(fx + Theme.Dpf(30) - fr, fy - fr, fr * 2, fr * 2), "B", d(0x2000), "x8192", true);
            Btn(g, new RectangleF(fx - Theme.Dpf(30) - fr, fy - fr, fr * 2, fr * 2), "X", d(0x4000), "x16384", true);
            Btn(g, new RectangleF(fx - fr, fy - Theme.Dpf(22) - fr, fr * 2, fr * 2), "Y", d(0x8000), "x32768", true);
        }

        void PaintGeneric(Graphics g, Palette P)
        {
            var p = Pad;
            float w = Width;
            float rad = Theme.Dpf(54);
            StickView(g, new PointF(rad + Theme.Dpf(30), Theme.Dpf(70)), rad, p.Axes[0], -p.Axes[1], lTrail, false, "-", L.T("Оси X / Y"), Max[0]);
            if (p.AxisCount >= 4) StickView(g, new PointF(rad * 3 + Theme.Dpf(90), Theme.Dpf(70)), rad, p.Axes[2], -p.Axes[3], rTrail, false, "-", L.T("Оси Z / R"), Max[1]);
            // remaining axes as bars
            float bx = p.AxisCount >= 4 ? rad * 4 + Theme.Dpf(140) : rad * 2 + Theme.Dpf(80), by = Theme.Dpf(20);
            string[] names = { "X", "Y", "Z", "R", "U", "V" };
            for (int i = 4; i < p.AxisCount; i++)
            {
                var r = new RectangleF(bx, by, Math.Max(Theme.Dpf(80), w - bx - Theme.Dpf(10)), Theme.Dpf(14));
                Theme.FillRound(g, P.Surface2, r, Theme.Dpf(4));
                float v = (p.Axes[i] + 1) / 2;
                Theme.FillRound(g, P.Accent, new RectangleF(r.X, r.Y, r.Width * v, r.Height), Theme.Dpf(4));
                DrawT(g, names[i], Theme.Small, new Rectangle((int)bx - Theme.Dp(20), (int)by - 2, Theme.Dp(18), Theme.Dp(18)), P.Muted, RightMid);
                by += Theme.Dpf(24);
            }
            if (p.HasPov)
            {
                float u = Theme.Dpf(28), dx = bx + Theme.Dpf(40), dy = Math.Max(by + Theme.Dpf(20), Theme.Dpf(70));
                int q = p.Pov < 0 ? -1 : p.Pov;
                Func<int, bool> dir = a => q >= 0 && (Math.Abs(q - a) <= 4500 || Math.Abs(q - a - 36000) <= 4500);
                Btn(g, new RectangleF(dx - u / 2, dy - u * 1.5f, u, u), "↑", dir(0), "pov0", false);
                Btn(g, new RectangleF(dx + u / 2, dy - u / 2, u, u), "→", dir(9000), "pov1", false);
                Btn(g, new RectangleF(dx - u / 2, dy + u / 2, u, u), "↓", dir(18000), "pov2", false);
                Btn(g, new RectangleF(dx - u * 1.5f, dy - u / 2, u, u), "←", dir(27000), "pov3", false);
            }
            // buttons grid
            float y0 = Theme.Dpf(190), bs = Theme.Dpf(40), gap = Theme.Dpf(8);
            int perRow = Math.Max(4, (int)((w + gap) / (bs + gap)));
            for (int i = 0; i < p.ButtonCount; i++)
            {
                var r = new RectangleF((i % perRow) * (bs + gap), y0 + (i / perRow) * (bs + gap), bs, bs);
                Btn(g, r, (i + 1).ToString(), (p.WButtons & (1u << i)) != 0, "b" + i, true);
            }
        }
    }
}
