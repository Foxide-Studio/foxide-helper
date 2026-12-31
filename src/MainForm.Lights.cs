using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FoxideDisk.Ui;
using Color = FoxideDisk.Ui.Color;
using RectangleF = System.Drawing.RectangleF;
using Control = System.Windows.FrameworkElement;
using W = System.Windows;
using WM = System.Windows.Media;

namespace FoxideDisk
{
    /// <summary>Strip with the current colours of a device.</summary>
    public class LightPreview : FxControl
    {
        int[] f;
        public int[] Frame { get { return f; } set { if (f == value || f != null && value != null && f.SequenceEqual(value)) return; f = value; Invalidate(); } }
        public LightPreview() { Height = Theme.Dp(14); }
        protected override void OnPaint(PaintEventArgs e)
        {
            double w = ActualWidth, h = ActualHeight; if (w <= 0) return;
            e.Graphics.Dc.PushClip(new WM.RectangleGeometry(new W.Rect(0, 0, w, h), h / 2, h / 2));
            if (f == null || f.Length == 0) e.Graphics.Dc.DrawRectangle(new WM.SolidColorBrush(Theme.P.Border), null, new W.Rect(0, 0, w, h));
            else
            {
                int n = Math.Min(f.Length, 120);
                for (int i = 0; i < n; i++)      // each one reaches the right edge: no seams between neighbours
                {
                    int c = f[i * f.Length / n];
                    if (i > 0 && c == f[(i - 1) * f.Length / n]) continue;
                    double a = Math.Floor(w * i / n);
                    e.Graphics.Dc.DrawRectangle(new WM.SolidColorBrush(Color.FromArgb(0xFF000000u | (uint)c)), null, new W.Rect(a, 0, w - a, h));
                }
            }
            e.Graphics.Dc.Pop();
        }
    }

    /// <summary>Colour choice: hue from left to right, white at the bottom.</summary>
    public class LightColorField : FxControl
    {
        int rgb; bool drag;
        public event EventHandler Picked;
        public int Rgb { get { return rgb; } set { if (rgb == value) return; rgb = value; Invalidate(); } }
        public LightColorField() { Height = Theme.Dp(96); Cursor = Cursors.Hand; }

        protected override void OnPaint(PaintEventArgs e)
        {
            var dc = e.Graphics.Dc; var r = new W.Rect(0, 0, ActualWidth, ActualHeight); if (r.Width <= 0) return;
            var hue = new WM.LinearGradientBrush { StartPoint = new W.Point(0, 0), EndPoint = new W.Point(1, 0) };
            for (int i = 0; i <= 6; i++) hue.GradientStops.Add(new WM.GradientStop(Color.FromArgb(0xFF000000u | (uint)LightFx.Hsv(i / 6.0, 1, 1)), i / 6.0));
            var white = new WM.LinearGradientBrush(WM.Color.FromArgb(0, 255, 255, 255), WM.Colors.White, 90);
            dc.PushClip(new WM.RectangleGeometry(r, 6, 6));
            dc.DrawRectangle(hue, null, r);
            dc.DrawRectangle(white, null, r);
            dc.Pop();
            double h, s, v; LightFx.ToHsv(rgb, out h, out s, out v);
            var p = new W.Point(Math.Max(8, Math.Min(r.Width - 8, h * r.Width)), Math.Max(8, Math.Min(r.Height - 8, (1 - s) * r.Height)));
            dc.DrawEllipse(new WM.SolidColorBrush(Color.FromArgb(0xFF000000u | (uint)rgb)), new WM.Pen(WM.Brushes.White, 2.5), p, 7, 7);
            dc.DrawEllipse(null, new WM.Pen(new WM.SolidColorBrush(WM.Color.FromArgb(150, 0, 0, 0)), 1), p, 8.5, 8.5);
        }

        void Pick(MouseEventArgs e)
        {
            double x = Math.Max(0, Math.Min(0.9999, e.X / Math.Max(1, ActualWidth))), y = Math.Max(0, Math.Min(1, e.Y / Math.Max(1, ActualHeight)));
            Rgb = LightFx.Hsv(x, 1 - y, 1);
            if (Picked != null) Picked(this, EventArgs.Empty);
        }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button != MouseButtons.Left) return; drag = Capture = true; Pick(e); }
        protected override void OnMouseMove(MouseEventArgs e) { if (drag && e.Button == MouseButtons.Left) Pick(e); }
        protected override void OnMouseUp(MouseEventArgs e) { drag = false; Capture = false; }
    }

    /// <summary>Accessories → Lighting: external devices, motherboard and graphics card.</summary>
    public partial class MainForm
    {
        LightEngine lights;

        void StartLights(bool force)
        {
            if (lights != null || Demo.On || !force && !LightCfgs.AnyActive) return;
            lights = new LightEngine(src => SourceValue(FanSources(), src));
            lights.Start();
        }

        void StopLights() { if (lights != null) lights.Dispose(); lights = null; }

        static string LightType(int type)
        {
            switch (type)
            {
                case 0: return L.T("Материнская плата");
                case 1: return L.T("Оперативная память");
                case 2: return L.T("Видеокарта");
                case 3: return L.T("Охлаждение");
                case 4: return L.T("Светодиодная лента");
                case 5: case 18: return L.T("Клавиатура");
                case 6: return L.T("Мышь");
                case 7: return L.T("Коврик");
                case 8: case 9: return L.T("Гарнитура");
                case 10: return L.T("Геймпад");
                case 11: return L.T("Светильник");
                case 12: return L.T("Колонки");
                case 14: return L.T("Накопитель");
                case 15: return L.T("Корпус");
                case 16: return L.T("Микрофон");
                case 19: return L.T("Ноутбук");
                case 20: return L.T("Монитор");
                default: return L.T("Устройство");
            }
        }

        static string LightSource(string s) { return s == "hid" ? "Windows Dynamic Lighting" : s == "nvidia" ? "NVIDIA" : "OpenRGB"; }

        sealed class DemoLight : LightDevice
        {
            public DemoLight(string name, string source, int type, int leds) { Key = "demo " + name; Name = name; Source = source; Type = type; Pos = Enumerable.Range(0, leds).Select(i => leds == 1 ? 0.5 : i / (double)(leds - 1)).ToArray(); }
            public override void Show(int[] rgb) { }
            public override void Release() { }
        }

        LightDevice[] LightDevices()
        {
            if (Demo.On && Environment.GetEnvironmentVariable("FH_NO_LIGHTS") != "1")
                return new LightDevice[] { new DemoLight("ASUS ROG STRIX B650E-F", "openrgb", 0, 24), new DemoLight("NVIDIA GeForce RTX 4070", "nvidia", 2, 2), new DemoLight("Aurora K75", "hid", 5, 84) };
            return lights != null ? lights.Devices : new LightDevice[0];
        }

        /// <summary>Effect, colour, brightness and speed. The caller stores the settings in changed().</summary>
        Stack LightEditor(LightCfg cfg, bool live, bool brightnessOnly, bool canNone, Action changed)
        {
            var box = new Stack { Pad = 0, Gap = 10 };
            var ids = new List<string>(); var names = new List<string>();
            Action<string, string> add = (id, n) => { ids.Add(id); names.Add(n); };
            if (canNone) add("none", L.T("Не управлять"));
            add("off", L.T("Выключить")); add("static", L.T("Один цвет"));
            if (live)
            {
                add("breath", L.T("Дыхание"));
                if (!brightnessOnly) { add("cycle", L.T("Смена цветов")); add("wave", L.T("Радуга")); add("temp", L.T("По температуре")); }
            }
            var mode = new ThemedCombo(names.ToArray());
            mode.SelectedIndex = Math.Max(0, ids.IndexOf(cfg.Mode));
            box.Controls.Add(FormRow(L.T("Эффект"), mode, 150));

            var srcIds = new[] { "max", "cpu", "gpu" };
            var src = new ThemedCombo(L.T("Максимум: процессор или видеокарта"), L.T("Процессор"), L.T("Видеокарта"));
            src.SelectedIndex = Math.Max(0, Array.IndexOf(srcIds, cfg.Src));
            var srcRow = FormRow(L.T("Датчик"), src, 150);
            var srcHint = new TextBlock(L.T("До 40 °C — синий, 60 °C — зелёный, 75 °C — жёлтый, от 90 °C — красный."), TStyle.Small);
            box.Controls.Add(srcRow); box.Controls.Add(srcHint);

            var field = new LightColorField { Rgb = cfg.Color };
            var hex = new Ui.TextBox { MaxLength = 7, Text = "#" + cfg.Color.ToString("X6") };
            var hexRow = new Row { MinHeight = 36 }.Add(new TextBlock(L.T("Код цвета"), TStyle.Body) { Single = true }, 150).Add(hex, 120).Add(new Panel(), -1);
            box.Controls.Add(field); box.Controls.Add(hexRow);

            var bright = new Slider { Minimum = 10, Maximum = 100, Step = 5 }; bright.SetSilently(cfg.Bright);
            var bval = new TextBlock(cfg.Bright + " %", TStyle.Bold) { Single = true };
            var brow = new Row { MinHeight = 34 }.Add(new TextBlock(L.T("Яркость"), TStyle.Body) { Single = true }, 150).Add(bright, -1).Add(bval, 60);
            var speed = new Slider { Minimum = 1, Maximum = 100 }; speed.SetSilently(cfg.Speed);
            var sval = new TextBlock(cfg.Speed + " %", TStyle.Bold) { Single = true };
            var srow = new Row { MinHeight = 34 }.Add(new TextBlock(L.T("Скорость"), TStyle.Body) { Single = true }, 150).Add(speed, -1).Add(sval, 60);
            box.Controls.Add(brow); box.Controls.Add(srow);

            Action layout = () =>
            {
                string m = ids[Math.Max(0, mode.SelectedIndex)];
                field.Visible = hexRow.Visible = (m == "static" || m == "breath") && !brightnessOnly;
                brow.Visible = m != "none" && m != "off";
                srow.Visible = m == "breath" || m == "cycle" || m == "wave";
                srcRow.Visible = srcHint.Visible = m == "temp";
                box.PerformLayout();
                if (page != null) page.PerformLayout();
            };
            // dragging gives dozens of changes a second: store the last one
            var save = new UiTimer { Interval = 60 };
            save.Tick += (s, e) => { save.Stop(); changed(); };
            Action soon = () => { save.Stop(); save.Start(); };
            box.Disposed += (s, e) => { if (save.Enabled) { save.Stop(); changed(); } save.Dispose(); };
            mode.SelectedIndexChanged += (s, e) =>
            {
                if (mode.SelectedIndex < 0 || cfg.Mode == ids[mode.SelectedIndex]) return;
                cfg.Mode = ids[mode.SelectedIndex]; layout(); changed();
                Telemetry.Count("action.light_" + cfg.Mode);
            };
            src.SelectedIndexChanged += (s, e) => { if (src.SelectedIndex >= 0) { cfg.Src = srcIds[src.SelectedIndex]; changed(); } };
            field.Picked += (s, e) => { cfg.Color = field.Rgb; hex.Text = "#" + cfg.Color.ToString("X6"); soon(); };
            hex.TextChanged += (s, e) =>
            {
                int v; string t = hex.Text.Trim().TrimStart('#');
                if (!hex.Focused || t.Length != 6 || !int.TryParse(t, System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture, out v) || v == cfg.Color) return;
                cfg.Color = v; field.Rgb = v; soon();
            };
            bright.ValueChanged += (s, e) => { cfg.Bright = (int)bright.Value; bval.Text = cfg.Bright + " %"; soon(); };
            speed.ValueChanged += (s, e) => { cfg.Speed = (int)speed.Value; sval.Text = cfg.Speed + " %"; soon(); };
            layout();
            return box;
        }

        /// <summary>Installed OpenRGB. Only Program Files: the program runs as administrator and must not start files anyone can replace.</summary>
        static string OpenRgbExe()
        {
            foreach (var root in new[] { Environment.GetEnvironmentVariable("ProgramW6432"), Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86) })
            {
                if (string.IsNullOrEmpty(root)) continue;
                string p = Path.Combine(root, "OpenRGB", "OpenRGB.exe");
                if (File.Exists(p)) return p;
            }
            return null;
        }

        /// <summary>"Use Dynamic Lighting on my devices" in Windows: Windows and the program would repaint the same keyboard.</summary>
        static bool WindowsLighting()
        {
            try { using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Lighting")) return k != null && Convert.ToInt32(k.GetValue("AmbientLightingEnabled", 0)) == 1; }
            catch (Exception) { return false; }
        }

        static void OpenShell(string what)
        {
            try { System.Diagnostics.Process.Start("explorer.exe", what); } catch (Exception) { }
        }

        void BuildLights()
        {
            StartLights(true);
            if (lights != null) { lights.Watching = true; lights.Rescan(); }
            BeginPage();
            var devs = LightDevices();
            Func<LightDevice[], string> sigOf = a => string.Join("|", a.Select(d => d.Key + d.Live).ToArray());
            string sig = sigOf(devs);
            bool org0 = lights != null && lights.OpenRgbConnected, searched = Demo.On || lights != null && lights.Scans > 0;
            var ticks = new List<Action>();
            Action touched = () => { if (lights != null) lights.Changed(); };

            if (devs.Length == 0)
                page.Controls.Add(searched
                    ? new Banner(BannerKind.Info, L.T("Устройства с подсветкой не найдены"), L.T("Подключите клавиатуру или мышь с поддержкой Windows Dynamic Lighting. Для материнской платы, памяти и большинства видеокарт нужен запущенный OpenRGB — см. ниже."))
                    : new Banner(BannerKind.Info, L.T("Поиск устройств…"), L.T("Обычно это занимает несколько секунд.")));
            if (devs.Any(d => d.Source == "hid") && WindowsLighting())
            {
                var c = Card(L.T("Подсветкой управляет и Windows"), L.T("В параметрах Windows включено «Использовать динамическое освещение»: система и программа будут перекрашивать одни и те же устройства по очереди. Выключите его в Windows, чтобы управлять отсюда."));
                var b = new FlatButton(L.T("Открыть параметры Windows"), BtnKind.Secondary, "\uE713");
                b.Click += (s, e) => OpenShell("ms-settings:personalization-lighting");
                c.Controls.Add(new Row { MinHeight = 38 }.Add(b, 280).Add(new Panel(), -1));
                page.Controls.Add(c);
            }

            if (devs.Length > 1)
            {
                var all = Card(L.T("Все устройства сразу"), L.T("Один эффект для всех найденных устройств. Где эффект не поддерживается, будет просто выбранный цвет."));
                var cfg = LightCfgs.Get(devs[0].Key); if (cfg.Mode == "none") cfg.Mode = "static";
                all.Controls.Add(LightEditor(cfg, true, false, false, () => { }));
                var apply = new FlatButton(L.T("Применить ко всем"), BtnKind.Primary, "\uE73E");
                var none = new FlatButton(L.T("Не управлять ни одним"), BtnKind.Ghost);
                apply.Click += (s, e) =>
                {
                    foreach (var d in LightDevices())
                    {
                        var c = cfg.Copy();
                        if (c.Animated && !d.Live || d.BrightnessOnly && (c.Mode == "cycle" || c.Mode == "wave" || c.Mode == "temp")) c.Mode = "static";
                        LightCfgs.Set(d.Key, c);
                    }
                    Telemetry.Count("action.light_all"); touched(); RebuildLights();
                };
                none.Click += (s, e) =>
                {
                    foreach (var d in LightDevices()) { var c = LightCfgs.Get(d.Key); c.Mode = "none"; LightCfgs.Set(d.Key, c); }
                    touched(); RebuildLights();
                };
                all.Controls.Add(new Row { MinHeight = 38 }.Add(apply, 220).Add(none, 240).Add(new Panel(), -1));
                page.Controls.Add(all);
            }

            var clock = System.Diagnostics.Stopwatch.StartNew();
            foreach (var dev in devs)
            {
                var d = dev; string key = d.Key;
                var cfg = LightCfgs.Get(key);
                if (Demo.On && cfg.Mode == "none") { cfg.Mode = d.Type == 0 ? "wave" : d.Type == 2 ? "temp" : "static"; cfg.Color = 0x8A2BE2; }
                var card = Card(d.Name, LightType(d.Type) + "  ·  " + LightSource(d.Source) + "  ·  " + L.F("светодиодов: {0}", d.Count));
                var view = new LightPreview();
                var err = new TextBlock("", TStyle.Small) { ColorFn = () => Theme.P.Warning, Visible = false };
                card.Controls.Add(view); card.Controls.Add(err);
                card.Controls.Add(LightEditor(cfg, d.Live, d.BrightnessOnly, true, () => { if (!Demo.On) LightCfgs.Set(key, cfg); touched(); }));
                if (!d.Live) card.Controls.Add(new TextBlock(L.T("Это устройство хранит цвет в своей памяти и не рассчитано на частую смену, поэтому доступен только постоянный цвет."), TStyle.Small));
                page.Controls.Add(card);
                ticks.Add(() =>
                {
                    // after the list is re-read the same device is another object
                    var now = LightDevices().FirstOrDefault(x => x.Key == key) ?? d;
                    view.Frame = Demo.On ? (cfg.Mode == "none" ? null : LightFx.Frame(cfg, d.Pos, clock.Elapsed.TotalSeconds, 62)) : now.View;
                    string er = now.Error;
                    if (err.Visible != (er != null) || er != null && !err.Text.EndsWith(er))
                    {
                        err.Text = er == null ? "" : L.T("Устройство не приняло команду, попробуем ещё раз:") + " " + er;
                        err.Visible = er != null; page.PerformLayout();
                    }
                });
            }

            var srcCard = Card(L.T("Материнская плата, память и видеокарта"),
                L.T("Производители не открывают протоколы подсветки плат, памяти и большинства видеокарт. Их знает бесплатная программа OpenRGB: пока она запущена с включённым сервером SDK, её устройства появляются здесь. Клавиатуры и мыши с Dynamic Lighting и часть видеокарт NVIDIA работают без неё."));
            string exe = OpenRgbExe();
            if (org0 || Demo.On && devs.Length > 0) srcCard.Controls.Add(new Banner(BannerKind.Success, L.T("OpenRGB подключён"), L.F("Устройств через OpenRGB: {0}", devs.Count(x => x.Source == "openrgb"))));
            else
            {
                srcCard.Controls.Add(new Banner(BannerKind.Info, L.T("OpenRGB не запущен"), exe != null
                    ? L.T("Программа установлена. Нажмите «Запустить OpenRGB» — она откроется свёрнутой с включённым сервером.")
                    : L.T("Установите OpenRGB с официального сайта, откройте вкладку SDK Server и нажмите Start Server. Программа подключается только к этому компьютеру.")));
                var row = new Row { MinHeight = 38 };
                if (exe != null)
                {
                    var run = new FlatButton(L.T("Запустить OpenRGB"), BtnKind.Primary, "\uE768");
                    run.Click += (s, e) =>
                    {
                        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(exe, "--server --server-host 127.0.0.1 --startminimized") { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(exe) }); run.Enabled = false; }
                        catch (Exception ex) { FxMessage.Show(this, ex.Message, "OpenRGB", MessageBoxButtons.OK, MessageBoxIcon.Error); }
                        Telemetry.Count("action.light_openrgb");
                    };
                    row.Add(run, 220);
                }
                else
                {
                    var site = new FlatButton(L.T("Сайт OpenRGB"), BtnKind.Secondary, "\uE774");
                    site.Click += (s, e) => OpenShell("https://openrgb.org/");
                    row.Add(site, 200);
                }
                srcCard.Controls.Add(row.Add(new Panel(), -1));
            }
            srcCard.Controls.Add(new TextBlock(L.T("Эффекты работают, пока программа открыта (в том числе свёрнута в трей). При выходе постоянный цвет остаётся, а анимация возвращается под управление устройства. Не запускайте одновременно программы производителя (Armoury Crate, iCUE, Mystic Light): они перекрасят устройства по-своему."), TStyle.Small));
            page.Controls.Add(srcCard);

            Action tick = () => { foreach (var t in ticks) t(); };
            var timer = new UiTimer { Interval = 60 };
            timer.Tick += (s, e) =>
            {
                if (!AccShown("light")) return;
                if (!Demo.On && lights != null && !W.Input.Mouse.LeftButton.Equals(W.Input.MouseButtonState.Pressed) &&
                    (sigOf(LightDevices()) != sig || lights.OpenRgbConnected != org0 || !searched && lights.Scans > 0)) { RebuildLights(); return; }
                tick();
            };
            var guard = srcCard;
            guard.Disposed += (s, e) => { timer.Dispose(); if (lights != null) lights.Watching = false; };
            tick();
            timer.Start();
            EndPage();
        }

        void RebuildLights() { if (AccShown("light")) using (Freeze()) BuildLights(); }
    }
}
