using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace FoxideDisk
{
    /// <summary>
    /// Lighting zones of NVIDIA cards through the public NvAPI calls (NvAPI_GPU_ClientIllumZones*, nvapi.h). Works on cards whose maker
    /// connected the light to the driver (Founders Edition and part of the others); the rest report no zones.
    /// </summary>
    sealed class NvLights
    {
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate IntPtr QueryFn(uint id);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int InitFn();
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int EnumFn([Out] IntPtr[] gpus, out int count);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int NameFn(IntPtr gpu, [Out] byte[] name);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] internal delegate int BufFn(IntPtr gpu, [In, Out] byte[] data);

        List<LightDevice> found;
        public string Report = "";        // what the driver answered, for diagnostics

        static T Get<T>(QueryFn q, uint id) where T : class
        {
            IntPtr p = q(id);
            return p == IntPtr.Zero ? null : Marshal.GetDelegateForFunctionPointer(p, typeof(T)) as T;
        }

        /// <summary>Cards do not come and go: one search is enough.</summary>
        public IEnumerable<LightDevice> Scan()
        {
            if (found != null) return found;
            found = new List<LightDevice>();
            IntPtr lib = HwNative.Load(System.IO.Path.Combine(Environment.SystemDirectory, IntPtr.Size == 8 ? "nvapi64.dll" : "nvapi.dll"));
            if (lib == IntPtr.Zero) { Report = "no nvapi"; return found; }
            var q = HwNative.Fn<QueryFn>(lib, "nvapi_QueryInterface"); if (q == null) return found;
            var init = Get<InitFn>(q, 0x0150E828); var en = Get<EnumFn>(q, 0xE5AC921F); var name = Get<NameFn>(q, 0xCEEE8E9F);
            var info = Get<BufFn>(q, 0x4B81241B); var get = Get<BufFn>(q, 0x3DBF5764); var set = Get<BufFn>(q, 0x197D065E);
            if (init == null || en == null || info == null || get == null || set == null || init() != 0) { Report = "no illumination calls"; return found; }
            var h = new IntPtr[64]; int n;
            if (en(h, out n) != 0) return found;
            for (int i = 0; i < n && i < 64; i++)
            {
                var b = new byte[64]; string title = "NVIDIA";
                if (name != null && name(h[i], b) == 0) title = Encoding.ASCII.GetString(b).Split('\0')[0].Trim();
                if (title.Length > 0 && title.IndexOf("NVIDIA", StringComparison.OrdinalIgnoreCase) < 0) title = "NVIDIA " + title;
                var d = new NvLight(h[i], get, set);
                int rc = d.Init(info);
                Report += title + ": info " + rc + ", zones " + d.Zones + "; ";
                if (rc != 0 || d.Zones == 0) continue;
                d.Name = title; d.Key = LightCfgs.Key("nv " + title);
                found.Add(d);
            }
            return found;
        }
    }

    sealed class NvLight : LightDevice
    {
        // sizes from nvapi.h: 32 zones, every structure ends with 64 reserved bytes
        const int InfoHead = 72, InfoZone = 140, CtlHead = 76, CtlZone = 200, Max = 32;
        readonly IntPtr gpu; readonly NvLights.BufFn get, set;
        public int Zones;

        public NvLight(IntPtr gpu, NvLights.BufFn get, NvLights.BufFn set)
        {
            this.gpu = gpu; this.get = get; this.set = set;
            Source = "nvidia"; Type = 2;
            MinMs = 100;                 // every frame is a slow I2C exchange on the card
        }

        static byte[] Buf(int size) { var b = new byte[size]; BitConverter.GetBytes(size | 1 << 16).CopyTo(b, 0); return b; }

        public int Init(NvLights.BufFn info)
        {
            var b = Buf(InfoHead + InfoZone * Max);
            int rc = info(gpu, b);
            if (rc != 0) return rc;
            Zones = Math.Min(Max, BitConverter.ToInt32(b, 4));
            bool color = false;
            for (int i = 0; i < Zones; i++) { int t = BitConverter.ToInt32(b, InfoHead + i * InfoZone); color |= t == 1 || t == 3; }
            BrightnessOnly = !color;
            if (Zones > 0)
            {
                Pos = new double[Zones];
                for (int i = 0; i < Zones; i++) Pos[i] = Zones == 1 ? 0.5 : i / (double)(Zones - 1);
            }
            return 0;
        }

        byte[] Control(bool defaults)
        {
            var b = Buf(CtlHead + CtlZone * Max);
            b[4] = (byte)(defaults ? 1 : 0);
            Check(get(gpu, b));
            b[4] = 0;                    // always write the current values, never the factory ones
            return b;
        }

        static void Check(int rc) { if (rc != 0) throw new InvalidOperationException("NvAPI " + rc); }

        /// <summary>Manual mode of one zone: colour at full scale plus brightness in percent.</summary>
        public static void Fill(byte[] b, int o, int rgb)
        {
            int type = BitConverter.ToInt32(b, o);
            int r = rgb >> 16 & 255, g = rgb >> 8 & 255, bl = rgb & 255, max = Math.Max(r, Math.Max(g, bl));
            byte pct = (byte)Math.Round(max * 100 / 255.0);
            BitConverter.GetBytes(0).CopyTo(b, o + 4);        // NV_GPU_CLIENT_ILLUM_CTRL_MODE_MANUAL
            Array.Clear(b, o + 8, 64);
            int d = o + 8;
            if (type == 1 || type == 3)
            {
                b[d] = (byte)(max == 0 ? 0 : r * 255 / max); b[d + 1] = (byte)(max == 0 ? 0 : g * 255 / max); b[d + 2] = (byte)(max == 0 ? 0 : bl * 255 / max);
                b[d + (type == 3 ? 4 : 3)] = pct;             // RGBW has the white channel before the brightness
            }
            else b[d] = pct;
        }

        public override void Show(int[] rgb)
        {
            var b = Control(false);
            int n = Math.Min(Zones, BitConverter.ToInt32(b, 8));
            for (int i = 0; i < n; i++) Fill(b, CtlHead + i * CtlZone, rgb[i]);
            Check(set(gpu, b));
        }

        public override void Release() { Check(set(gpu, Control(true))); }
    }
}
