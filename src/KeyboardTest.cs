using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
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
    /// Keyboard test: a full-size layout that lights up the keys being held and marks every key that has worked.
    /// Keys are read with a low-level hook (so Alt, F10, Win, Print Screen are seen too) only while the program's window
    /// is in front; the hook never blocks or changes a key. Chatter = a new press within 30 ms of the release.
    /// </summary>
    public class KeyboardView : FxControl, IAutoHeight
    {
        class Key { public int Id; public string Label; public float X, Y, W, H; }
        readonly List<Key> keys = new List<Key>();
        readonly Dictionary<int, Key> byId = new Dictionary<int, Key>();
        public readonly HashSet<int> Down = new HashSet<int>(), Tested = new HashSet<int>(), Chatter = new HashSet<int>();
        readonly Dictionary<int, uint> upAt = new Dictionary<int, uint>();
        public readonly List<string> Others = new List<string>();
        public int MaxTogether, Presses;
        public string Last;
        public event EventHandler Changed;
        const float TotalW = 22.5f, TotalH = 6.5f;

        public int KeyCount { get { return keys.Count; } }

        public KeyboardView() { BuildLayout(); }

        // ---------------------------------------------------------------- layout (1 unit = one key)
        float cx, cy;
        void K(int id, string label, float w = 1, float h = 1) { var k = new Key { Id = id, Label = label, X = cx, Y = cy, W = w, H = h }; keys.Add(k); byId[id] = k; cx += w; }
        void Gap(float w) { cx += w; }
        void RowAt(float y) { cx = 0; cy = y; }

        // Punctuation keys are labelled as on a US keyboard, like the letters: a local layout would rename only some of them.
        static string Oem(int vk, string us) { return us; }
        static string Ch(int vk) { return ((char)vk).ToString(); }

        void BuildLayout()
        {
            RowAt(0);
            K(0x1B, "Esc"); Gap(1);
            for (int i = 0; i < 12; i++) { K(0x70 + i, "F" + (i + 1)); if (i == 3 || i == 7) Gap(0.5f); }
            Gap(0.25f); K(0x2C, "PrtSc"); K(0x91, "ScrLk"); K(0x13, "Pause");

            RowAt(1.5f);
            K(0xC0, Oem(0xC0, "`"));
            foreach (var c in "1234567890") K(c, c.ToString());
            K(0xBD, Oem(0xBD, "-")); K(0xBB, Oem(0xBB, "=")); K(0x08, "⌫ Backspace", 2);
            Gap(0.25f); K(0x2D, "Ins"); K(0x24, "Home"); K(0x21, "PgUp");
            Gap(0.25f); K(0x90, "Num"); K(0x6F, "/"); K(0x6A, "*"); K(0x6D, "−");

            RowAt(2.5f);
            K(0x09, "Tab", 1.5f);
            foreach (var c in "QWERTYUIOP") K(c, Ch(c));
            K(0xDB, Oem(0xDB, "[")); K(0xDD, Oem(0xDD, "]")); K(0xDC, Oem(0xDC, "\\"), 1.5f);
            Gap(0.25f); K(0x2E, "Del"); K(0x23, "End"); K(0x22, "PgDn");
            Gap(0.25f); K(0x67, "7"); K(0x68, "8"); K(0x69, "9"); K(0x6B, "+", 1, 2);

            RowAt(3.5f);
            K(0x14, "Caps", 1.75f);
            foreach (var c in "ASDFGHJKL") K(c, Ch(c));
            K(0xBA, Oem(0xBA, ";")); K(0xDE, Oem(0xDE, "'")); K(0x0D, "Enter", 2.25f);
            Gap(3.5f); K(0x64, "4"); K(0x65, "5"); K(0x66, "6");

            RowAt(4.5f);
            K(0xA0, "Shift", 2.25f);
            foreach (var c in "ZXCVBNM") K(c, Ch(c));
            K(0xBC, Oem(0xBC, ",")); K(0xBE, Oem(0xBE, ".")); K(0xBF, Oem(0xBF, "/")); K(0xA1, "Shift", 2.75f);
            Gap(1.25f); K(0x26, "↑"); Gap(1.25f);
            K(0x61, "1"); K(0x62, "2"); K(0x63, "3"); K(0x10D, "Enter", 1, 2);

            RowAt(5.5f);
            K(0xA2, "Ctrl", 1.25f); K(0x5B, "Win", 1.25f); K(0xA4, "Alt", 1.25f); K(0x20, "", 6.25f);
            K(0xA5, "Alt", 1.25f); K(0x5C, "Win", 1.25f); K(0x5D, "☰", 1.25f); K(0xA3, "Ctrl", 1.25f);
            Gap(0.25f); K(0x25, "←"); K(0x28, "↓"); K(0x27, "→");
            Gap(0.25f); K(0x60, "0", 2); K(0x6E, ".");
        }

        /// <summary>Hook event → layout id: numpad Enter and the numpad's navigation keys (NumLock off) get their own ids.</summary>
        static int IdOf(int vk, bool ext)
        {
            switch (vk)
            {
                case 0x10: return 0xA0;      // generic Shift (some drivers) → left
                case 0x11: return ext ? 0xA3 : 0xA2;
                case 0x12: return ext ? 0xA5 : 0xA4;
                case 0x0D: return ext ? 0x10D : 0x0D;
            }
            if (!ext)
                switch (vk)
                {
                    case 0x2D: return 0x60; case 0x23: return 0x61; case 0x28: return 0x62; case 0x22: return 0x63;
                    case 0x25: return 0x64; case 0x0C: return 0x65; case 0x27: return 0x66; case 0x24: return 0x67;
                    case 0x26: return 0x68; case 0x21: return 0x69; case 0x2E: return 0x6E;
                }
            return vk;
        }

        public void Reset() { Down.Clear(); Tested.Clear(); Chatter.Clear(); upAt.Clear(); Others.Clear(); MaxTogether = Presses = 0; Last = null; Invalidate(); Fire(); }
        void Fire() { var h = Changed; if (h != null) h(this, EventArgs.Empty); }

        // ---------------------------------------------------------------- input
        public void OnKey(int vk, int scan, bool ext, bool down, uint time)
        {
            int id = IdOf(vk, ext);
            if (down)
            {
                if (Down.Contains(id)) return;           // auto-repeat
                Down.Add(id);
                Presses++;
                uint u;
                if (upAt.TryGetValue(id, out u) && time - u < 30) Chatter.Add(id);
                MaxTogether = Math.Max(MaxTogether, Down.Count);
                Tested.Add(id);
                string name = byId.ContainsKey(id) && byId[id].Label.Length > 0 ? byId[id].Label : ((System.Windows.Forms.Keys)vk).ToString();
                if (id == 0x20) name = L.T("Пробел");
                Last = L.F("{0}  ·  код клавиши {1} (0x{1:X2}), скан-код {2}{3}", name, vk, scan, ext ? " (E0)" : "");
                if (!byId.ContainsKey(id))
                {
                    string n = ((System.Windows.Forms.Keys)vk).ToString();
                    if (!Others.Contains(n)) Others.Add(n);
                }
            }
            else
            {
                Down.Remove(id);
                upAt[id] = time;
                if (!Tested.Contains(id)) { Tested.Add(id); Presses++; }   // Print Screen often arrives as a release only
            }
            Invalidate();
            Fire();
        }

        // ---------------------------------------------------------------- paint
        public int HeightFor(int width)
        {
            float u = Math.Min(width / TotalW, Theme.Dpf(54));
            return (int)Math.Ceiling(u * TotalH) + 2;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = Prep(e);
            var P = Theme.P;
            float u = Math.Min((Width - 2) / TotalW, Theme.Dpf(54));
            float ox = Math.Max(0, (Width - u * TotalW) / 2), pad = Math.Max(1.5f, u * 0.06f);
            var f = new Font(Fluent.Ui, Math.Max(6f, u * 0.24f), false);
                foreach (var k in keys)
                {
                    var r = new RectangleF(ox + k.X * u + pad, k.Y * u + pad, k.W * u - pad * 2, k.H * u - pad * 2);
                    bool down = Down.Contains(k.Id), ok = Tested.Contains(k.Id), bad = Chatter.Contains(k.Id);
                    Color fill = down ? P.Accent : bad ? Theme.Mix(P.Surface2, P.Warning, 0.45f) : ok ? Theme.Mix(P.Surface2, P.Success, 0.35f) : P.Surface2;
                    Theme.FillRound(g, fill, r, u * 0.12f);
                    Theme.DrawRound(g, down ? P.Accent : bad ? P.Warning : ok ? P.Success : P.Border, r, u * 0.12f);
                    DrawT(g, k.Label, f, Rectangle.Round(r), down ? P.AccentText : P.Text, CenterMid | TextFormatFlags.EndEllipsis);
                }
        }
    }

    /// <summary>WH_KEYBOARD_LL hook that forwards keys to a view while 'owner' is the foreground window. Never swallows keys.</summary>
    public sealed class KeyHook : IDisposable
    {
        [StructLayout(LayoutKind.Sequential)]
        struct KBDLLHOOKSTRUCT { public int vkCode, scanCode, flags; public uint time; public IntPtr extra; }
        delegate IntPtr HookProc(int code, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll", SetLastError = true)] static extern IntPtr SetWindowsHookEx(int id, HookProc proc, IntPtr mod, uint thread);
        [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr h, int code, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string name);

        readonly HookProc proc;      // kept alive for the lifetime of the hook
        IntPtr hook;
        readonly System.Windows.Window owner;
        IntPtr ownerHwnd;
        readonly Action<int, int, bool, bool, uint> sink;

        public KeyHook(System.Windows.Window owner, Action<int, int, bool, bool, uint> sink)
        {
            this.owner = owner; this.sink = sink;
            ownerHwnd = new System.Windows.Interop.WindowInteropHelper(owner).Handle;
            proc = Proc;
            using (var p = Process.GetCurrentProcess()) using (var m = p.MainModule)
                hook = SetWindowsHookEx(13 /*WH_KEYBOARD_LL*/, proc, GetModuleHandle(m.ModuleName), 0);
        }

        public bool Active { get { return hook != IntPtr.Zero; } }

        IntPtr Proc(int code, IntPtr wParam, IntPtr lParam)
        {
            if (code >= 0)
            {
                try
                {
                    IntPtr fg = GetForegroundWindow();
                    if (ownerHwnd == IntPtr.Zero) ownerHwnd = new System.Windows.Interop.WindowInteropHelper(owner).Handle;
                    if (ownerHwnd != IntPtr.Zero && fg == ownerHwnd)
                    {
                        var k = (KBDLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(KBDLLHOOKSTRUCT));
                        int msg = wParam.ToInt32();
                        bool down = msg == 0x100 || msg == 0x104;
                        if (down || msg == 0x101 || msg == 0x105)
                            sink(k.vkCode, k.scanCode, (k.flags & 1) != 0, down, k.time);
                    }
                }
                catch (Exception) { }
            }
            return CallNextHookEx(hook, code, wParam, lParam);
        }

        public void Dispose()
        {
            if (hook != IntPtr.Zero) { UnhookWindowsHookEx(hook); hook = IntPtr.Zero; }
        }
    }
}
