using System;
using System.IO;
using System.Reflection;
using System.Security.Principal;
using System.Text;
using System.Windows;
using FoxideDisk.Ui;

[assembly: AssemblyTitle("Foxide Helper")]
[assembly: AssemblyProduct("Foxide Helper")]
[assembly: AssemblyDescription("Disk, memory and CPU/GPU toolkit for Windows")]
[assembly: AssemblyCompany("Foxide Studio")]
[assembly: AssemblyCopyright("© 2026 Foxide Studio")]
[assembly: AssemblyVersion("1.5.0.0")]
[assembly: AssemblyFileVersion("1.5.0.0")]

namespace FoxideDisk
{
    static class Program
    {
        public static bool IsAdmin;

        public static readonly string Exe = Assembly.GetEntryAssembly().Location;
        public static readonly string Dir = Path.GetDirectoryName(Exe);
        static double dpiScale = 1;

        [STAThread]
        static int Main(string[] args)
        {
            try { IsAdmin = new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator); } catch { }
            AppDomain.CurrentDomain.UnhandledException += (s, e) => Telemetry.SaveCrash(e.ExceptionObject as Exception, "fatal");
            System.Windows.Forms.Application.EnableVisualStyles();   // tray menu, GPU test window

            try { using (var g = System.Drawing.Graphics.FromHwnd(IntPtr.Zero)) dpiScale = g.DpiX / 96.0; } catch { }
            bool shot = args.Length >= 2 && args[0] == "--shot";
            // screenshot demo (only together with --shot): invented hardware, 2560×1440 at 1.5x scale
            if (shot && Array.IndexOf(args, "--demo") >= 0)
            {
                Demo.On = true;
                args = Array.FindAll(args, a => a != "--demo");
            }
            // --shot also accepts --scroll=N, --open-sensors (expand "All sensors") and --lang=xx
            if (shot)
            {
                foreach (var a in args)
                {
                    if (a.StartsWith("--scroll=")) int.TryParse(a.Substring(9), out Demo.ScrollY);
                    double num;
                    if (a.StartsWith("--w=") && double.TryParse(a.Substring(4), System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out num)) Demo.W = num;
                    if (a.StartsWith("--h=") && double.TryParse(a.Substring(4), System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out num)) Demo.H = num;
                    if (a.StartsWith("--scale=") && double.TryParse(a.Substring(8), System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out num)) Demo.ShotScale = num;
                    if (a == "--open-sensors") Demo.OpenSensors = true;
                    if (a.StartsWith("--lang=")) Demo.Lang = a.Substring(7);
                }
                args = Array.FindAll(args, a => !a.StartsWith("--scroll=") && !a.StartsWith("--w=") && !a.StartsWith("--h=") && !a.StartsWith("--scale=") && a != "--open-sensors" && !a.StartsWith("--lang="));
                Fluent.NoMica = true;
            }
            Settings.Load();
            L.Lang = Settings.Language;
            if (Demo.Lang != null) L.Lang = L.Normalize(Demo.Lang);
            if (Demo.On) Demo.PrepareSettings();

            if (args.Length >= 1 && args[0] == "--sensors") return SensorServer.Run(args);      // headless sensor service, no window
            if (args.Length >= 2 && (args[0] == "--dump" || args[0] == "--shot")) Telemetry.Off = true;
            if (args.Length >= 2 && args[0] == "--dump") return Dump(args[1]);

            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            Fluent.AccentMode = Settings.Accent;
            Fluent.Init(app, Settings.ThemeMode == 2 ? "dark" : Settings.ThemeMode == 1 ? "light" : "system");
            Theme.Init(1f);
            Theme.Set(Settings.ThemeMode);
            app.DispatcherUnhandledException += (s, e) =>
            {
                Telemetry.SaveCrash(e.Exception, "ui");
                e.Handled = true;
                if (shot) { Console.Error.WriteLine(e.Exception); app.Shutdown(3); return; }
                try { FxMessage.Show(L.T("Непредвиденная ошибка:") + "\n\n" + e.Exception.Message, "Foxide Helper", MessageBoxButtons.OK, MessageBoxIcon.Error); } catch { }
            };

            if (shot) return Shot(app, args);

            // after an update or a restart: let the previous instance exit first, otherwise the single-instance check stops us
            int waitPid;
            if (args.Length >= 2 && args[0] == "--wait-pid" && int.TryParse(args[1], out waitPid))
            {
                try { using (var p = System.Diagnostics.Process.GetProcessById(waitPid)) p.WaitForExit(15000); } catch { }
            }
            Updater.Cleanup();

            // single instance: a second launch just brings the running one to the front
            bool created;
            using (var showEvent = new System.Threading.EventWaitHandle(false, System.Threading.EventResetMode.AutoReset, @"Local\FoxideHelper.Show" + (Environment.GetEnvironmentVariable("FH_DATA_DIR") != null ? ".check" : ""), out created))
            {
                if (!created)
                {
                    if (Array.IndexOf(args, "--background") < 0) showEvent.Set();
                    return 0;
                }
                var form = new MainForm { StartHidden = Array.IndexOf(args, "--background") >= 0 };
                app.MainWindow = form;
                app.SessionEnding += (s, e) => form.SessionEnding();
                var waiter = new System.Threading.Thread(() =>
                {
                    while (true)
                    {
                        showEvent.WaitOne();
                        try { form.Dispatcher.BeginInvoke(new Action(form.ShowFromTray)); } catch { return; }
                    }
                }) { IsBackground = true };
                waiter.Start();
                if (form.StartHidden) form.RunHidden(); else form.Show();
                app.Run();
            }
            return 0;
        }

        // Diagnostics: write detected disks to a text file.
        static int Dump(string path)
        {
            var sb = new StringBuilder();
            try
            {
                foreach (var d in DiskService.Load())
                {
                    sb.AppendLine("Disk " + d.Number + ": " + d.Model + " | " + DiskService.FormatSize(d.Size) + " | " + d.KindName + " | " + d.BusName +
                        " | " + d.StyleName + " | rpm=" + d.Rpm + " (" + d.RpmSource + ") | health=" + d.Health + " (" + d.HealthStatus + ") predict=" + d.PredictFailure + " protected=" + d.IsProtected);
                    if (d.Rel != null)
                        sb.AppendLine("   rel: temp=" + d.Rel.Temperature + " wear=" + d.Rel.Wear + " poh=" + d.Rel.PowerOnHours + " rErr=" + d.Rel.ReadErrors);
                    else sb.AppendLine("   rel: n/a");
                    if (d.Smart != null)
                    {
                        sb.AppendLine("   smart: " + d.Smart.Source + " rows=" + d.Smart.Rows.Count);
                        foreach (var r in d.Smart.Rows)
                            sb.AppendLine("     " + r.Id + " " + r.Name + " = " + r.Value + " [" + r.Normalized + "] norm=" + r.Norm + " " + r.State + " " + r.Note);
                    }
                    else sb.AppendLine("   smart: n/a");
                    foreach (var p in d.Partitions)
                        sb.AppendLine("   #" + p.Number + " " + p.Type + " " + (p.Letter == '\0' ? "-" : p.Letter + ":") + " " + p.FileSystem + " '" + p.Label + "' " +
                            DiskService.FormatSize(p.Size) + (p.HasFree ? " free " + DiskService.FormatSize(p.Free) : "") + (p.IsService ? " [service]" : ""));
                }
            }
            catch (Exception ex) { sb.AppendLine("ERROR: " + ex); }
            File.WriteAllText(path, sb.ToString(), Encoding.UTF8);
            return 0;
        }

        // Diagnostics: render the window to PNG.  --shot out.png <section> <tab> <theme 1|2> [disk#] [height] [wait ms]
        static int Shot(Application app, string[] args)
        {
            string section = args.Length > 2 ? args[2] : "all";
            int tab = args.Length > 3 ? int.Parse(args[3]) : 0;
            if (args.Length > 4) Theme.Set(int.Parse(args[4]));
            int disk = args.Length > 5 ? int.Parse(args[5]) : -1;
            IsAdmin = true; // render-only: show admin-only pages
            double scale = Demo.On ? 1.5 : dpiScale;
            if (section == "confirm" || section == "msg")
            {
                Dlg dlg;
                if (section == "msg") dlg = FxMessage.Sample();
                else
                {
                    var list = Demo.On ? Demo.Disks() : DiskService.Load();
                    dlg = new ConfirmDialog(list.Find(x => x.Number == Math.Max(0, disk)) ?? list[0], new WipeOptions()).Dialog;
                }
                dlg.WindowStartupLocation = WindowStartupLocation.Manual; dlg.Left = -20000; dlg.Top = -20000; dlg.ShowInTaskbar = false; dlg.ShowActivated = false;
                dlg.Show();
                var root = (FrameworkElement)dlg.Content;
                root.UpdateLayout();
                Demo.Save(root, root.ActualWidth, root.ActualHeight, scale, args[1]);
                dlg.Close();
                return 0;
            }

            var f = new MainForm { WindowStartupLocation = WindowStartupLocation.Manual, Left = -20000, Top = -20000, ShowInTaskbar = false, ShowActivated = false };
            double w = Demo.On ? Demo.Width / scale : 1200, h = Demo.On ? Demo.Height / scale : 780;
            int hh;
            if (args.Length > 6 && int.TryParse(args[6], out hh)) h = hh;
            if (Demo.W > 0) w = Demo.W;
            if (Demo.H > 0) h = Demo.H;
            if (Demo.ShotScale > 0) scale = Demo.ShotScale;
            f.Width = w; f.Height = h;
            int code = 0;
            f.DisksLoaded += (s, e) =>
            {
                int wait;
                var t = new UiTimer { Interval = args.Length > 7 && int.TryParse(args[7], out wait) ? wait : 400 };
                try
                {
                    f.ForTest(section, tab);
                    if (disk >= 0) f.SelectDiskNumber(disk);
                }
                catch (Exception ex) { Console.Error.WriteLine(ex); code = 2; }
                t.Tick += (s2, e2) =>
                {
                    t.Stop();
                    try
                    {
                        if (section == "picker") { f.ShotPicker(args[1]); }
                        else
                        {
                            var root = (FrameworkElement)f.Content;
                            if (Demo.ScrollY > 0) { f.ScrollPage(Demo.ScrollY); }
                            Demo.Save(root, w, h, scale, args[1]);
                        }
                    }
                    catch (Exception ex) { Console.Error.WriteLine(ex); code = 2; }
                    f.ExitApp();
                };
                t.Start();
            };
            app.MainWindow = f;
            f.Show();
            app.Run();
            return code;
        }
    }
}
