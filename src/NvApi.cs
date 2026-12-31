using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace FoxideDisk
{
    /// <summary>
    /// NVIDIA readings that NVML does not have: hot spot and memory junction temperatures, core voltage (nvapi64.dll).
    /// The two calls are not documented by NVIDIA; a card or driver that rejects them simply gives no values. Read only.
    /// </summary>
    sealed class HwNvApi
    {
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate IntPtr QueryFn(uint id);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int InitFn();
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int EnumFn([Out] IntPtr[] gpus, out int count);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int BusFn(IntPtr gpu, out uint bus);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int BufFn(IntPtr gpu, [In, Out] int[] data);

        sealed class Card { public IntPtr H; public uint Mask; public bool NoVolt; }
        readonly Dictionary<int, Card> cards = new Dictionary<int, Card>();      // by PCI bus number
        BufFn thermal, volt;

        static T Get<T>(QueryFn q, uint id) where T : class
        {
            IntPtr p = q(id);
            return p == IntPtr.Zero ? null : Marshal.GetDelegateForFunctionPointer(p, typeof(T)) as T;
        }

        public static HwNvApi Open()
        {
            IntPtr lib = HwNative.Load(System.IO.Path.Combine(Environment.SystemDirectory, IntPtr.Size == 8 ? "nvapi64.dll" : "nvapi.dll"));
            if (lib == IntPtr.Zero) return null;
            var q = HwNative.Fn<QueryFn>(lib, "nvapi_QueryInterface"); if (q == null) return null;
            var init = Get<InitFn>(q, 0x0150E828); var en = Get<EnumFn>(q, 0xE5AC921F); var bus = Get<BusFn>(q, 0x1BE0B8E5);
            if (init == null || en == null || bus == null || init() != 0) return null;
            var a = new HwNvApi { thermal = Get<BufFn>(q, 0x65FE3AAD), volt = Get<BufFn>(q, 0x465F9BCF) };
            var h = new IntPtr[64]; int n;
            if (en(h, out n) != 0) return null;
            for (int i = 0; i < n && i < 64; i++)
            {
                uint b; if (bus(h[i], out b) != 0) continue;
                var c = new Card { H = h[i] };
                // the call fails when the mask names a sensor the card does not have — find the widest accepted one
                if (a.thermal != null)
                    for (int bit = 0; bit < 32; bit++)
                    {
                        if (a.Thermal(c.H, 1u << bit) == null) break;
                        c.Mask |= 1u << bit;
                    }
                a.cards[(int)b] = c;
            }
            return a.cards.Count > 0 ? a : null;
        }

        /// <summary>Temperatures by sensor number, 1/256 °C.</summary>
        int[] Thermal(IntPtr gpu, uint mask)
        {
            var d = new int[42];        // version, mask, 8 reserved, 32 temperatures
            d[0] = d.Length * 4 | (2 << 16); d[1] = unchecked((int)mask);
            return thermal(gpu, d) == 0 ? d : null;
        }

        static double? T(int[] d, int i) { double t = d[10 + i] / 256.0; return t > 5 && t < 150 ? Math.Round(t, 1) : (double?)null; }

        public void Read(int bus, GpuLive r)
        {
            Card c; if (!cards.TryGetValue(bus, out c)) return;
            try
            {
                if (c.Mask != 0)
                {
                    var d = Thermal(c.H, c.Mask);
                    if (d != null)
                    {
                        double? hot = T(d, 1), mem = T(d, 9);
                        // a hot spot cooler than the edge sensor is a different sensor, not a hot spot
                        if (hot != null && (r.TempC == null || hot >= r.TempC - 3)) r.HotSpotC = hot;
                        if (mem != null) r.MemTempC = mem;
                    }
                }
                if (volt != null && !c.NoVolt)
                {
                    var v = new int[19]; v[0] = 76 | (1 << 16);
                    if (volt(c.H, v) != 0) c.NoVolt = true;
                    else if (v[10] >= 300000 && v[10] <= 2000000) r.VoltageV = v[10] / 1e6;
                }
            }
            catch { }
        }
    }
}
