using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;

namespace FoxideDisk
{
    /// <summary>Lighting settings of one device. Mode "none" — the program does not touch the device at all.</summary>
    public sealed class LightCfg
    {
        public string Mode = "none";     // none | off | static | breath | cycle | wave | temp
        public int Color = 0x0078FF;     // RRGGBB
        public int Bright = 100;         // 10..100 %
        public int Speed = 50;           // 1..100
        public string Src = "max";       // temperature source of the "temp" mode: cpu | gpu | max

        public LightCfg Copy() { return (LightCfg)MemberwiseClone(); }
        public bool Animated { get { return Mode == "breath" || Mode == "cycle" || Mode == "wave" || Mode == "temp"; } }

        public override string ToString()
        {
            return Mode + "#" + Color.ToString("X6") + "#" + Bright + "#" + Speed + "#" + Src;
        }
    }

    /// <summary>Settings.Lights: key#mode#RRGGBB#bright#speed#src;…</summary>
    public static class LightCfgs
    {
        public static readonly string[] Modes = { "none", "off", "static", "breath", "cycle", "wave", "temp" };
        static readonly object gate = new object();
        static Dictionary<string, LightCfg> map;

        static Dictionary<string, LightCfg> Map { get { return map ?? (map = Parse(Settings.Lights)); } }

        public static Dictionary<string, LightCfg> Parse(string text)
        {
            var d = new Dictionary<string, LightCfg>();
            foreach (var part in (text ?? "").Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var a = part.Split('#');
                int color, bright, speed;
                if (a.Length < 6 || Array.IndexOf(Modes, a[1]) < 0) continue;
                if (!int.TryParse(a[2], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out color)) continue;
                if (!int.TryParse(a[3], out bright) || !int.TryParse(a[4], out speed)) continue;
                d[a[0]] = new LightCfg
                {
                    Mode = a[1], Color = color & 0xFFFFFF, Bright = Math.Max(10, Math.Min(100, bright)), Speed = Math.Max(1, Math.Min(100, speed)),
                    Src = a[5] == "cpu" || a[5] == "gpu" ? a[5] : "max"
                };
            }
            return d;
        }

        public static LightCfg Get(string key) { lock (gate) { LightCfg c; return Map.TryGetValue(key, out c) ? c.Copy() : new LightCfg(); } }

        public static void Set(string key, LightCfg c)
        {
            lock (gate)
            {
                Map[key] = c.Copy();
                // an untouched device leaves no trace in the settings
                Settings.Lights = string.Join(";", Map.Where(k => k.Value.Mode != "none").Select(k => k.Key + "#" + k.Value).ToArray());
            }
            Settings.Save();
        }

        public static bool AnyActive { get { lock (gate) return Map.Values.Any(c => c.Mode != "none"); } }

        /// <summary>Device names go into the key: remove the separators of the settings format.</summary>
        public static string Key(string s)
        {
            return new string((s ?? "").Select(ch => ch == '#' || ch == ';' || ch < 32 ? '_' : ch).ToArray()).Trim();
        }
    }

    /// <summary>Frame of an effect: pure functions of time, no hardware.</summary>
    public static class LightFx
    {
        public static int Hsv(double h, double s, double v)
        {
            h = (h % 1 + 1) % 1 * 6;
            int i = (int)h % 6; double f = h - Math.Floor(h), p = v * (1 - s), q = v * (1 - s * f), t = v * (1 - s * (1 - f));
            double r, g, b;
            switch (i)
            {
                case 0: r = v; g = t; b = p; break;
                case 1: r = q; g = v; b = p; break;
                case 2: r = p; g = v; b = t; break;
                case 3: r = p; g = q; b = v; break;
                case 4: r = t; g = p; b = v; break;
                default: r = v; g = p; b = q; break;
            }
            return Rgb(r * 255, g * 255, b * 255);
        }

        public static void ToHsv(int rgb, out double h, out double s, out double v)
        {
            double r = (rgb >> 16 & 255) / 255.0, g = (rgb >> 8 & 255) / 255.0, b = (rgb & 255) / 255.0;
            double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b)), d = max - min;
            v = max; s = max <= 0 ? 0 : d / max;
            if (d <= 0) h = 0;
            else if (max == r) h = ((g - b) / d + 6) % 6 / 6;
            else if (max == g) h = ((b - r) / d + 2) / 6;
            else h = ((r - g) / d + 4) / 6;
        }

        static int B8(double v) { return (int)Math.Round(Math.Max(0, Math.Min(255, v))); }
        static int Rgb(double r, double g, double b) { return B8(r) << 16 | B8(g) << 8 | B8(b); }
        static int Scale(int rgb, double k) { return Rgb((rgb >> 16 & 255) * k, (rgb >> 8 & 255) * k, (rgb & 255) * k); }

        /// <summary>Length of one effect cycle, seconds: 16 s at speed 1 … 1.5 s at speed 100.</summary>
        public static double Period(int speed) { return 16 * Math.Pow(1.5 / 16, (Math.Max(1, Math.Min(100, speed)) - 1) / 99.0); }

        /// <summary>40 °C and colder — blue, 60 — green, 75 — yellow, 90 and hotter — red.</summary>
        public static int TempColor(double t)
        {
            double[] at = { 40, 60, 75, 90 }, hue = { 0.62, 0.36, 0.14, 0 };
            if (t <= at[0]) return Hsv(hue[0], 1, 1);
            for (int i = 1; i < at.Length; i++)
                if (t <= at[i]) return Hsv(hue[i - 1] + (hue[i] - hue[i - 1]) * (t - at[i - 1]) / (at[i] - at[i - 1]), 1, 1);
            return Hsv(0, 1, 1);
        }

        /// <summary>Colours of all LEDs. pos — place of each LED from left to right, 0..1; temp — null when there is no reading.</summary>
        public static int[] Frame(LightCfg c, double[] pos, double time, double? temp)
        {
            int n = pos.Length;
            var f = new int[n];
            double k = c.Bright / 100.0, ph = time / Period(c.Speed);
            if (c.Mode == "wave")
            {
                for (int i = 0; i < n; i++) f[i] = Hsv(pos[i] * 0.8 - ph, 1, k);
                return f;
            }
            int one;
            switch (c.Mode)
            {
                case "static": one = Scale(c.Color, k); break;
                case "breath": one = Scale(c.Color, k * (0.04 + 0.96 * (0.5 - 0.5 * Math.Cos(ph * 2 * Math.PI)))); break;
                case "cycle": one = Hsv(ph, 1, k); break;
                case "temp": one = temp.HasValue ? Scale(TempColor(Math.Round(temp.Value)), k) : Scale(0xFFFFFF, k * 0.3); break;
                default: one = 0; break;     // off
            }
            for (int i = 0; i < n; i++) f[i] = one;
            return f;
        }
    }

    /// <summary>One lit device. All methods are called on the LightEngine thread only.</summary>
    public abstract class LightDevice : IDisposable
    {
        public string Key, Name, Source;          // Source: hid | nvidia | openrgb
        public int Type = -1;                     // OpenRGB device type numbers, -1 — unknown
        public double[] Pos = { 0.5 };            // LEDs from left to right, 0..1
        public bool Live = true;                  // can take a stream of frames (effects); false — a single saved colour only
        public bool BrightnessOnly;               // the colour is fixed by the maker
        public int MinMs = 40;                    // shortest interval between frames
        public int Count { get { return Pos.Length; } }

        public abstract void Show(int[] rgb);
        /// <summary>Give the light back: the effect of the device itself, as before the program took it.</summary>
        public abstract void Release();
        public virtual void Dispose() { }

        // engine state
        internal bool Held; internal int[] Last; internal double NextAt; internal int Fails;
        public volatile string Error;
        public volatile int[] View;               // last frame, for the preview in the window
    }

    /// <summary>
    /// Finds lit devices and shows the chosen effects on its own thread. Runs while the program is open
    /// (including the tray) and only if the user has picked an effect or opened the Lighting tab.
    /// </summary>
    public sealed class LightEngine : IDisposable
    {
        readonly Func<string, double?> temp;
        readonly HidLamps hid = new HidLamps();
        readonly NvLights nv = new NvLights();
        readonly OpenRgbClient org = new OpenRgbClient();
        readonly ManualResetEvent wake = new ManualResetEvent(false);
        Thread thread;
        volatile bool stop, scanNow = true;
        volatile LightDevice[] devices = new LightDevice[0];

        public LightDevice[] Devices { get { return devices; } }
        public volatile bool Watching;            // the Lighting tab is open: look for new devices more often
        public volatile int Scans;                // finished scans; 0 — still searching
        public bool OpenRgbConnected { get { return org.Connected; } }
        public string OpenRgbError { get { return org.Error; } }

        public LightEngine(Func<string, double?> temp) { this.temp = temp; }

        public void Start()
        {
            if (thread != null) return;
            thread = new Thread(Run) { IsBackground = true, Name = "lights" };
            thread.Start();
        }

        public void Rescan() { scanNow = true; wake.Set(); }
        public void Changed() { wake.Set(); }

        void Scan()
        {
            var list = new List<LightDevice>();
            // one failing source must not hide the others
            try { list.AddRange(hid.Scan()); } catch (Exception) { }
            try { list.AddRange(nv.Scan()); } catch (Exception) { }
            try { list.AddRange(org.Scan()); } catch (Exception) { }
            // two identical devices get different keys
            var seen = new Dictionary<string, int>();
            foreach (var d in list)
            {
                string k = d.Key.Split('\t')[0]; int n;
                seen.TryGetValue(k, out n); seen[k] = ++n;
                d.Key = n > 1 ? k + "\t" + n : k;
            }
            devices = list.ToArray();
            Scans++;
        }

        void Run()
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            double nextScan = 0;
            DateTime wall = DateTime.UtcNow;
            while (!stop)
            {
                wake.Reset();
                double now = clock.Elapsed.TotalSeconds;
                // after sleep the devices start with their own effect again
                if ((DateTime.UtcNow - wall).TotalSeconds > 15) { foreach (var d in devices) d.Last = null; scanNow = true; }
                wall = DateTime.UtcNow;
                if (scanNow || now >= nextScan)
                {
                    scanNow = false;
                    if (Watching || LightCfgs.AnyActive || Scans == 0) Scan();
                    now = clock.Elapsed.TotalSeconds;
                    nextScan = now + (Watching ? 5 : 20);
                }
                bool fast = false;
                foreach (var d in devices)
                {
                    if (stop) break;
                    if (now < d.NextAt) { fast |= d.Held && d.Fails == 0; continue; }
                    try { fast |= Step(d, now); d.Fails = 0; d.Error = null; }
                    catch (Exception ex)
                    {
                        d.Error = ex.Message; d.Last = null;
                        d.NextAt = now + Math.Min(60, 3 * ++d.Fails);
                    }
                }
                wake.WaitOne(fast ? 25 : 300);
            }
            foreach (var d in devices)
            {
                // a steady colour stays on after exit; an effect nobody drives any more is given back to the device
                try { if (d.Held && LightCfgs.Get(d.Key).Animated) d.Release(); } catch (Exception) { }
                try { d.Dispose(); } catch (Exception) { }
            }
            org.Dispose();
        }

        /// <summary>One device, one moment. Returns true when the effect needs frequent frames.</summary>
        bool Step(LightDevice d, double now)
        {
            var c = LightCfgs.Get(d.Key);
            if (c.Mode == "none" || c.Animated && !d.Live)
            {
                if (!d.Held) return false;
                d.Release();
                d.Held = false; d.Last = null; d.View = null;
                return false;
            }
            var f = LightFx.Frame(c, d.Pos, now, c.Mode == "temp" ? temp(c.Src) : null);
            if (d.Last == null || !f.SequenceEqual(d.Last))
            {
                d.Held = true;               // before the write: a half-finished one also has to be released
                d.Show(f);
                d.Last = f; d.View = f;
                d.NextAt = now + d.MinMs / 1000.0;
            }
            return c.Animated && c.Mode != "temp";
        }

        public void Dispose()
        {
            stop = true; wake.Set();
            if (thread != null) thread.Join(3000);
        }
    }
}
