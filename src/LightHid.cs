using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace FoxideDisk
{
    /// <summary>
    /// HID LampArray devices — the open standard behind Windows Dynamic Lighting (HID Usage Tables, page 0x59): keyboards, mice,
    /// headsets, cases and some motherboards. Report numbers differ between devices, so they are taken from the report descriptor.
    /// </summary>
    sealed class HidLamps
    {
        readonly Dictionary<string, HidLamp> open = new Dictionary<string, HidLamp>();
        readonly HashSet<string> other = new HashSet<string>();      // HID interfaces that are not lamps: do not open them again

        public IEnumerable<LightDevice> Scan()
        {
            var paths = Hid.Paths();
            foreach (var gone in open.Keys.Where(p => !paths.Contains(p)).ToList()) { open[gone].Dispose(); open.Remove(gone); }
            other.RemoveWhere(p => !paths.Contains(p));
            foreach (var p in paths)
            {
                if (open.ContainsKey(p) || other.Contains(p)) continue;
                HidLamp l = null;
                try { l = HidLamp.Open(p); } catch (Exception) { }
                if (l != null) open[p] = l; else other.Add(p);
            }
            return open.Values.OrderBy(l => l.Name).ToList();
        }
    }

    sealed class HidLamp : LightDevice
    {
        const ushort Page = 0x59;
        SafeFileHandle h; IntPtr pp; int len;
        Hid.ValueCaps[] caps;
        Hid.ValueCaps cStart, cAuto; Hid.ValueCaps? cMulti;
        int multi;                         // lamps in one multi-update report, 0 — not usable
        int[] levels = { 255, 255, 255, 255 };

        public static HidLamp Open(string path)
        {
            // access 0 is enough for feature reports and works for interfaces Windows keeps for itself
            var h = Native.CreateFile(path, Native.GENERIC_READ | Native.GENERIC_WRITE, 3, IntPtr.Zero, Native.OPEN_EXISTING, 0, IntPtr.Zero);
            if (h.IsInvalid) { h.Dispose(); h = Native.CreateFile(path, 0, 3, IntPtr.Zero, Native.OPEN_EXISTING, 0, IntPtr.Zero); }
            if (h.IsInvalid) { h.Dispose(); return null; }
            var d = new HidLamp { h = h, Source = "hid" };
            try { if (d.Init()) return d; }
            catch (Exception) { }
            d.Dispose();
            return null;
        }

        bool Init()
        {
            if (!Hid.HidD_GetPreparsedData(h, out pp)) return false;
            Hid.Caps c;
            if (Hid.HidP_GetCaps(pp, out c) != Hid.Ok || c.UsagePage != Page || c.Usage != 1 || c.FeatureLen == 0) return false;
            len = c.FeatureLen;
            ushort n = c.FeatureValueCaps;
            caps = new Hid.ValueCaps[n];
            if (n == 0 || Hid.HidP_GetValueCaps(2, caps, ref n, pp) != Hid.Ok) return false;

            var width = Cap(0x04); var req = CapIn(0x21, 0x20); var resp = Cap(0x23);
            var start = Cap(0x61); var auto = Cap(0x71);
            if (width == null || start == null || auto == null) return false;
            cStart = start.Value; cAuto = auto.Value;

            var a = Get(width.Value.ReportID);
            int count = (int)Val(a, width.Value, 0x03);
            if (count < 1 || count > 4096) return false;
            var kind = Cap(0x07); var upd = Cap(0x08);
            if (kind.HasValue) Type = TypeOf((int)Val(a, kind.Value, 0x07));
            if (upd.HasValue) MinMs = (int)Math.Max(33, Math.Min(1000, Val(a, upd.Value, 0x08) / 1000));

            // place of every lamp (for the wave) and the number of brightness levels
            var x = new double[count];
            for (int i = 0; i < count; i++) x[i] = i;
            if (req.HasValue && resp.HasValue && count > 0)
                try
                {
                    var r = New(req.Value.ReportID); Put(r, req.Value, 0x21, 0); Send(r);
                    for (int i = 0; i < count; i++)
                    {
                        var b = Get(resp.Value.ReportID);         // the device moves to the next lamp after every answer
                        int id = (int)Val(b, resp.Value, 0x21);
                        if (id < 0 || id >= count) break;
                        x[id] = Val(b, resp.Value, 0x23);
                        if (i == 0) for (int ch = 0; ch < 4; ch++) levels[ch] = (int)Math.Max(1, Math.Min(255, Val(b, resp.Value, (ushort)(0x28 + ch))));
                    }
                }
                catch (Exception) { for (int i = 0; i < count; i++) x[i] = i; }
            double min = x.Min(), span = x.Max() - min;
            Pos = x.Select(v => span > 0 ? (v - min) / span : 0.5).ToArray();

            // multi-update report in the layout of the standard: count, flags, ids[N] (16 bit), RGBI[N] (8 bit)
            cMulti = CapIn(0x21, 0x50);
            if (cMulti.HasValue && cMulti.Value.BitSize == 16)
            {
                int slots = caps.Where(v => v.ReportID == cMulti.Value.ReportID && v.Has(0x21)).Sum(v => v.ReportCount);
                int bits = caps.Where(v => v.ReportID == cMulti.Value.ReportID && !v.Has(0x21)).Sum(v => v.BitSize * v.ReportCount * (v.IsRange != 0 ? v.UsageMax - v.UsageMin + 1 : 1));
                if (slots > 1 && slots <= 64 && 3 + slots * 6 <= len && bits == 16 + slots * 32) multi = slots;
            }

            var at = new Hid.Attributes { Size = Marshal.SizeOf(typeof(Hid.Attributes)) };
            Hid.HidD_GetAttributes(h, ref at);
            string product = Hid.Text(h, Hid.HidD_GetProductString), maker = Hid.Text(h, Hid.HidD_GetManufacturerString), serial = Hid.Text(h, Hid.HidD_GetSerialNumberString);
            string id4 = at.VendorID.ToString("X4") + ":" + at.ProductID.ToString("X4");
            Name = product.Length == 0 ? id4 : maker.Length > 0 && product.IndexOf(maker, StringComparison.OrdinalIgnoreCase) < 0 ? maker + " " + product : product;
            Key = LightCfgs.Key("hid " + id4 + " " + serial);
            return true;
        }

        static int TypeOf(int kind)          // LampArrayKind → OpenRGB device types
        {
            switch (kind)
            {
                case 1: return 5;            // keyboard
                case 2: return 6;            // mouse
                case 3: return 10;           // game controller
                case 5: return 11;           // scene
                case 7: return 15;           // chassis
                case 11: return 8;           // headset
                default: return 17;
            }
        }

        Hid.ValueCaps? Cap(ushort usage) { foreach (var v in caps) if (v.UsagePage == Page && v.Has(usage)) return v; return null; }
        Hid.ValueCaps? CapIn(ushort usage, ushort collection) { foreach (var v in caps) if (v.UsagePage == Page && v.Has(usage) && v.LinkUsage == collection) return v; return null; }

        byte[] New(byte id) { var b = new byte[len]; b[0] = id; return b; }
        byte[] Get(byte id)
        {
            var b = New(id);
            if (!Hid.HidD_GetFeature(h, b, b.Length)) throw new Win32Exception(Marshal.GetLastWin32Error());
            return b;
        }
        void Send(byte[] b) { if (!Hid.HidD_SetFeature(h, b, b.Length)) throw new Win32Exception(Marshal.GetLastWin32Error()); }

        /// <summary>Fields are addressed by the collection of a neighbour: the same usage may live in several reports.</summary>
        uint Val(byte[] b, Hid.ValueCaps near, ushort usage)
        {
            uint v;
            if (Hid.HidP_GetUsageValue(2, Page, near.LinkCollection, usage, out v, pp, b, (uint)b.Length) != Hid.Ok) throw new InvalidOperationException("HID usage " + usage.ToString("X2"));
            return v;
        }
        void Put(byte[] b, Hid.ValueCaps near, ushort usage, uint v)
        {
            if (Hid.HidP_SetUsageValue(2, Page, near.LinkCollection, usage, v, pp, b, (uint)b.Length) != Hid.Ok) throw new InvalidOperationException("HID usage " + usage.ToString("X2"));
        }

        void Autonomous(bool on) { var b = New(cAuto.ReportID); Put(b, cAuto, 0x71, on ? 1u : 0u); Send(b); }

        byte Ch(int rgb, int ch) { return (byte)Math.Round((rgb >> (16 - ch * 8) & 255) * levels[ch] / 255.0); }

        void Range(int from, int to, int rgb, bool last)
        {
            var b = New(cStart.ReportID);
            Put(b, cStart, 0x55, last ? 1u : 0u);
            Put(b, cStart, 0x61, (uint)from); Put(b, cStart, 0x62, (uint)to);
            for (int ch = 0; ch < 3; ch++) Put(b, cStart, (ushort)(0x51 + ch), Ch(rgb, ch));
            Put(b, cStart, 0x54, (uint)levels[3]);
            Send(b);
        }

        public override void Show(int[] f)
        {
            if (!Held || Last == null) Autonomous(false);
            if (f.All(c => c == f[0])) { Range(0, f.Length - 1, f[0], true); return; }
            if (multi == 0)
            {
                // runs of equal colour, one report each
                for (int i = 0; i < f.Length; )
                {
                    int j = i; while (j + 1 < f.Length && f[j + 1] == f[i]) j++;
                    Range(i, j, f[i], j == f.Length - 1);
                    i = j + 1;
                }
                return;
            }
            for (int i = 0; i < f.Length; i += multi)
            {
                int n = Math.Min(multi, f.Length - i);
                var b = New(cMulti.Value.ReportID);
                b[1] = (byte)n; b[2] = (byte)(i + n >= f.Length ? 1 : 0);
                for (int k = 0; k < n; k++)
                {
                    b[3 + k * 2] = (byte)(i + k); b[4 + k * 2] = (byte)((i + k) >> 8);
                    int o = 3 + multi * 2 + k * 4;
                    for (int ch = 0; ch < 3; ch++) b[o + ch] = Ch(f[i + k], ch);
                    b[o + 3] = (byte)levels[3];
                }
                Send(b);
            }
        }

        public override void Release() { Autonomous(true); }

        public override void Dispose()
        {
            if (pp != IntPtr.Zero) { Hid.HidD_FreePreparsedData(pp); pp = IntPtr.Zero; }
            if (h != null) h.Dispose();
        }
    }

    static class Hid
    {
        public const int Ok = 0x00110000;

        [StructLayout(LayoutKind.Sequential)]
        public struct Attributes { public int Size; public ushort VendorID, ProductID, VersionNumber; }

        [StructLayout(LayoutKind.Sequential)]
        public unsafe struct Caps
        {
            public ushort Usage, UsagePage, InputLen, OutputLen, FeatureLen;
            public fixed ushort Reserved[17];
            public ushort LinkNodes, InputButtonCaps, InputValueCaps, InputDataIndices, OutputButtonCaps, OutputValueCaps, OutputDataIndices,
                          FeatureButtonCaps, FeatureValueCaps, FeatureDataIndices;
        }

        [StructLayout(LayoutKind.Sequential)]
        public unsafe struct ValueCaps
        {
            public ushort UsagePage; public byte ReportID, IsAlias;
            public ushort BitField, LinkCollection, LinkUsage, LinkUsagePage;
            public byte IsRange, IsStringRange, IsDesignatorRange, IsAbsolute, HasNull, Reserved;
            public ushort BitSize, ReportCount;
            public fixed ushort Reserved2[5];
            public uint UnitsExp, Units; public int LogicalMin, LogicalMax, PhysicalMin, PhysicalMax;
            public ushort UsageMin, UsageMax, StringMin, StringMax, DesignatorMin, DesignatorMax, DataIndexMin, DataIndexMax;
            public bool Has(ushort u) { return IsRange != 0 ? u >= UsageMin && u <= UsageMax : u == UsageMin; }
        }

        [StructLayout(LayoutKind.Sequential)]
        struct IfaceData { public int Size; public Guid Class; public int Flags; public IntPtr Reserved; }

        [DllImport("hid.dll")] static extern void HidD_GetHidGuid(out Guid g);
        [DllImport("hid.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.U1)] public static extern bool HidD_GetPreparsedData(SafeFileHandle h, out IntPtr pp);
        [DllImport("hid.dll")] [return: MarshalAs(UnmanagedType.U1)] public static extern bool HidD_FreePreparsedData(IntPtr pp);
        [DllImport("hid.dll")] [return: MarshalAs(UnmanagedType.U1)] public static extern bool HidD_GetAttributes(SafeFileHandle h, ref Attributes a);
        [DllImport("hid.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.U1)] public static extern bool HidD_GetFeature(SafeFileHandle h, [In, Out] byte[] b, int len);
        [DllImport("hid.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.U1)] public static extern bool HidD_SetFeature(SafeFileHandle h, [In] byte[] b, int len);
        [DllImport("hid.dll")] [return: MarshalAs(UnmanagedType.U1)] public static extern bool HidD_GetProductString(SafeFileHandle h, [Out] byte[] b, int len);
        [DllImport("hid.dll")] [return: MarshalAs(UnmanagedType.U1)] public static extern bool HidD_GetManufacturerString(SafeFileHandle h, [Out] byte[] b, int len);
        [DllImport("hid.dll")] [return: MarshalAs(UnmanagedType.U1)] public static extern bool HidD_GetSerialNumberString(SafeFileHandle h, [Out] byte[] b, int len);
        [DllImport("hid.dll")] public static extern int HidP_GetCaps(IntPtr pp, out Caps c);
        [DllImport("hid.dll")] public static extern int HidP_GetValueCaps(int type, [In, Out] ValueCaps[] v, ref ushort n, IntPtr pp);
        [DllImport("hid.dll")] public static extern int HidP_GetUsageValue(int type, ushort page, ushort link, ushort usage, out uint v, IntPtr pp, [In] byte[] report, uint len);
        [DllImport("hid.dll")] public static extern int HidP_SetUsageValue(int type, ushort page, ushort link, ushort usage, uint v, IntPtr pp, [In, Out] byte[] report, uint len);

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode)] static extern IntPtr SetupDiGetClassDevsW(ref Guid g, IntPtr en, IntPtr wnd, int flags);
        [DllImport("setupapi.dll")] static extern bool SetupDiEnumDeviceInterfaces(IntPtr set, IntPtr dev, ref Guid g, int i, ref IfaceData d);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode)] static extern bool SetupDiGetDeviceInterfaceDetailW(IntPtr set, ref IfaceData d, IntPtr detail, int size, out int need, IntPtr dev);
        [DllImport("setupapi.dll")] static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);

        public delegate bool StringFn(SafeFileHandle h, byte[] b, int len);
        public static string Text(SafeFileHandle h, StringFn fn)
        {
            var b = new byte[254];
            if (!fn(h, b, b.Length)) return "";
            string s = System.Text.Encoding.Unicode.GetString(b); int z = s.IndexOf('\0');
            return (z >= 0 ? s.Substring(0, z) : s).Trim();
        }

        /// <summary>Paths of all HID interfaces present now.</summary>
        public static HashSet<string> Paths()
        {
            var res = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Guid g; HidD_GetHidGuid(out g);
            IntPtr set = SetupDiGetClassDevsW(ref g, IntPtr.Zero, IntPtr.Zero, 0x12);       // PRESENT | DEVICEINTERFACE
            if (set == new IntPtr(-1)) return res;
            try
            {
                var d = new IfaceData { Size = Marshal.SizeOf(typeof(IfaceData)) };
                for (int i = 0; SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref g, i, ref d); i++)
                {
                    int need;
                    SetupDiGetDeviceInterfaceDetailW(set, ref d, IntPtr.Zero, 0, out need, IntPtr.Zero);
                    if (need <= 0) continue;
                    IntPtr buf = Marshal.AllocHGlobal(need);
                    try
                    {
                        Marshal.WriteInt32(buf, IntPtr.Size == 8 ? 8 : 6);
                        if (SetupDiGetDeviceInterfaceDetailW(set, ref d, buf, need, out need, IntPtr.Zero)) res.Add(Marshal.PtrToStringUni(IntPtr.Add(buf, 4)));
                    }
                    finally { Marshal.FreeHGlobal(buf); }
                }
            }
            finally { SetupDiDestroyDeviceInfoList(set); }
            return res;
        }
    }
}
