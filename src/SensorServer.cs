using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace FoxideDisk
{
    /// <summary>
    /// Headless sensor service: "FoxideHelper.exe --sensors [port]" (default 8085). No window, works without a logged-in user
    /// (a Task Scheduler task at boot). Started only by that switch — the ordinary program never opens a port.
    ///   GET  /data.json                       — every sensor as a tree in the format of LibreHardwareMonitor's web server
    ///                                           (same sensor ids, names and units), so its clients work unchanged
    ///   GET|POST /Sensor?action=Set&amp;id=&amp;value= — fan speed 0…100 %, value=null gives the fan back to the BIOS / driver
    ///   GET  /ping                            — version, uptime, what works and why something does not
    ///   POST /shutdown (this computer only)   — give the fans back and exit
    /// Each group of sensors has its own thread: a hung disk or GPU driver must not stop CPU temperatures and fans.
    /// Stale readings are never served: a group that stopped updating disappears, and without the main group the answer is 503.
    /// </summary>
    static class SensorServer
    {
        sealed class Sn { public string Id, Type, Text, Fmt, Unit; public double? V; }

        sealed class Hw
        {
            public string Id, Name, Img, Parent;     // Parent — name of the enclosing node (the motherboard) or null
            public readonly List<Sn> S = new List<Sn>();
            public void Add(string type, int idx, string text, double? v)
            {
                string[] u = Units[type];
                S.Add(new Sn { Id = Id + "/" + type.ToLowerInvariant() + "/" + idx, Type = type, Text = text, V = v, Fmt = u[0], Unit = u[1] });
            }
        }

        static readonly Dictionary<string, string[]> Units = new Dictionary<string, string[]>
        {
            { "Voltage", new[] { "0.000", "V" } }, { "Current", new[] { "0.000", "A" } }, { "Power", new[] { "0.0", "W" } },
            { "Clock", new[] { "0.0", "MHz" } }, { "Temperature", new[] { "0.0", "°C" } }, { "Load", new[] { "0.0", "%" } },
            { "Fan", new[] { "0", "RPM" } }, { "Control", new[] { "0.0", "%" } }, { "Level", new[] { "0.0", "%" } },
            { "Data", new[] { "0.0", "GB" } }, { "SmallData", new[] { "0.0", "MB" } }, { "Throughput", new[] { "0.0", "KB/s" } },
            { "Factor", new[] { "0.000", "" } }, { "Energy", new[] { "0", "mWh" } },
        };
        static readonly string[] Order = { "Voltage", "Current", "Power", "Clock", "Temperature", "Load", "Fan", "Control", "Level", "Factor", "Data", "SmallData", "Throughput", "Energy" };
        static readonly Dictionary<string, string> GroupName = new Dictionary<string, string>
        {
            { "Voltage", "Voltages" }, { "Current", "Currents" }, { "Power", "Powers" }, { "Clock", "Clocks" }, { "Temperature", "Temperatures" },
            { "Load", "Load" }, { "Fan", "Fans" }, { "Control", "Controls" }, { "Level", "Levels" }, { "Factor", "Factors" }, { "Data", "Data" },
            { "SmallData", "Data" }, { "Throughput", "Throughput" }, { "Energy", "Energy" },
        };

        sealed class Group { public List<Hw> L; public long At; public int MaxAgeMs; }
        static readonly Dictionary<string, Group> groups = new Dictionary<string, Group>();      // "main" | "gpu" | "mem" | "disk"
        static readonly object sync = new object(), logSync = new object();
        static readonly Stopwatch clock = Stopwatch.StartNew();
        static readonly CultureInfo C = CultureInfo.InvariantCulture;
        static readonly ManualResetEvent stop = new ManualResetEvent(false);

        sealed class Mm { public double Min, Max, Last; public long At; }
        static readonly Dictionary<string, Mm> seen = new Dictionary<string, Mm>();

        // how long a group may be silent before it is called stale (the disk group legitimately waits for a spinning-up HDD)
        static readonly Dictionary<string, int> staleMs = new Dictionary<string, int> { { "main", 15000 }, { "gpu", 20000 }, { "mem", 60000 }, { "disk", 180000 } };
        static readonly HashSet<string> staleNow = new HashSet<string>();

        static volatile PawnBoard board;
        static volatile HwSensorsLive gpu;
        static string noteCpu, noteBoard, noteMem, noteDisk;
        static string logFile;

        // ================================================================ start / stop
        public static int Run(string[] args)
        {
            int port = 8085;
            foreach (var a in args) { int p; if (int.TryParse(a, out p) && p > 0 && p < 65536) port = p; }
            try
            {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Foxide Helper");
                Directory.CreateDirectory(dir);
                logFile = Path.Combine(dir, "sensors.log");
                PawnBoard.StateFile = Path.Combine(dir, "fans.state");
            }
            catch { }
            L.Lang = "en";
            Log("start " + Updater.CurrentText + ", port " + port + ", pid " + Process.GetCurrentProcess().Id + (Program.IsAdmin ? "" : ", NOT ELEVATED"));

            HttpListener http;
            for (int i = 0; ; i++)
            {
                http = new HttpListener { IgnoreWriteExceptions = true };
                http.Prefixes.Add("http://+:" + port + "/");
                // the port may still be held by the previous copy or by LibreHardwareMonitor that is just closing
                try { http.Start(); break; }
                catch (Exception ex)
                {
                    if (i >= 20) { Log("port " + port + " is busy: " + ex.Message); return 2; }
                    try { http.Close(); } catch { }
                    Thread.Sleep(1000);
                }
            }

            StartLoop("main", MainLoop); StartLoop("gpu", GpuLoop); StartLoop("mem", MemLoop); StartLoop("disk", DiskLoop);
            new Thread(() => Accept(http)) { IsBackground = true }.Start();

            // main-group watchdog: a hung driver call can't be cancelled — end the process, the scheduler / fLink starts it again
            while (!stop.WaitOne(5000))
            {
                long at; lock (sync) at = groups.ContainsKey("main") ? groups["main"].At : 0;
                WatchGroups();
                if (clock.ElapsedMilliseconds - at > 60000) { Log("the main sensor thread hung for over a minute — exiting"); Process.GetCurrentProcess().Kill(); }
            }
            Log("stop");
            try { http.Stop(); } catch { }
            var b = board; if (b != null) b.Dispose();
            var g = gpu; if (g != null) { var t = new Thread(() => { try { g.RestoreAll(); } catch { } }) { IsBackground = true }; t.Start(); t.Join(3000); }
            return 0;
        }

        static List<string> Stale()
        {
            lock (sync)
                return staleMs.Where(x => clock.ElapsedMilliseconds - (groups.ContainsKey(x.Key) ? groups[x.Key].At : 0) > x.Value).Select(x => x.Key).ToList();
        }

        static void WatchGroups()
        {
            var s = Stale();
            foreach (var k in s) if (staleNow.Add(k)) Log(k + ": no fresh readings (the driver or the device does not answer)");
            foreach (var k in staleNow.Where(x => !s.Contains(x)).ToList()) { staleNow.Remove(k); Log(k + ": readings are back"); }
        }

        static void StartLoop(string name, ThreadStart body)
        {
            new Thread(() =>
            {
                while (!stop.WaitOne(0))
                {
                    try { body(); }
                    catch (Exception ex) { Log(name + ": " + ex); }
                    if (stop.WaitOne(5000)) return;
                }
            }) { IsBackground = true, Name = "sensors-" + name }.Start();
        }

        static void Log(string text)
        {
            try
            {
                if (logFile == null) return;
                lock (logSync)
                {
                    var fi = new FileInfo(logFile);
                    if (fi.Exists && fi.Length > 512 * 1024) { File.Delete(logFile + ".old"); fi.MoveTo(logFile + ".old"); }
                    File.AppendAllText(logFile, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss ", C) + text + "\r\n", Encoding.UTF8);
                }
            }
            catch { }
        }

        static void Publish(string group, List<Hw> list, int maxAgeMs)
        {
            lock (sync)
            {
                long now = clock.ElapsedMilliseconds;
                // a sensor that skips rounds (the clock of a sleeping graphics core) keeps its place: clients such as the fLink
                // "black box" start a new log file whenever the set of sensors changes
                Group was;
                if (groups.TryGetValue(group, out was))
                    foreach (var h in list)
                    {
                        var old = was.L.FirstOrDefault(x => x.Id == h.Id); if (old == null) continue;
                        var have = new HashSet<string>(h.S.Select(x => x.Id)); Mm om;
                        foreach (var s in old.S)
                            if (!have.Contains(s.Id) && seen.TryGetValue(s.Id, out om) && now - om.At < 30 * 60000)
                                h.S.Add(new Sn { Id = s.Id, Type = s.Type, Text = s.Text, Fmt = s.Fmt, Unit = s.Unit });
                    }
                foreach (var h in list)
                    foreach (var s in h.S)
                    {
                        if (s.V.HasValue && (double.IsNaN(s.V.Value) || double.IsInfinity(s.V.Value))) s.V = null;
                        Mm m;
                        if (!seen.TryGetValue(s.Id, out m)) { if (s.V == null) continue; seen[s.Id] = m = new Mm { Min = s.V.Value, Max = s.V.Value }; }
                        if (s.V.HasValue) { m.Last = s.V.Value; m.At = now; if (m.Last < m.Min) m.Min = m.Last; if (m.Last > m.Max) m.Max = m.Last; }
                        else if (s.Type != "Control" && now - m.At < 15000) s.V = m.Last;      // one skipped reading is not a lost sensor
                    }
                groups[group] = new Group { L = list, At = now, MaxAgeMs = maxAgeMs };
            }
        }

        // ================================================================ CPU, motherboard, RAM, network — once a second
        static void MainLoop()
        {
            PawnCpu cpu = null; long cpuTry = -60000, boardTry = -60000;
            string cpuName = "CPU", vendor = "", boardName = "Motherboard";
            try { using (var k = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0")) { cpuName = Convert.ToString(k.GetValue("ProcessorNameString")).Trim(); vendor = Convert.ToString(k.GetValue("VendorIdentifier")); } } catch { }
            try { using (var k = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\BIOS")) boardName = (Convert.ToString(k.GetValue("BaseBoardManufacturer")) + " " + Convert.ToString(k.GetValue("BaseBoardProduct"))).Trim(); } catch { }
            cpuName = Regex.Replace(Regex.Replace(cpuName, @"\((R|TM|C)\)|\bCPU\b|@.*$", " ", RegexOptions.IgnoreCase), @"\s+", " ").Trim();
            bool intel = vendor == "GenuineIntel";
            var load = new CpuLoad(); var net = new Net();
            load.Read(); net.Read(new List<Hw>());
            long next = clock.ElapsedMilliseconds; int round = 0;
            try
            {
                while (!stop.WaitOne(0))
                {
                    long now = clock.ElapsedMilliseconds;
                    if (cpu == null && now - cpuTry >= 60000)
                    {
                        cpuTry = now; string why;
                        cpu = PawnCpu.Open(out why);
                        if (cpu != null) { cpu.WantVolts = true; why = null; }
                        if (why != noteCpu || cpu != null) { noteCpu = why; Log("CPU: " + (why ?? cpu.Method)); }
                    }
                    if (board == null && now - boardTry >= 60000)
                    {
                        boardTry = now; string why;
                        board = PawnBoard.Open(out why);
                        if (board != null) why = null;
                        if (why != noteBoard || board != null) { noteBoard = why; Log("board: " + (why ?? board.ChipName)); }
                    }
                    var list = new List<Hw>();
                    if (board != null) { board.Update(); AddBoard(list, board, boardName); }
                    list.Add(CpuHw(cpu, load, cpuName, intel));
                    FanGuard(cpu == null ? null : cpu.PackageTemp);
                    var rs = RamService.Status();
                    var ram = new Hw { Id = "/ram", Name = "Total Memory", Img = "ram.png" };
                    double gb = 1024.0 * 1024 * 1024;
                    if (rs.Total > 0)
                    {
                        double used = (double)rs.Total - rs.Available;
                        ram.Add("Load", 0, "Memory", 100.0 * used / rs.Total);
                        ram.Add("Data", 0, "Memory Used", used / gb);
                        ram.Add("Data", 1, "Memory Available", rs.Available / gb);
                    }
                    list.Add(ram);
                    if (rs.CommitLimit > 0)
                    {
                        var vm = new Hw { Id = "/vram", Name = "Virtual Memory", Img = "ram.png" };
                        vm.Add("Load", 1, "Memory", 100.0 * rs.CommitTotal / rs.CommitLimit);
                        vm.Add("Data", 2, "Virtual Memory Used", rs.CommitTotal / gb);
                        vm.Add("Data", 3, "Virtual Memory Available", (rs.CommitLimit - rs.CommitTotal) / gb);
                        list.Add(vm);
                    }
                    net.Read(list);
                    // the first rounds have no differences yet (power, clocks, load) — a set of sensors that grows
                    // within a second would make the clients start new log files
                    if (++round > 2) Publish("main", list, 15000);
                    next += 1000; now = clock.ElapsedMilliseconds;
                    if (next < now) next = now;
                    if (stop.WaitOne((int)(next - now) + 1)) break;
                }
            }
            finally { if (cpu != null) cpu.Dispose(); }
        }

        static string Slug(string chip)
        {
            string s = chip.StartsWith("ITE ") || chip.StartsWith("Nuvoton ") ? chip.Substring(chip.IndexOf(' ') + 1) : chip;
            return Regex.Replace(s.ToLowerInvariant(), "[^a-z0-9-]+", "-").Trim('-');
        }

        static string ChipId(IList<string> names, int c)
        {
            int no = 0; for (int k = 0; k < c; k++) if (Slug(names[k]) == Slug(names[c])) no++;
            return "/lpc/" + Slug(names[c]) + "/" + no;
        }

        static void AddBoard(List<Hw> list, PawnBoard b, string boardName)
        {
            var names = b.ChipNames.ToList(); var fans = b.Fans; var vals = b.Values;
            for (int c = 0; c < names.Count; c++)
            {
                var h = new Hw { Id = ChipId(names, c), Name = names[c], Img = "chip.png", Parent = boardName };
                bool ite = h.Id.StartsWith("/lpc/it");
                foreach (var v in vals.Where(x => x.Chip == c && x.Idx >= 0).OrderBy(x => x.Idx))
                {
                    if (v.Kind == "voltage")
                        h.Add("Voltage", v.Idx, v.Idx == 7 ? "+3V Standby" : v.Idx == 8 ? "CMOS Battery" : v.Idx == 0 && !ite ? "Vcore" : v.Name.StartsWith("Voltage") ? "Voltage #" + (v.Idx + 1) : v.Name, v.Value);
                    else h.Add("Temperature", v.Idx, ite ? "Temperature #" + (v.Idx + 1) : v.Name, v.Value);
                }
                foreach (var f in fans.Where(x => x.Chip == c))
                {
                    if (f.Rpm != null) h.Add("Fan", f.Local, "Fan #" + (f.Local + 1), f.Rpm);
                    if (f.CanControl) h.Add("Control", f.Local, "Fan #" + (f.Local + 1), f.Percent);
                }
                list.Add(h);
            }
        }

        static Hw CpuHw(PawnCpu cpu, CpuLoad load, string name, bool intel)
        {
            var h = new Hw { Id = intel ? "/intelcpu/0" : "/amdcpu/0", Name = name, Img = "cpu.png" };
            if (cpu != null)
            {
                var v = cpu.Read();
                Func<string, int> no = k => int.Parse(k.Substring(k.IndexOf(':') + 1), C);
                var core = v.Where(x => x.Key != null && x.Key.StartsWith("core:")).ToList();
                int n = core.Count == 0 ? 0 : core.Max(x => no(x.Key)) + 1;
                string pre = intel ? "CPU Core #" : "Core #";
                foreach (var x in cpu.Volts) h.Add("Voltage", no(x.Key) + (intel ? 1 : 2), pre + (no(x.Key) + 1) + (intel ? "" : " VID"), x.Value);
                if (intel && cpu.Volts.Count > 0) h.Add("Voltage", 0, "CPU Core", cpu.Volts.Max(x => x.Value));
                var ct = core.Where(x => x.Kind == "temp").ToList();
                foreach (var x in v.Where(x => x.Kind == "temp" && x.Key != null))
                {
                    if (x.Key == "max") h.Add("Temperature", 0, "Core Max", x.Value);
                    else if (x.Key == "pkg") h.Add("Temperature", 2 + n, "CPU Package", x.Value);
                    else if (x.Key == "tctl") h.Add("Temperature", 2, "Core (Tctl/Tdie)", x.Value);
                    else if (x.Key == "tctlraw") h.Add("Temperature", 0, "Core (Tctl)", x.Value);
                    else if (x.Key.StartsWith("ccd:")) h.Add("Temperature", 3 + no(x.Key), "CCD" + (no(x.Key) + 1) + " (Tdie)", x.Value);
                    else if (x.Key.StartsWith("core:")) h.Add("Temperature", 2 + no(x.Key), pre + (no(x.Key) + 1), x.Value);
                }
                if (ct.Count > 0) h.Add("Temperature", 1, "Core Average", ct.Average(x => x.Value));
                foreach (var x in v.Where(x => x.Kind == "power" && x.Key != null))
                {
                    if (x.Key == "pkg") h.Add("Power", 0, intel ? "CPU Package" : "Package", x.Value);
                    else if (x.Key == "cores") h.Add("Power", 1, "CPU Cores", x.Value);
                    else if (x.Key == "gfx") h.Add("Power", 2, "CPU Graphics", x.Value);
                    else if (x.Key == "dram") h.Add("Power", 3, "CPU Memory", x.Value);
                    else if (x.Key == "platform") h.Add("Power", 4, "CPU Platform", x.Value);
                    else if (x.Key.StartsWith("core:")) h.Add("Power", (intel ? 10 : 1) + no(x.Key), pre + (no(x.Key) + 1) + " (SMU)", x.Value);
                }
                var ck = new Dictionary<int, double>();
                foreach (var x in core.Where(x => x.Kind == "clock")) ck[no(x.Key)] = x.Value;
                // idle cores sometimes give no clock in a round — keep the set of sensors constant
                for (int i = 0; i < n; i++) { double f; h.Add("Clock", 1 + i, pre + (i + 1), ck.TryGetValue(i, out f) ? f : (double?)null); }
            }
            if (cpu != null && cpu.ThermalThrottle != null) h.Add("Factor", 90, "Thermal Throttling", cpu.ThermalThrottle.Value ? 1 : 0);
            if (cpu != null && cpu.PowerLimited != null) h.Add("Factor", 91, "Power Limit Throttling", cpu.PowerLimited.Value ? 1 : 0);
            double total; double[] th = load.Read(out total);
            h.Add("Load", 0, "CPU Total", total);
            if (th.Length > 0) h.Add("Load", 1, "CPU Core Max", th.Max());
            for (int i = 0; i < th.Length; i++) h.Add("Load", 2 + i, "CPU Thread #" + (i + 1), th[i]);
            return h;
        }

        /// <summary>Busy time of the logical processors (idle / kernel / user times).</summary>
        sealed class CpuLoad
        {
            [DllImport("ntdll.dll")] static extern int NtQuerySystemInformation(int cls, IntPtr buf, int len, out int ret);
            long[] idle = new long[0], all = new long[0];

            public void Read() { double t; Read(out t); }

            public double[] Read(out double total)
            {
                total = 0;
                const int sz = 48;
                int n = Environment.ProcessorCount;
                IntPtr b = Marshal.AllocHGlobal(n * sz);
                try
                {
                    int ret;
                    if (NtQuerySystemInformation(8, b, n * sz, out ret) != 0) return new double[0];
                    n = Math.Min(n, ret / sz);
                    var i2 = new long[n]; var a2 = new long[n]; var r = new double[n]; double si = 0, sa = 0;
                    for (int k = 0; k < n; k++)
                    {
                        i2[k] = Marshal.ReadInt64(b, k * sz);
                        a2[k] = Marshal.ReadInt64(b, k * sz + 8) + Marshal.ReadInt64(b, k * sz + 16);      // kernel time includes idle
                        if (idle.Length != n) continue;
                        double di = i2[k] - idle[k], da = a2[k] - all[k]; si += di; sa += da;
                        r[k] = da > 0 ? Math.Max(0, Math.Min(100, 100 * (1 - di / da))) : 0;
                    }
                    idle = i2; all = a2;
                    total = sa > 0 ? Math.Max(0, Math.Min(100, 100 * (1 - si / sa))) : 0;
                    return r;
                }
                finally { Marshal.FreeHGlobal(b); }
            }
        }

        sealed class Net
        {
            sealed class Nic { public NetworkInterface I; public string Id, Name; public long Rx = -1, Tx, T, Speed; }
            List<Nic> nics = new List<Nic>(); long listAt = -60000;

            public void Read(List<Hw> list)
            {
                long now = clock.ElapsedMilliseconds;
                if (now - listAt >= 30000)
                {
                    listAt = now;
                    var l = new List<Nic>();
                    try
                    {
                        foreach (var i in NetworkInterface.GetAllNetworkInterfaces())
                        {
                            if (i.OperationalStatus != OperationalStatus.Up) continue;
                            if (i.NetworkInterfaceType != NetworkInterfaceType.Ethernet && i.NetworkInterfaceType != NetworkInterfaceType.Wireless80211 && i.NetworkInterfaceType != NetworkInterfaceType.GigabitEthernet) continue;
                            var n = nics.FirstOrDefault(x => x.Id == i.Id) ?? new Nic { Id = i.Id };
                            n.I = i; n.Name = i.Name; n.Speed = i.Speed; l.Add(n);
                        }
                        nics = l;
                    }
                    catch { }
                }
                foreach (var n in nics)
                {
                    long rx, tx;
                    try { var s = n.I.GetIPStatistics(); rx = s.BytesReceived; tx = s.BytesSent; } catch { continue; }
                    double dt = (now - n.T) / 1000.0, up = 0, dn = 0;
                    if (n.Rx >= 0 && dt > 0.1) { dn = Math.Max(0, rx - n.Rx) / dt; up = Math.Max(0, tx - n.Tx) / dt; }
                    n.Rx = rx; n.Tx = tx; n.T = now;
                    var h = new Hw { Id = "/nic/" + Uri.EscapeDataString(n.Id), Name = n.Name, Img = "nic.png" };
                    if (n.Speed > 0) h.Add("Load", 1, "Network Utilization", Math.Min(100, (up + dn) * 8 * 100 / n.Speed));
                    h.Add("Data", 2, "Data Uploaded", tx / 1073741824.0);
                    h.Add("Data", 3, "Data Downloaded", rx / 1073741824.0);
                    h.Add("Throughput", 7, "Upload Speed", up / 1024);
                    h.Add("Throughput", 8, "Download Speed", dn / 1024);
                    list.Add(h);
                }
            }
        }

        // ================================================================ graphics cards — once a second
        static bool gpuReopened, gpuLostBefore;

        static void GpuLoop()
        {
            var live = new HwSensorsLive { GpuOnly = true };
            gpu = live; long opened = clock.ElapsedMilliseconds;
            var mem = new Dictionary<string, double[]>(); long memAt = -60000;
            var hadTemp = new HashSet<int>(); long lostAt = 0;
            try
            {
                while (!stop.WaitOne(0))
                {
                    long t0 = clock.ElapsedMilliseconds;
                    live.Poll();
                    // a driver update or a card reset leaves dead handles behind: reopen the libraries, and when that does not
                    // help (the old DLL stays loaded) end the process — the scheduler / fLink starts a fresh one
                    foreach (var g in live.Gpus) if (g.TempC != null) hadTemp.Add(g.Index);
                    if (live.Gpus.Any(g => g.TempC == null && hadTemp.Contains(g.Index)))
                    {
                        if (lostAt == 0) lostAt = t0;
                        else if (t0 - lostAt > 30000)
                        {
                            if (!gpuReopened) { gpuReopened = true; Log("gpu: the card stopped giving readings — reopening the driver libraries"); HwInfo.ResetCache(); gpuLostBefore = true; return; }
                            if (t0 - lostAt > 300000) { Log("gpu: still no readings — restarting the service"); stop.Set(); return; }
                        }
                    }
                    else { lostAt = 0; if (live.Gpus.Any(g => g.TempC != null)) { gpuReopened = false; gpuLostBefore = false; } else if (gpuLostBefore && t0 - opened > 300000) { gpuLostBefore = false; Log("gpu: still no readings — restarting the service"); stop.Set(); return; } }
                    if (t0 - memAt >= 3000) { memAt = t0; mem = AdapterMemory(); }
                    var list = new List<Hw>(); var cnt = new Dictionary<string, int>();
                    var fl = live.Fans; bool first = true;
                    foreach (var g in live.Gpus)
                    {
                        string kind = g.Vendor == "NVIDIA" ? "nvidia" : g.Vendor == "AMD" ? "amd" : g.Vendor == "Intel" ? (g.Integrated ? "intel-integrated" : "intel") : null;
                        if (kind == null) continue;                              // remote-desktop and virtual adapters
                        int no; cnt.TryGetValue(kind, out no); cnt[kind] = no + 1;
                        var h = new Hw { Id = "/gpu-" + kind + "/" + no, Name = g.Name, Img = kind == "nvidia" ? "nvidia.png" : kind == "amd" ? "amd.png" : "intel.png" };
                        // clients take the first "GPU Core" load and memory: the main card gets these names, the processor's
                        // graphics next to it — the "D3D" ones
                        bool main = first; first = false;
                        if (g.TempC != null) h.Add("Temperature", 0, "GPU Core", g.TempC);
                        h.Add("Load", 0, main ? "GPU Core" : "D3D 3D", g.LoadPct);
                        if (g.HotSpotC != null) h.Add("Temperature", 2, "GPU Hot Spot", g.HotSpotC);
                        if (g.MemTempC != null) h.Add("Temperature", 3, "GPU Memory Junction", g.MemTempC);
                        if (g.VoltageV != null) h.Add("Voltage", 0, "GPU Core", g.VoltageV);
                        if (g.MemCtlPct != null) h.Add("Load", 1, "GPU Memory Controller", g.MemCtlPct);
                        if (g.PowerLimitW != null) h.Add("Power", 1, "GPU Power Limit", g.PowerLimitW);
                        if (g.ThermalThrottle != null) h.Add("Factor", 90, "Thermal Throttling", g.ThermalThrottle.Value ? 1 : 0);
                        if (g.PowerLimited != null) h.Add("Factor", 91, "Power Limit Throttling", g.PowerLimited.Value ? 1 : 0);
                        if (g.ClockMHz != null) h.Add("Clock", 0, "GPU Core", g.ClockMHz);
                        if (g.MemClockMHz != null) h.Add("Clock", 4, "GPU Memory", g.MemClockMHz);
                        // the processor's graphics is part of the CPU package power — do not report it as a separate card
                        if (g.PowerW != null) h.Add("Power", 0, g.Integrated ? "GPU ASIC" : "GPU Package", g.PowerW);
                        double? used = g.MemUsedMB, total = g.MemTotalMB, shared = null;
                        var info = live.Adapters.FirstOrDefault(x => x.Index == g.Index);
                        double[] m;
                        if (info != null && info.Luid != null && mem.TryGetValue(info.Luid, out m))
                        {
                            if (used == null) used = m[0] / 1048576;
                            shared = m[1] / 1048576;
                        }
                        if (total == null && info != null && info.VramBytes > 0) total = info.VramBytes / 1048576.0;
                        string pre = main ? "GPU Memory " : "D3D Memory ";
                        if (total != null && used != null)
                        {
                            h.Add("SmallData", 0, pre + "Free", Math.Max(0, total.Value - used.Value));
                            h.Add("SmallData", 1, pre + "Used", used);
                            h.Add("SmallData", 2, pre + "Total", total);
                            if (main && total > 0) h.Add("Load", 3, "GPU Memory", Math.Min(100, 100 * used.Value / total.Value));
                        }
                        if (shared != null) h.Add("SmallData", 6, "D3D Shared Memory Used", shared);
                        foreach (var f in fl.Where(x => x.GpuIndex == g.Index))
                        {
                            if (f.Rpm != null) h.Add("Fan", 1 + f.FanIndex, "GPU Fan " + (f.FanIndex + 1), f.Rpm);
                            if (f.Percent != null && f.CanControl) h.Add("Control", 1 + f.FanIndex, "GPU Fan " + (f.FanIndex + 1), f.Percent);
                            else if (f.Percent != null) h.Add("Load", 20 + f.FanIndex, "GPU Fan " + (f.FanIndex + 1) + " Speed", f.Percent);
                        }
                        list.Add(h);
                    }
                    Publish("gpu", list, 20000);
                    if (stop.WaitOne((int)Math.Max(200, 1000 - (clock.ElapsedMilliseconds - t0)))) break;
                }
            }
            finally { if (!stop.WaitOne(0)) { gpu = null; live.Dispose(); } }      // on exit Run() gives the fans back itself
        }

        /// <summary>Video memory in use per adapter LUID: { dedicated, shared } bytes (the counters Task Manager shows).</summary>
        static Dictionary<string, double[]> AdapterMemory()
        {
            var r = new Dictionary<string, double[]>(StringComparer.OrdinalIgnoreCase);
            try
            {
                var d = new PerformanceCounterCategory("GPU Adapter Memory").ReadCategory();
                string[] names = { "Dedicated Usage", "Shared Usage" };
                for (int i = 0; i < 2; i++)
                {
                    var col = d[names[i]]; if (col == null) continue;
                    foreach (InstanceData x in col.Values)
                    {
                        var m = Regex.Match(x.InstanceName, @"luid_(0x[0-9A-Fa-f]{8}_0x[0-9A-Fa-f]{8})");
                        if (!m.Success) continue;
                        double[] v; if (!r.TryGetValue(m.Groups[1].Value, out v)) r[m.Groups[1].Value] = v = new double[2];
                        v[i] += x.RawValue;
                    }
                }
            }
            catch { }
            return r;
        }

        // ================================================================ memory modules, battery — every 5 s
        static void MemLoop()
        {
            PawnMemory pm = null; int tries = 0; bool bat = false;
            try { bat = BatteryService.HasBattery; } catch { }
            try
            {
                while (!stop.WaitOne(0))
                {
                    if (pm == null && tries < 3)
                    {
                        string why; pm = PawnMemory.Open(out why);
                        if (pm != null) why = null;
                        if (why != noteMem || pm != null) { noteMem = why; Log("memory modules: " + (why ?? pm.Controller)); }
                        tries++;
                    }
                    var list = new List<Hw>();
                    if (pm != null)
                        foreach (var d in pm.Read())
                        {
                            int n = d.Address & 7;
                            var h = new Hw { Id = "/memory/dimm/" + n, Name = "DIMM #" + n, Img = "ram.png" };
                            h.Add("Temperature", 0, "DIMM #" + n, d.TempC);
                            list.Add(h);
                        }
                    if (bat)
                        foreach (var b in BatteryService.Query())
                        {
                            var h = new Hw { Id = "/battery/" + b.Index, Name = (b.Manufacturer + " " + b.Name).Trim(), Img = "battery.png" };
                            if (b.Percent != null) h.Add("Level", 0, "Charge Level", b.Percent);
                            if (b.WearPercent != null) h.Add("Level", 1, "Degradation Level", b.WearPercent);
                            if (b.VoltageMV != null) h.Add("Voltage", 0, "Voltage", b.VoltageMV / 1000.0);
                            if (b.RateMW != null)
                                h.Add("Power", 0, b.RateMW < 0 ? "Discharge Rate" : b.RateMW > 0 ? "Charge Rate" : "Charge/Discharge Rate", Math.Abs(b.RateMW.Value) / 1000.0);
                            if (b.TemperatureC != null) h.Add("Temperature", 0, "Battery", b.TemperatureC);
                            if (!b.Relative && b.DesignMWh > 0)
                            {
                                h.Add("Energy", 0, "Designed Capacity", b.DesignMWh);
                                h.Add("Energy", 1, "Fully-Charged Capacity", b.FullMWh);
                                h.Add("Energy", 2, "Remaining Capacity", b.RemainingMWh);
                            }
                            list.Add(h);
                        }
                    Publish("mem", list, 60000);
                    if (stop.WaitOne(pm == null && !bat && tries >= 3 ? 30000 : 5000)) break;
                }
            }
            finally { if (pm != null) pm.Dispose(); }
        }

        // ================================================================ disks
        sealed class Dk { public DiskInfo D; public double? Temp; public double Used; public long[] P; public long TempOk = clock.ElapsedMilliseconds, TempAt = -1000000, SpaceAt = -1000000; }

        static void DiskLoop()
        {
            var disks = new List<Dk>(); long loadAt = -10000000;
            while (!stop.WaitOne(0))
            {
                long now = clock.ElapsedMilliseconds;
                if (now - loadAt >= 15 * 60000)        // the list, SMART wear and hours
                {
                    loadAt = now;
                    try
                    {
                        var l = DiskService.Load().Where(d => d.Kind != DiskKind.Virtual && d.Kind != DiskKind.Removable && d.Size > 0)
                            .Select(d => new Dk { D = d, Temp = d.TempC }).ToList();
                        foreach (var d in l)
                        {
                            var o = disks.FirstOrDefault(x => x.D.Number == d.D.Number && x.D.Model == d.D.Model);
                            if (o != null) { d.P = o.P; d.TempAt = o.TempAt; d.TempOk = o.TempOk; if (d.Temp == null) d.Temp = o.Temp; }
                        }
                        disks = l; noteDisk = null;
                    }
                    catch (Exception ex) { if (noteDisk != ex.Message) { noteDisk = ex.Message; Log("disks: " + ex.Message); } loadAt = now - 14 * 60000; }
                }
                var list = new List<Hw>();
                foreach (var d in disks)
                {
                    var di = d.D; bool nvme = di.BusType == 17;
                    if (now - d.TempAt >= (di.IsRotating ? 60000 : nvme ? 5000 : 15000)) 
                    {
                        d.TempAt = now;
                        // the NVMe log has everything at once: composite and extra temperatures, wear, media errors, warnings
                        byte[] log = nvme ? SmartReader.NvmeLog(di.Number) : null;
                        var live = log != null ? SmartReader.ParseNvme(log) : null;
                        if (live != null && live.Temperature != null) { di.Smart = live; d.Temp = live.Temperature; d.TempOk = now; }
                        else { var t = SmartReader.ReadTemp(di); if (t != null) { d.Temp = t; d.TempOk = now; } }
                        if (d.Temp != null && now - d.TempOk > 10 * 60000) d.Temp = null;        // a frozen number is worse than none
                    }
                    if (now - d.SpaceAt >= 60000)
                    {
                        d.SpaceAt = now; double used = 0;
                        foreach (var p in di.Partitions)
                        {
                            if (p.Size == 0) continue;
                            double free = p.Free; bool has = p.HasFree;
                            if (p.Letter != '\0') try { free = new DriveInfo(p.Letter + ":\\").TotalFreeSpace; has = true; } catch { }
                            used += has ? Math.Max(0.0, (double)p.Size - free) : p.Size;
                        }
                        d.Used = used;
                    }
                    var h = new Hw { Id = (nvme ? "/nvme/" : di.IsRotating ? "/hdd/" : "/ssd/") + di.Number, Name = di.Model, Img = "hdd.png" };
                    h.Add("Temperature", 0, nvme ? "Composite Temperature" : "Temperature", d.Temp);
                    h.Add("Load", 30, "Used Space", Math.Min(100, 100 * d.Used / di.Size));
                    long[] q = Perf(di.Number);
                    double rd = 0, wr = 0, act = 0, ra = 0, wa = 0;
                    if (q != null && d.P != null && q[3] > d.P[3])
                    {
                        double dt = (q[3] - d.P[3]) / 1e7;
                        rd = Math.Max(0, q[0] - d.P[0]) / dt; wr = Math.Max(0, q[1] - d.P[1]) / dt;
                        act = Math.Max(0, Math.Min(100, 100 * (1 - (q[2] - d.P[2]) / 1e7 / dt)));
                        ra = Math.Max(0, Math.Min(100, (q[4] - d.P[4]) / 1e5 / dt)); wa = Math.Max(0, Math.Min(100, (q[5] - d.P[5]) / 1e5 / dt));
                    }
                    if (q != null)
                    {
                        d.P = q;
                        h.Add("Load", 51, "Read Activity", ra);
                        h.Add("Load", 52, "Write Activity", wa);
                        h.Add("Load", 53, "Total Activity", act);
                        h.Add("Throughput", 54, "Read Rate", rd / 1024);
                        h.Add("Throughput", 55, "Write Rate", wr / 1024);
                    }
                    var sm = di.Smart;
                    if (!di.IsRotating)
                    {
                        double? life = sm != null && sm.Wear != null ? Math.Max(0, 100.0 - sm.Wear.Value) : (double?)di.HealthPercent;
                        if (life != null) h.Add("Level", 20, "Life", life);
                    }
                    if (sm != null)
                    {
                        if (sm.Spare != null) h.Add("Level", 100, "Available Spare", sm.Spare);
                        if (sm.SpareThreshold != null) h.Add("Level", 101, "Available Spare Threshold", sm.SpareThreshold);
                        if (nvme && sm.Wear != null) h.Add("Level", 102, "Percentage Used", sm.Wear);
                        for (int i = 0; nvme && i < sm.Temps.Count; i++) h.Add("Temperature", 1 + i, "Temperature #" + (i + 1), sm.Temps[i]);
                        if (nvme && sm.CriticalWarning != null) h.Add("Factor", 60, "Critical Warning", sm.CriticalWarning);
                        if (nvme) h.Add("Factor", 61, "Media Errors", sm.MediaErrors);
                        else
                        {
                            int[] ids = { 0x05, 0xC5, 0xC6 }; string[] nm = { "Reallocated Sectors", "Pending Sectors", "Uncorrectable Sectors" };
                            for (int i = 0; i < 3; i++) { var a = sm.Attr(ids[i]); if (a != null) h.Add("Factor", 62 + i, nm[i], a.Raw); }
                        }
                        if (sm.PowerCycles != null) h.Add("Factor", 23, "Power On Count", sm.PowerCycles);
                        if (sm.PowerOnHours != null) h.Add("Factor", 24, "Power On Hours", sm.PowerOnHours);
                        if (sm.BytesRead != null) h.Add("Data", 21, "Data Read", sm.BytesRead / 1073741824.0);
                        if (sm.BytesWritten != null) h.Add("Data", 22, "Data Written", sm.BytesWritten / 1073741824.0);
                    }
                    h.Add("Data", 31, "Free Space", Math.Max(0, di.Size - d.Used) / 1e9);
                    h.Add("Data", 32, "Total Space", di.Size / 1e9);
                    list.Add(h);
                }
                Publish("disk", list, 180000);
                if (stop.WaitOne(1000)) break;
            }
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool DeviceIoControl(SafeFileHandle h, uint code, IntPtr inBuf, int inSize, byte[] outBuf, int outSize, out int returned, IntPtr ovl);

        /// <summary>IOCTL_DISK_PERFORMANCE: { bytes read, bytes written, idle time, query time, read time, write time } (times in 100 ns). Does not touch the disk itself.</summary>
        static long[] Perf(int disk)
        {
            try
            {
                using (var h = Native.CreateFile(@"\\.\PhysicalDrive" + disk, 0, 3, IntPtr.Zero, Native.OPEN_EXISTING, 0, IntPtr.Zero))
                {
                    if (h.IsInvalid) return null;
                    var b = new byte[88]; int n;
                    if (!DeviceIoControl(h, 0x70020, IntPtr.Zero, 0, b, b.Length, out n, IntPtr.Zero) || n < 64) return null;
                    return new[] { BitConverter.ToInt64(b, 0), BitConverter.ToInt64(b, 8), BitConverter.ToInt64(b, 32), BitConverter.ToInt64(b, 56), BitConverter.ToInt64(b, 16), BitConverter.ToInt64(b, 24) };
                }
            }
            catch { return null; }
        }

        // ================================================================ HTTP
        static void Accept(HttpListener http)
        {
            while (http.IsListening)
            {
                HttpListenerContext c;
                try { c = http.GetContext(); }
                catch { if (stop.WaitOne(200)) return; continue; }
                ThreadPool.QueueUserWorkItem(o => { try { Handle(c); } catch (Exception ex) { try { Fail(c, 500, ex.Message); } catch { } } });
            }
        }

        static void Handle(HttpListenerContext c)
        {
            string path = c.Request.Url.AbsolutePath;
            bool browser = c.Request.Headers["Origin"] != null;      // a web page opened on this computer must not be able to stop the fans
            if (path == "/data.json")
            {
                string j = Json();
                if (j == null) Fail(c, 503, "no fresh readings"); else Reply(c, 200, j);
            }
            else if (path == "/ping" || path == "/") Reply(c, 200, Ping());
            else if (path == "/Sensor")
            {
                var q = c.Request.QueryString; string msg;
                if (browser) Fail(c, 403, "browser requests are not accepted");
                else if (q["action"] != "Set") Fail(c, 400, "action must be Set");
                else if (SetFan(q["id"] ?? "", q["value"], out msg)) Reply(c, 200, "{\"result\":\"ok\"}");
                else Fail(c, 400, msg);
            }
            else if (path == "/shutdown" && c.Request.HttpMethod == "POST" && c.Request.IsLocal && !browser) { Reply(c, 200, "{\"result\":\"ok\"}"); stop.Set(); }
            else Fail(c, 404, "not found");
        }

        static void Fail(HttpListenerContext c, int code, string msg) { Reply(c, code, "{\"result\":\"fail\",\"message\":\"" + Esc(msg) + "\"}"); }

        static void Reply(HttpListenerContext c, int code, string json)
        {
            var b = Encoding.UTF8.GetBytes(json);
            c.Response.StatusCode = code;
            c.Response.ContentType = "application/json; charset=utf-8";
            c.Response.Headers["Cache-Control"] = "no-store";
            c.Response.ContentLength64 = b.Length;
            if (c.Request.HttpMethod != "HEAD") c.Response.OutputStream.Write(b, 0, b.Length);
            c.Response.Close();
        }

        static readonly Dictionary<string, string> lastSet = new Dictionary<string, string>();

        // ---- safety net for fans with a manual speed: whoever set it (a curve in fLink) may have died, and the board no longer reacts
        static readonly Dictionary<int, int> wanted = new Dictionary<int, int>();      // fan index → requested percent
        static volatile bool guard; static long hotSince = -1;
        const double GuardOn = 95, GuardOff = 80;

        static void FanGuard(double? cpuTemp)
        {
            var b = board; if (b == null || cpuTemp == null) return;
            long now = clock.ElapsedMilliseconds; string msg;
            if (!guard)
            {
                if (cpuTemp < GuardOn) { hotSince = -1; return; }
                if (hotSince < 0) hotSince = now;
                if (now - hotSince < 5000) return;
                lock (wanted)
                {
                    if (!wanted.Any(x => x.Value < 100)) return;
                    guard = true;
                    foreach (var i in wanted.Keys.ToList()) b.SetFanPercent(i, 100, out msg, 0);
                }
                Log("CPU " + cpuTemp.Value.ToString("0", C) + " °C — fans with a manual speed are set to 100 %");
            }
            else if (cpuTemp < GuardOff)
                lock (wanted)
                {
                    guard = false; hotSince = -1;
                    foreach (var kv in wanted.ToList()) b.SetFanPercent(kv.Key, kv.Value, out msg, 0);
                    Log("CPU " + cpuTemp.Value.ToString("0", C) + " °C — the requested fan speeds are back");
                }
        }

        static bool SetFan(string id, string value, out string msg)
        {
            msg = null;
            int pct = -1; double dv;
            if (value != "null")
            {
                if (value == null || !double.TryParse(value, NumberStyles.Float, C, out dv) || !(dv >= 0 && dv <= 100)) { msg = "value must be 0..100 or null"; return false; }
                pct = (int)Math.Round(dv);
            }
            bool ok;
            var m = Regex.Match(id, @"^/gpu-nvidia/(\d{1,3})/control/(\d{1,3})$");
            if (m.Success)
            {
                var g = gpu; if (g == null) { msg = "GPU sensors are not ready"; return false; }
                var nv = g.Adapters.Where(x => x.Vendor == "NVIDIA").ToList();
                int gi = int.Parse(m.Groups[1].Value, C), fi = int.Parse(m.Groups[2].Value, C) - 1;
                if (gi >= nv.Count || fi < 0) { msg = "no such control"; return false; }
                ok = pct < 0 ? g.ResetGpuFan(nv[gi].Index, fi, out msg) : g.SetGpuFanPercent(nv[gi].Index, fi, pct, out msg);
            }
            else
            {
                var b = board; if (b == null) { msg = noteBoard ?? "the motherboard chip is not available"; return false; }
                var names = b.ChipNames.ToList();
                var fan = b.Fans.FirstOrDefault(f => f.CanControl && ChipId(names, f.Chip) + "/control/" + f.Local == id);
                if (fan == null) { msg = "no such control"; return false; }
                lock (wanted)
                {
                    ok = pct < 0 ? b.RestoreFan(fan.Index, out msg) : b.SetFanPercent(fan.Index, guard ? 100 : pct, out msg, 0);
                    if (ok) { if (pct < 0) wanted.Remove(fan.Index); else wanted[fan.Index] = pct; }
                }
            }
            string what = pct < 0 ? "auto" : "manual", was;
            lock (lastSet) { lastSet.TryGetValue(id, out was); if (ok) lastSet[id] = what; }
            if (!ok || was != what) Log("fan " + id + " = " + (pct < 0 ? "auto" : pct + " %") + (ok ? "" : " — " + msg));      // a curve changes the speed every few seconds
            return ok;
        }

        static string Ping()
        {
            var sb = new StringBuilder("{\"result\":\"ok\",\"app\":\"Foxide Helper\",\"version\":\"" + Esc(Updater.CurrentText) + "\",\"pid\":" + Process.GetCurrentProcess().Id +
                ",\"uptime_s\":" + clock.ElapsedMilliseconds / 1000 + ",\"elevated\":" + (Program.IsAdmin ? "true" : "false"));
            string drv = null; try { drv = PawnIo.Problem(); } catch (Exception ex) { drv = ex.Message; }
            foreach (var kv in new[] { new[] { "driver", drv }, new[] { "cpu", noteCpu }, new[] { "board", noteBoard }, new[] { "memory", noteMem }, new[] { "disks", noteDisk } })
                sb.Append(",\"" + kv[0] + "\":\"" + (kv[1] == null ? "ok" : Esc(kv[1])) + "\"");
            sb.Append(",\"stale\":[" + string.Join(",", Stale().Select(x => "\"" + x + "\"").ToArray()) + "],\"fan_guard\":" + (guard ? "true" : "false"));
            sb.Append(",\"age_ms\":{");
            lock (sync) sb.Append(string.Join(",", groups.Select(g => "\"" + g.Key + "\":" + (clock.ElapsedMilliseconds - g.Value.At)).ToArray()));
            return sb.Append("}}").ToString();
        }

        static string Esc(string s)
        {
            var sb = new StringBuilder();
            foreach (char ch in s ?? "")
            {
                if (ch == '"' || ch == '\\') sb.Append('\\').Append(ch);
                else if (ch < ' ') sb.Append(' ');
                else sb.Append(ch);
            }
            return sb.ToString();
        }

        /// <summary>The whole tree, or null when the main group has no fresh readings. The order of the fields
        /// (Text, Min, Value, Max, SensorId, Type) is part of the format: clients read it with a regular expression.</summary>
        static string Json()
        {
            lock (sync)
            {
                long now = clock.ElapsedMilliseconds;
                var hw = new List<Hw>();
                foreach (var k in new[] { "main", "gpu", "mem", "disk" })
                {
                    Group g;
                    if (groups.TryGetValue(k, out g) && now - g.At <= g.MaxAgeMs) hw.AddRange(g.L);
                    else if (k == "main") return null;
                }
                int id = 2;
                var top = new List<string>();
                foreach (var grp in hw.GroupBy(h => h.Parent ?? h.Id))      // the chips of the motherboard sit inside its node
                {
                    var l = grp.Select(h => Node(ref id, h.Name, h.Img, h.Id, Groups(ref id, h))).ToList();
                    top.Add(grp.First().Parent == null ? l[0] : Node(ref id, grp.Key, "mainboard.png", "/motherboard", l));
                }
                string pc = "{\"id\":1,\"Text\":\"" + Esc(Environment.MachineName) + "\",\"Min\":\"\",\"Value\":\"\",\"Max\":\"\",\"ImageURL\":\"images_icon/computer.png\",\"Children\":[" + string.Join(",", top.ToArray()) + "]}";
                return "{\"id\":0,\"Text\":\"Sensor\",\"Min\":\"Min\",\"Value\":\"Value\",\"Max\":\"Max\",\"ImageURL\":\"\",\"Source\":\"Foxide Helper " + Esc(Updater.CurrentText) + "\",\"Stale\":[" + string.Join(",", Stale().Select(x => "\"" + x + "\"").ToArray()) + "],\"FanGuard\":" + (guard ? "true" : "false") + ",\"Children\":[" + pc + "]}";
            }
        }

        static string Node(ref int id, string text, string img, string hid, List<string> children)
        {
            return "{\"id\":" + id++ + ",\"Text\":\"" + Esc(text) + "\",\"Min\":\"\",\"Value\":\"\",\"Max\":\"\",\"ImageURL\":\"" + (img == null ? "" : "images_icon/" + img) + "\"" +
                (hid == null ? "" : ",\"HardwareId\":\"" + Esc(hid) + "\"") + ",\"Children\":[" + string.Join(",", children.ToArray()) + "]}";
        }

        static string Val(Sn s, double? v) { return v == null ? "-" : v.Value.ToString(s.Fmt, C) + (s.Unit.Length > 0 ? " " + s.Unit : ""); }

        static List<string> Groups(ref int id, Hw h)
        {
            var r = new List<string>();
            foreach (var gn in Order.Select(t => GroupName[t]).Distinct())
            {
                var l = new List<string>();
                foreach (var s in h.S)
                {
                    if (GroupName[s.Type] != gn) continue;
                    Mm m; seen.TryGetValue(s.Id, out m);
                    l.Add("{\"id\":" + id++ + ",\"Text\":\"" + Esc(s.Text) + "\",\"Min\":\"" + Val(s, m == null ? (double?)null : m.Min) + "\",\"Value\":\"" + Val(s, s.V) +
                        "\",\"Max\":\"" + Val(s, m == null ? (double?)null : m.Max) + "\",\"SensorId\":\"" + Esc(s.Id) + "\",\"Type\":\"" + s.Type + "\",\"ImageURL\":\"\",\"Children\":[]}");
                }
                if (l.Count > 0) r.Add(Node(ref id, gn, null, null, l));
            }
            return r;
        }
    }
}
