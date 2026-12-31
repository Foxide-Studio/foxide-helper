using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;

namespace FoxideDisk
{
    /// <summary>
    /// Client of the OpenRGB SDK server on this computer (127.0.0.1:6742, protocol 0–5). OpenRGB knows the closed protocols of
    /// motherboards, memory, graphics cards and peripherals; the program only asks it to show colours.
    /// </summary>
    sealed class OpenRgbClient : IDisposable
    {
        const int MaxProtocol = 5, MaxPacket = 16 * 1024 * 1024;
        public static int Port = 6742;
        TcpClient tcp; NetworkStream net;
        int protocol;
        bool reload = true;
        List<LightDevice> list = new List<LightDevice>();

        public bool Connected { get { return tcp != null; } }
        public volatile string Error;

        public IEnumerable<LightDevice> Scan()
        {
            try
            {
                if (tcp == null && !Connect()) return list = new List<LightDevice>();
                Pump();
                if (reload) Load();
                Error = null;
            }
            catch (Exception ex) { Error = ex.Message; Close(); list = new List<LightDevice>(); }
            return list;
        }

        bool Connect()
        {
            // a connection to a closed port takes Windows a noticeable time — it would make running effects stutter
            if (!IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Any(p => p.Port == Port)) return false;
            var t = new TcpClient(AddressFamily.InterNetwork);
            try
            {
                var ar = t.BeginConnect(IPAddress.Loopback, Port, null, null);
                if (!ar.AsyncWaitHandle.WaitOne(300)) { t.Close(); return false; }
                t.EndConnect(ar);
            }
            catch (SocketException) { t.Close(); return false; }
            t.NoDelay = true; t.SendTimeout = 3000; t.ReceiveTimeout = 3000;
            tcp = t; net = t.GetStream(); reload = true;
            Send(0, 50, Encoding.ASCII.GetBytes("Foxide Helper\0"));
            Send(0, 40, BitConverter.GetBytes(MaxProtocol));
            try { protocol = Math.Min(MaxProtocol, BitConverter.ToInt32(Wait(40), 0)); }
            catch (IOException) { protocol = 0; }                                       // servers before 0.5 do not answer
            return true;
        }

        void Close()
        {
            if (tcp != null) try { tcp.Close(); } catch (Exception) { }
            tcp = null; net = null; reload = true;
        }

        public void Dispose() { Close(); }

        internal void Send(int dev, int id, byte[] data)
        {
            if (net == null) throw new IOException("OpenRGB");
            var b = new byte[16 + data.Length];
            b[0] = (byte)'O'; b[1] = (byte)'R'; b[2] = (byte)'G'; b[3] = (byte)'B';
            BitConverter.GetBytes(dev).CopyTo(b, 4); BitConverter.GetBytes(id).CopyTo(b, 8); BitConverter.GetBytes(data.Length).CopyTo(b, 12);
            data.CopyTo(b, 16);
            try { net.Write(b, 0, b.Length); }
            catch (Exception) { Close(); throw; }
        }

        byte[] Read(int n)
        {
            var b = new byte[n]; int got = 0;
            while (got < n) { int k = net.Read(b, got, n - got); if (k <= 0) throw new EndOfStreamException("OpenRGB"); got += k; }
            return b;
        }

        byte[] Next(out int id)
        {
            var h = Read(16);
            if (h[0] != 'O' || h[1] != 'R' || h[2] != 'G' || h[3] != 'B') throw new InvalidDataException("OpenRGB: bad header");
            id = BitConverter.ToInt32(h, 8); int size = BitConverter.ToInt32(h, 12);
            if (size < 0 || size > MaxPacket) throw new InvalidDataException("OpenRGB: bad size");
            if (id == 100) reload = true;                  // the server's device list has changed
            return Read(size);
        }

        byte[] Wait(int want) { while (true) { int id; var d = Next(out id); if (id == want) return d; } }

        /// <summary>Read what the server has sent on its own; notice a closed connection.</summary>
        void Pump()
        {
            while (net.DataAvailable) { int id; Next(out id); }
            if (tcp.Client.Poll(0, SelectMode.SelectRead) && tcp.Client.Available == 0) throw new EndOfStreamException("OpenRGB");
        }

        void Load()
        {
            reload = false;
            Send(0, 0, new byte[0]);
            int n = BitConverter.ToInt32(Wait(0), 0);
            var res = new List<LightDevice>();
            for (int i = 0; i < n && i < 256; i++)
            {
                Send(i, 1, protocol >= 1 ? BitConverter.GetBytes(protocol) : new byte[0]);
                var data = Wait(1);
                try { var d = OrgLight.Parse(this, i, data, protocol); if (d != null) res.Add(d); }
                catch (Exception) { }                      // one odd device must not hide the rest
            }
            // the list is re-read when devices change: what was held before stays held, with the original look remembered
            foreach (OrgLight d in res)
            {
                var old = list.OfType<OrgLight>().FirstOrDefault(o => o.Same == d.Same && o.Held && !o.Taken);
                if (old != null) { old.Taken = true; d.TakeOver(old); }
            }
            list = res;
        }
    }

    sealed class OrgLight : LightDevice
    {
        sealed class Mode
        {
            public string Name; public int Index; public byte[] Raw;          // block as received: sent back with a few fields changed
            public int FlagsAt, SpeedAt, BrightAt, ColorModeAt, ColorsAt; public uint BrightMax;
            public uint Flags { get { return BitConverter.ToUInt32(Raw, FlagsAt); } }
            public int Colors { get { return BitConverter.ToUInt16(Raw, ColorsAt); } }
        }

        const uint HasBright = 1 << 4, PerLed = 1 << 5, OwnColor = 1 << 6, AutoSave = 1 << 9;
        readonly OpenRgbClient cl; readonly int index;
        Mode active, use, off; int[] was;
        public string Same; internal bool Taken;

        OrgLight(OpenRgbClient cl, int index) { this.cl = cl; this.index = index; Source = "openrgb"; MinMs = 50; }

        internal void TakeOver(OrgLight o) { Held = true; active = o.active; was = o.was; }

        sealed class Rd
        {
            public readonly byte[] B; public int P;
            public Rd(byte[] b) { B = b; }
            void Need(int n) { if (n < 0 || P + n > B.Length) throw new InvalidDataException("OpenRGB: short packet"); }
            public int I32() { Need(4); int v = BitConverter.ToInt32(B, P); P += 4; return v; }
            public int U16() { Need(2); int v = BitConverter.ToUInt16(B, P); P += 2; return v; }
            public string Str() { int n = U16(); Need(n); string s = Encoding.UTF8.GetString(B, P, n); P += n; return s.TrimEnd('\0').Trim(); }
            public void Skip(int n) { Need(n); P += n; }
        }

        static Mode ReadMode(Rd r, int v, int i)
        {
            int at = r.P;
            var m = new Mode { Index = i, Name = r.Str() };
            r.I32();                                                // value
            m.FlagsAt = r.P - at; r.I32();
            r.I32(); r.I32();                                       // speed min, max
            if (v >= 3) { r.I32(); m.BrightMax = (uint)r.I32(); }
            r.I32(); r.I32();                                       // colours min, max
            m.SpeedAt = r.P - at; r.I32();
            if (v >= 3) { m.BrightAt = r.P - at; r.I32(); }
            r.I32();                                                // direction
            m.ColorModeAt = r.P - at; r.I32();
            m.ColorsAt = r.P - at; int n = r.U16(); r.Skip(n * 4);
            m.Raw = new byte[r.P - at]; Array.Copy(r.B, at, m.Raw, 0, m.Raw.Length);
            return m;
        }

        public static OrgLight Parse(OpenRgbClient cl, int index, byte[] data, int v)
        {
            var r = new Rd(data); var d = new OrgLight(cl, index);
            r.I32();                                                // size
            d.Type = r.I32();
            d.Name = r.Str();
            string vendor = v >= 1 ? r.Str() : "";
            r.Str(); r.Str();                                       // description, version
            string serial = r.Str(); string location = r.Str();
            int modes = r.U16(), cur = r.I32();
            var ms = new List<Mode>();
            for (int i = 0; i < modes; i++) ms.Add(ReadMode(r, v, i));
            var pos = new List<double>();
            int zones = r.U16();
            for (int i = 0; i < zones; i++)
            {
                r.Str(); r.I32(); r.I32(); r.I32();
                int count = r.I32(), matrix = r.U16(), start = pos.Count;
                if (count < 0 || count > 65535) throw new InvalidDataException("OpenRGB: zone");
                for (int k = 0; k < count; k++) pos.Add(count == 1 ? 0.5 : k / (double)(count - 1));
                if (matrix >= 8)                                    // a keyboard: columns of the matrix are places from left to right
                {
                    int end = r.P + matrix, hh = r.I32(), ww = r.I32();
                    for (long k = 0; k < (matrix - 8) / 4; k++) { int led = r.I32(); if (ww > 1 && led >= 0 && led < count) pos[start + led] = k % ww / (double)(ww - 1); }
                    r.P = end;
                }
                else r.Skip(matrix);
                if (v >= 4) for (int s = r.U16(); s > 0; s--) { r.Str(); r.I32(); r.I32(); r.I32(); }
                if (v >= 5) r.I32();
            }
            int leds = r.U16();
            for (int i = 0; i < leds; i++) { r.Str(); r.I32(); }
            int colors = r.U16();
            d.was = new int[colors];
            for (int i = 0; i < colors; i++) d.was[i] = r.I32();

            if (colors == 0) return null;                           // an empty addressable header: nothing to light
            while (pos.Count < colors) pos.Add(0.5);
            d.Pos = pos.Take(colors).ToArray();
            d.active = ms.FirstOrDefault(m => m.Index == cur);
            // Direct is made for frames and is not stored in the device; anything that saves itself is used for one steady colour only
            Func<string, uint, Mode> pick = (name, flag) => ms.FirstOrDefault(m => string.Equals(m.Name, name, StringComparison.OrdinalIgnoreCase) && (m.Flags & flag) != 0);
            d.use = pick("Direct", PerLed) ?? ms.FirstOrDefault(m => string.Equals(m.Name, "Custom", StringComparison.OrdinalIgnoreCase) && (m.Flags & PerLed) != 0 && (m.Flags & AutoSave) == 0);
            d.Live = d.use != null;
            if (d.use == null) d.use = pick("Static", PerLed | OwnColor) ?? ms.FirstOrDefault(m => (m.Flags & PerLed) != 0) ?? null;
            d.off = d.Live ? null : ms.FirstOrDefault(m => string.Equals(m.Name, "Off", StringComparison.OrdinalIgnoreCase));
            if (d.use == null) return null;
            string id = serial.Length > 0 ? serial : location;
            if (vendor.Length > 0 && d.Name.IndexOf(vendor, StringComparison.OrdinalIgnoreCase) < 0) d.Name = vendor + " " + d.Name;
            d.Same = d.Name + "|" + id;
            // HID paths change with the port; the name is enough there (identical devices are numbered by the engine)
            d.Key = LightCfgs.Key("org " + d.Name + (serial.Length > 0 ? " " + serial : ""));
            return d;
        }

        void SetMode(Mode m, int? colorMode, int? color)
        {
            var raw = (byte[])m.Raw.Clone();
            if (colorMode.HasValue) BitConverter.GetBytes(colorMode.Value).CopyTo(raw, m.ColorModeAt);
            if (colorMode.HasValue && m.BrightAt > 0 && (m.Flags & HasBright) != 0) BitConverter.GetBytes(m.BrightMax).CopyTo(raw, m.BrightAt);
            if (color.HasValue) for (int i = 0; i < m.Colors; i++) BitConverter.GetBytes(color.Value).CopyTo(raw, m.ColorsAt + 2 + i * 4);
            var b = new byte[8 + raw.Length];
            BitConverter.GetBytes(b.Length).CopyTo(b, 0); BitConverter.GetBytes(m.Index).CopyTo(b, 4); raw.CopyTo(b, 8);
            cl.Send(index, 1101, b);
        }

        void SetLeds(int[] c)            // c in the byte order of OpenRGB: 0x00BBGGRR
        {
            var b = new byte[6 + c.Length * 4];
            BitConverter.GetBytes(b.Length).CopyTo(b, 0); BitConverter.GetBytes((ushort)c.Length).CopyTo(b, 4);
            for (int i = 0; i < c.Length; i++) BitConverter.GetBytes(c[i]).CopyTo(b, 6 + i * 4);
            cl.Send(index, 1050, b);
        }

        static int Bgr(int rgb) { return (rgb & 255) << 16 | rgb & 0xFF00 | rgb >> 16 & 255; }

        public override void Show(int[] f)
        {
            if (off != null && f.All(c => c == 0)) { SetMode(off, null, null); return; }
            if ((use.Flags & PerLed) != 0)
            {
                if (Last == null || !Live) SetMode(use, 1, null);
                SetLeds(f.Select(Bgr).ToArray());
            }
            else SetMode(use, 2, Bgr(f[0]));
        }

        public override void Release()
        {
            if (active == null) return;
            SetMode(active, null, null);
            if (BitConverter.ToInt32(active.Raw, active.ColorModeAt) == 1 && was.Length > 0) SetLeds(was);
        }
    }
}
