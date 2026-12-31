using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using FoxideDisk.Ui;
using Control = System.Windows.FrameworkElement;
using W = System.Windows;
using WC = System.Windows.Controls;

namespace FoxideDisk
{
    /// <summary>Pages of the program itself: Settings, Background and notifications, Updates, About. Every change is saved and applied at once.</summary>
    public partial class MainForm
    {
        // ---------------------------------------------------------------- Settings
        void BuildSettings()
        {
            BeginPage();

            var look = Group(L.T("Оформление"));
            var cTheme = new Seg(Settings.ThemeMode, L.T("Как в системе"), L.T("Светлая"), L.T("Тёмная"));
            cTheme.Changed += (s, e) => { Settings.ThemeMode = cTheme.SelectedIndex; Settings.Save(); SetTheme(Settings.ThemeMode); };
            look.Controls.Add(FitRow(L.T("Тема"), cTheme));
            look.Controls.Add(FitRow(L.T("Цвет акцента"), U.Swatches(Settings.Accent, k => { Settings.Accent = k; Settings.Save(); Fluent.AccentMode = k; SetTheme(Settings.ThemeMode); })));
            var cLang = new ThemedCombo(L.Names);
            cLang.SelectedIndex = Math.Max(0, Array.IndexOf(L.Codes, Settings.Language));
            cLang.SelectedIndexChanged += (s, e) =>
            {
                string want = L.Codes[Math.Max(0, cLang.SelectedIndex)];
                if (want == Settings.Language) return;
                Settings.Language = want; Settings.Save();
                // asked in the language being switched to
                string[] q = want == "ru" ? new[] { "Язык", "Язык интерфейса изменится после перезапуска программы. Перезапустить сейчас?", "Перезапустить" }
                           : want == "sr-Latn" ? new[] { "Jezik", "Jezik interfejsa će se promeniti nakon ponovnog pokretanja programa. Pokrenuti ponovo sada?", "Pokreni ponovo" }
                           : new[] { "Language", "The interface language will change after the program restarts. Restart now?", "Restart" };
                if (FxMessage.Confirm(this, q[0], q[1], q[2], false))
                    RestartApp();
            };
            look.Controls.Add(SettingRow(L.T("Язык / Language"), cLang));
            page.Controls.Add(look);

            var lst = Group(L.T("Диски"), L.T("Если график выключен, вкладка «Здоровье» не опрашивает диск, пока вы смотрите его страницу."));
            var ta = new Toggle(L.T("Обновлять список при подключении и отключении устройств"), Settings.AutoRefresh);
            ta.CheckedChanged += (s, e) => { Settings.AutoRefresh = ta.Checked; Settings.Save(); };
            var tv = new Toggle(L.T("Показывать виртуальные диски (VHD, Storage Spaces)"), Settings.ShowVirtual);
            tv.CheckedChanged += (s, e) => { Settings.ShowVirtual = tv.Checked; Settings.Save(); UpdateCounts(); };
            var tl = new Toggle(L.T("Показывать график и обновлять температуру выбранного диска"), Settings.LiveTemp);
            tl.CheckedChanged += (s, e) =>
            {
                Settings.LiveTemp = tl.Checked; Settings.Save();
                if (tl.Checked) tempTimer.Start(); else tempTimer.Stop();
            };
            lst.Controls.Add(ta); lst.Controls.Add(tv); lst.Controls.Add(tl);
            page.Controls.Add(lst);

            var speed = Group(L.T("Тест скорости"));
            speed.Controls.Add(SettingRow(L.T("Размер тестового файла"), SizeCombo()));
            speed.Controls.Add(SettingRow(L.T("Длительность тестов 4K"), SecsCombo()));
            page.Controls.Add(speed);

            var fmt = Group(L.T("Форматирование по умолчанию"), L.T("Эти значения подставляются на вкладке «Очистка» для новых разделов."));
            string[] fsIds = { "NTFS", "exFAT", "FAT32" };
            var cFs = new ThemedCombo(L.T("NTFS — диски для Windows"), L.T("exFAT — флешки, Mac, PS4 / PS5, Xbox One"), L.T("FAT32 — старые ПК, PS3, Xbox 360, Wii, ТВ, магнитолы"));
            cFs.SelectedIndex = Math.Max(0, Array.IndexOf(fsIds, Settings.DefaultFs));
            cFs.SelectedIndexChanged += (s, e) => { Settings.DefaultFs = fsIds[cFs.SelectedIndex]; Settings.Save(); };
            var cSt = new Seg(Settings.DefaultStyle == "MBR" ? 1 : 0, "GPT", "MBR");
            cSt.Changed += (s, e) => { Settings.DefaultStyle = cSt.SelectedIndex == 1 ? "MBR" : "GPT"; Settings.Save(); };
            var tq = new Toggle(L.T("Быстрое форматирование"), Settings.QuickFormat);
            tq.CheckedChanged += (s, e) => { Settings.QuickFormat = tq.Checked; Settings.Save(); };
            fmt.Controls.Add(SettingRow(L.T("Файловая система"), cFs, null, 340));
            fmt.Controls.Add(FitRow(L.T("Стиль разделов"), cSt));
            fmt.Controls.Add(tq);
            page.Controls.Add(fmt);

            page.Controls.Add(SettingsPawnCard());
            EndPage();
        }

        /// <summary>Row with a control that keeps its own width (segments, colour samples); wraps under the label when there is no room.</summary>
        static Control FitRow(string label, Control ctl)
        {
            var p = new FitPanel();
            var t = new TextBlock(label, TStyle.Body) { VerticalAlignment = W.VerticalAlignment.Center };
            p.Children.Add(t); p.Children.Add(ctl);
            return p;
        }

        // ---------------------------------------------------------------- Background and notifications
        void BuildBackground()
        {
            BeginPage();
            var bg = Group(L.T("Работа в фоне"));
            var tAuto = new Toggle(L.T("Запускать вместе с Windows"), false) { Enabled = false, Note = L.T("Проверяю…") };
            var tTray = new Toggle(L.T("При закрытии сворачивать в трей"), Settings.MinimizeToTray) { Note = L.T("Программа останется работать значком у часов.") };
            tTray.CheckedChanged += (s, e) => { Settings.MinimizeToTray = tTray.Checked; Settings.Save(); InitTray(); };
            bool applying = false;
            tAuto.CheckedChanged += async (s, e) =>
            {
                if (applying) return;
                bool want = tAuto.Checked;
                tAuto.Enabled = false;
                tAuto.Note = want ? L.T("Создаю задачу в Планировщике…") : L.T("Удаляю задачу…");
                string err = await Task.Run(() => want ? Autostart.Enable() : Autostart.Disable());
                if (err != null)
                {
                    applying = true; tAuto.Checked = !want; applying = false;
                    FxMessage.Show(this, err, L.T("Автозапуск"), MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
                else if (want && !Settings.MinimizeToTray) tTray.Checked = true;   // background start needs the tray
                tAuto.Note = tAuto.Checked
                    ? L.F("Включено: задача «{0}» в Планировщике заданий, запуск через 15 с после входа, без запроса UAC. Если переместите FoxideHelper.exe — включите заново.", Autostart.TaskName)
                    : L.T("Выключено.");
                tAuto.Enabled = Program.IsAdmin;
            };
            bg.Controls.Add(tAuto);
            bg.Controls.Add(tTray);
            page.Controls.Add(bg);
            Task.Run(() => Autostart.IsEnabled()).ContinueWith(t => BeginInvoke(new Action(() =>
            {
                if (tAuto.IsDisposed) return;
                applying = true; tAuto.Checked = !t.IsFaulted && t.Result; applying = false;
                tAuto.Enabled = Program.IsAdmin;
                tAuto.Note = !Program.IsAdmin ? L.T("Нужны права администратора.") : tAuto.Checked
                    ? L.F("Включено: задача «{0}» в Планировщике заданий.", Autostart.TaskName)
                    : L.T("Выключено.");
            })));

            var menu = Group(L.T("Меню значка у часов"));
            var tSens = new Toggle(L.T("Температуры процессора, видеокарты и памяти"), Settings.TraySensors);
            tSens.CheckedChanged += (s, e) => { Settings.TraySensors = tSens.Checked; Settings.Save(); };
            menu.Controls.Add(tSens);
            if (BatteryService.HasBattery)
            {
                var tBat = new Toggle(L.T("Заряд и здоровье аккумулятора"), Settings.TrayBattery);
                tBat.CheckedChanged += (s, e) => { Settings.TrayBattery = tBat.Checked; Settings.Save(); };
                menu.Controls.Add(tBat);
            }
            page.Controls.Add(menu);

            var al = Group(L.T("Перегрев дисков"), L.T("Уведомление приходит в центр уведомлений Windows не чаще раза в 15 минут на диск и снова срабатывает, когда диск остынет на 3 °C ниже порога. Нажмите на уведомление, чтобы открыть этот диск."));
            var tAlerts = new Toggle(L.T("Уведомлять о перегреве дисков"), Settings.TempAlerts);
            int[] ssdT = { 50, 55, 60, 65, 70, 75, 80, 85 }, hddT = { 40, 45, 50, 55, 60, 65 }, every = { 10, 30, 60, 300 };
            var cSsd = new ThemedCombo(ssdT.Select(v => L.F("от {0} °C", v)).ToArray());
            cSsd.SelectedIndex = Math.Max(0, Array.IndexOf(ssdT, Settings.AlertSsd));
            var cHdd = new ThemedCombo(hddT.Select(v => L.F("от {0} °C", v)).ToArray());
            cHdd.SelectedIndex = Math.Max(0, Array.IndexOf(hddT, Settings.AlertHdd));
            var cEvery = new ThemedCombo(L.T("каждые 10 с"), L.T("каждые 30 с"), L.T("каждую минуту"), L.T("каждые 5 минут"));
            cEvery.SelectedIndex = Math.Max(0, Array.IndexOf(every, Settings.AlertIntervalSec));
            var tHdd = new Toggle(L.T("Проверять и HDD"), Settings.AlertPollHdd) { Note = L.T("Запросы могут не давать дискам засыпать.") };
            var test = new FlatButton(L.T("Показать пример"), BtnKind.Secondary, "bell");
            tip.SetToolTip(test, L.T("Показать пример уведомления"));
            Action sync = () => { cSsd.Enabled = cHdd.Enabled = cEvery.Enabled = tHdd.Enabled = test.Enabled = Settings.TempAlerts; };
            tAlerts.CheckedChanged += (s, e) => { Settings.TempAlerts = tAlerts.Checked; Settings.Save(); InitTray(); sync(); if (tAlerts.Checked) PollAlerts(); };
            cSsd.SelectedIndexChanged += (s, e) => { Settings.AlertSsd = ssdT[cSsd.SelectedIndex]; Settings.Save(); alertSent.Clear(); };
            cHdd.SelectedIndexChanged += (s, e) => { Settings.AlertHdd = hddT[cHdd.SelectedIndex]; Settings.Save(); alertSent.Clear(); };
            cEvery.SelectedIndexChanged += (s, e) => { Settings.AlertIntervalSec = every[cEvery.SelectedIndex]; Settings.Save(); alertTimer.Interval = Settings.AlertIntervalSec * 1000; };
            tHdd.CheckedChanged += (s, e) => { Settings.AlertPollHdd = tHdd.Checked; Settings.Save(); };
            test.Click += (s, e) =>
            {
                var d = sel ?? disks.FirstOrDefault();
                if (d == null) return;
                Notify(d, d.TempC ?? (d.IsRotating ? Settings.AlertHdd : Settings.AlertSsd), d.IsRotating ? Settings.AlertHdd : Settings.AlertSsd);
            };
            al.HeadRight = test;
            al.Controls.Add(tAlerts);
            al.Controls.Add(SettingRow(L.T("Порог для SSD / NVMe"), cSsd, null, 200));
            al.Controls.Add(SettingRow(L.T("Порог для HDD"), cHdd, null, 200));
            al.Controls.Add(SettingRow(L.T("Проверять температуру"), cEvery, null, 200));
            al.Controls.Add(tHdd);
            page.Controls.Add(al);
            sync();
            EndPage();
        }

        // ---------------------------------------------------------------- About
        void BuildAbout()
        {
            BeginPage();
            var hero = new WC.StackPanel { HorizontalAlignment = W.HorizontalAlignment.Center, MaxWidth = 560, Margin = new W.Thickness(0, 10, 0, 4) };
            try { hero.Children.Add(new WC.Image { Source = Fluent.Img(Logo.Render(192)), Width = 72, Height = 72 }); } catch { }
            var nm = U.Text("Foxide Helper", 22, "B.Text", true); nm.TextAlignment = W.TextAlignment.Center; hero.Children.Add(U.M(nm, 0, 10, 0, 2));
            var vt = U.Text(L.F("Версия {0}", Updater.CurrentText) + (Program.IsAdmin ? "  ·  " + L.T("запущена с правами администратора") : ""), 13, "B.Text2"); vt.TextAlignment = W.TextAlignment.Center; hero.Children.Add(vt);
            var ds = U.Text(L.T("Портативная утилита для дисков, памяти, процессора, видеокарты, аккумулятора и охлаждения. Установка не нужна — достаточно одного файла FoxideHelper.exe."), 13, "B.Text2"); ds.TextAlignment = W.TextAlignment.Center;
            hero.Children.Add(U.M(ds, 0, 8, 0, 0));
            page.Controls.Add(hero);

            var sup = Group(L.T("Поддержать проект"), L.T("Foxide Helper бесплатный и с открытым исходным кодом. Если программа вам помогла, поддержите разработку на Patreon."));
            sup.Controls.Add(LinkRow(L.T("Поддержать на Patreon"), null, "heart", U.Pink, () => { Telemetry.Count("action.patreon_settings"); OpenUrl(PatreonUrl); }));
            sup.Controls.Add(LinkRow(L.T("Исходный код на GitHub"), null, "globe", U.Dark, () => { Telemetry.Count("action.github"); OpenUrl(RepoUrl); }));
            page.Controls.Add(sup);

            var files = Group(L.T("Файлы и перезапуск"));
            files.Controls.Add(LinkRow(L.T("Открыть папку программы"), null, "folder", U.Blue, () => { try { Process.Start("explorer.exe", "/select,\"" + Program.Exe + "\""); } catch (Exception ex) { Toast(ex.Message); } }));
            files.Controls.Add(LinkRow(L.T("Открыть папку данных"), Demo.On ? null : (Settings.DataDir ?? L.T("не удалось создать")) + " — " + L.T("настройки и отчёты"), "folder", U.Teal, () => { try { if (Settings.DataDir != null) Process.Start("explorer.exe", "\"" + Settings.DataDir + "\""); } catch (Exception ex) { Toast(ex.Message); } }));
            files.Controls.Add(LinkRow(L.T("Перезапустить программу"), null, "refresh", U.Gray, RestartApp));
            page.Controls.Add(files);

            var stats = Group(L.T("Статистика и отчёты о сбоях"), L.T("Раз в день программа сообщает Foxide Studio версию программы и Windows, язык, число запусков, какими разделами и функциями пользовались, какие настройки включены и общие сведения о железе (сколько дисков каждого типа, производитель видеокарты, объём памяти, есть ли батарея), а при сбое — текст ошибки. Имени ПК, имени пользователя, моделей, серийных номеров и содержимого дисков в отчётах нет: копия программы отличается только случайным номером, созданным при первом запуске."));
            var tStats = new Toggle(L.T("Отправлять анонимную статистику и отчёты о сбоях"), Settings.SendStats);
            tStats.CheckedChanged += (s, e) => { Settings.SendStats = tStats.Checked; Settings.Save(); if (!tStats.Checked) Telemetry.DropPending(); };
            stats.Controls.Add(tStats);
            page.Controls.Add(stats);
            EndPage();
        }

        // ---------------------------------------------------------------- Updates
        bool updBusy;
        TextBlock updStatus;
        string updLast;
        UpdateInfo updFound;                 // a newer version found by the last check
        List<UpdateInfo> releases;           // all versions from GitHub, newest first
        string relError;
        bool relLoading;
        readonly HashSet<string> relOpen = new HashSet<string>();

        void SetUpdStatus(string text)
        {
            updLast = text;
            if (updStatus == null || updStatus.IsDisposed) return;
            updStatus.Text = text;
        }

        void BuildUpdates()
        {
            BeginPage();
            bool have = updFound != null;
            var g = Group("Foxide Helper", L.T("Обновления скачиваются из релизов GitHub-репозитория программы. Перед установкой проверяются размер и контрольная сумма SHA-256 файла."));
            var now = new FlatButton(L.T("Проверить обновления"), have ? BtnKind.Secondary : BtnKind.Primary, "refresh") { Enabled = !updBusy };
            now.Click += (s, e) => CheckForUpdates(true);
            g.HeadRight = now;
            updStatus = new TextBlock(updLast ?? L.F("Текущая версия {0}.", Updater.CurrentText), TStyle.Body);
            if (have)
            {
                var up = new FlatButton(L.T("Обновить"), BtnKind.Primary, "download") { Enabled = !updBusy };
                var u = updFound;
                up.Click += (s, e) => OfferUpdate(u);
                g.Controls.Add(new Row { MinHeight = 32 }.Add(updStatus, -1).Add(up, 130));
            }
            else g.Controls.Add(updStatus);
            var tUpd = new Toggle(L.T("Проверять обновления при запуске"), Settings.CheckUpdates);
            tUpd.CheckedChanged += (s, e) => { Settings.CheckUpdates = tUpd.Checked; Settings.Save(); };
            g.Controls.Add(tUpd);
            page.Controls.Add(g);

            var h = Group(L.T("История версий"));
            if (relLoading) { h.Controls.Add(new TextBlock(L.T("Загружаю список версий…"), TStyle.Muted)); }
            else if (relError != null)
            {
                var again = new FlatButton(L.T("Повторить"), BtnKind.Secondary);
                again.Click += (s, e) => LoadReleases(true);
                h.Controls.Add(new Row { MinHeight = 32 }.Add(new TextBlock(L.T("Не удалось загрузить список версий:") + " " + relError, TStyle.Muted), -1).Add(again, 130));
            }
            else if (releases == null)
            {
                var load = new FlatButton(L.T("Загрузить"), BtnKind.Secondary);
                load.Click += (s, e) => LoadReleases(true);
                h.Controls.Add(new Row { MinHeight = 32 }.Add(new TextBlock(L.T("Список изменений всех версий загружается с GitHub."), TStyle.Muted), -1).Add(load, 130));
            }
            else if (releases.Count == 0) h.Controls.Add(new TextBlock(L.T("Релизов пока нет."), TStyle.Muted));
            else foreach (var u in releases) h.Controls.Add(ReleaseRow(u));
            page.Controls.Add(h);
            EndPage();
            if (releases == null && !relLoading && relError == null && Settings.CheckUpdates) LoadReleases(false);
        }

        async void LoadReleases(bool manual)
        {
            if (relLoading) return;
            relLoading = true; relError = null;
            if (manual) Rebuild("updates");
            try
            {
                var l = await Task.Run(() => Demo.On ? Demo.Releases() : Updater.List());
                releases = l.OrderByDescending(x => x.Ver).ToList();
                if (relOpen.Count == 0 && releases.Count > 0) relOpen.Add(releases[0].Version);
            }
            catch (Exception ex) { relError = ex.Message; }
            relLoading = false;
            Rebuild("updates");
        }

        Control ReleaseRow(UpdateInfo u)
        {
            var box = new WC.StackPanel();
            box.SetValue(Stack.FlushProperty, true);
            var cur = new Version(Updater.CurrentText);
            string state = u.Ver == cur ? L.T("установлена") : u.Ver > cur ? L.T("новая") : null;
            DateTime t;
            string when = DateTime.TryParse(u.Released, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out t) ? t.ToString("d MMMM yyyy", L.Culture) : "";

            var head = new WC.DockPanel { Margin = new W.Thickness(14, 0, 14, 0), MinHeight = 46 };
            var chev = new WC.ContentControl { Focusable = false, VerticalAlignment = W.VerticalAlignment.Center }; WC.DockPanel.SetDock(chev, WC.Dock.Right); head.Children.Add(chev);
            var right = U.Text(when, 12.5, "B.Text2", false, false); right.VerticalAlignment = W.VerticalAlignment.Center; right.Margin = new W.Thickness(10, 0, 12, 0); WC.DockPanel.SetDock(right, WC.Dock.Right); head.Children.Add(right);
            var left = new WC.StackPanel { Orientation = WC.Orientation.Horizontal, VerticalAlignment = W.VerticalAlignment.Center };
            left.Children.Add(U.Text(u.Version, 14, "B.Text", true));
            if (state != null) { var st = U.Text(state, 12.5, u.Ver > cur ? "B.Acc" : "B.Text2"); st.Margin = new W.Thickness(10, 1, 0, 0); left.Children.Add(st); }
            head.Children.Add(left);
            var b = new WC.Button { Style = Fluent.St("Row"), Content = head };
            System.Windows.Automation.AutomationProperties.SetName(b, u.Version);
            box.Children.Add(b);

            var body = new WC.StackPanel { Margin = new W.Thickness(14, 0, 14, 14) };
            body.Children.Add(NotesView(u.Notes));
            var acts = new WC.StackPanel { Orientation = WC.Orientation.Horizontal, Margin = new W.Thickness(0, 12, 0, 0) };
            if (u.Ver > cur) acts.Children.Add(U.M(U.Btn(L.T("Обновить"), null, () => OfferUpdate(u), "download"), 0, 0, 8, 0));
            if (!string.IsNullOrEmpty(u.Page)) { string pg = u.Page; acts.Children.Add(U.Btn(L.T("Открыть на GitHub"), null, () => OpenUrl(pg), "globe")); }
            body.Children.Add(acts);
            box.Children.Add(body);
            Action mark = () => { bool open = relOpen.Contains(u.Version); body.Visibility = open ? W.Visibility.Visible : W.Visibility.Collapsed; chev.Content = U.Icon(open ? "chevron" : "fwd", 13, "B.Text2"); };
            b.Click += (s, e) => { if (!relOpen.Remove(u.Version)) relOpen.Add(u.Version); mark(); };
            mark();
            return box;
        }

        /// <summary>Release notes (simple Markdown: headings, lists, bold) as text blocks.</summary>
        static WC.StackPanel NotesView(string md)
        {
            var sp = new WC.StackPanel { MaxWidth = 860, HorizontalAlignment = W.HorizontalAlignment.Left };
            foreach (var raw in (md ?? "").Replace("\r", "").Split('\n'))
            {
                string s = raw.TrimEnd();
                if (s.Trim().Length == 0) continue;
                bool head = s.StartsWith("#"), li = s.TrimStart().StartsWith("- ") || s.TrimStart().StartsWith("* ");
                double indent = li ? (s.Length - s.TrimStart().Length) * 6 : 0;
                s = s.Trim().TrimStart('#').Trim();
                if (li) s = s.Substring(2);
                bool bold = head || s.StartsWith("**") && s.EndsWith("**");
                s = s.Replace("**", "").Replace("`", "");
                var t = U.Text(s, 13, bold ? "B.Text" : "B.Text2", bold); t.LineHeight = 19;
                if (!li) { sp.Children.Add(U.M(t, 0, bold ? 10 : 4, 0, 2)); continue; }
                var g = new WC.DockPanel { Margin = new W.Thickness(indent, 2, 0, 2) };
                var dot = U.Dot("B.Text2", 4); dot.VerticalAlignment = W.VerticalAlignment.Top; dot.Margin = new W.Thickness(3, 8, 9, 0); g.Children.Add(dot);
                g.Children.Add(t); sp.Children.Add(g);
            }
            if (sp.Children.Count == 0) sp.Children.Add(U.Text(L.T("Описания нет."), 13, "B.Text2"));
            return sp;
        }

        /// <summary>manual = the button on the page: the answer appears there; "skip this version" is ignored.</summary>
        async void CheckForUpdates(bool manual)
        {
            if (updBusy) return;
            updBusy = true;
            SetUpdStatus(L.T("Проверяю обновления…"));
            if (manual) Rebuild("updates");
            UpdateInfo u = null; string err = null;
            try
            {
                var l = await Task.Run(() => Updater.List());
                releases = l.OrderByDescending(x => x.Ver).ToList(); relError = null;
                if (relOpen.Count == 0 && releases.Count > 0) relOpen.Add(releases[0].Version);
                u = releases.Count > 0 && releases[0].Ver > Updater.Current ? releases[0] : null;
            }
            catch (Exception ex) { err = ex.Message; }
            updBusy = false;
            if (err == null) { updFound = u; nav["updates"].Badge = u != null ? u.Version : null; }
            SetUpdStatus(err != null ? L.T("Не удалось проверить обновления:") + " " + err
                : u == null ? L.F("Установлена последняя версия ({0}).", Updater.CurrentText)
                : L.F("Доступна версия {0}.", u.Version));
            Rebuild("updates");
            if (manual) { if (section != "updates") Toast(updLast); HideUpdateBanner(); return; }
            if (err != null || u == null || u.Version == Settings.SkipVersion) return;
            ShowUpdateBanner(u);
            if (!Visible && tray != null)
            {
                trayBalloonUpdate = true;
                tray.ShowBalloonTip(10000, L.T("Доступно обновление Foxide Helper"), L.F("Версия {0}. Нажмите, чтобы открыть программу и обновить.", u.Version), System.Windows.Forms.ToolTipIcon.Info);
            }
        }

        // ---- the strip "a new version is available" above the page
        bool trayBalloonUpdate;

        void ShowUpdateBanner(UpdateInfo u)
        {
            HideUpdateBanner();
            var bar = new WC.Border { CornerRadius = new W.CornerRadius(12), Padding = new W.Thickness(14, 7, 8, 7) };
            bar.SetResourceReference(WC.Border.BackgroundProperty, "B.InfoBg");
            var text = new TextBlock(L.F("Доступна новая версия Foxide Helper {0} (у вас {1}).", u.Version, Updater.CurrentText), TStyle.Body) { VerticalAlignment = W.VerticalAlignment.Center };
            var bUpd = new FlatButton(L.T("Обновить"), BtnKind.Primary);
            bUpd.Click += (s, e) => { HideUpdateBanner(); OfferUpdate(u); };
            var more = U.IconBtn("more", L.T("Ещё"), null, 18, "B.Text2");
            more.Click += (s, e) => U.Drop(more, m =>
            {
                m.Add(U.Item(L.T("Что нового"), () => { relOpen.Add(u.Version); SelectSection("updates"); }));
                m.Add(U.Item(L.T("Пропустить эту версию"), () => { Settings.SkipVersion = u.Version; Settings.Save(); HideUpdateBanner(); }));
                m.Add(U.Item(L.T("Не проверять обновления"), () =>
                {
                    Settings.CheckUpdates = false; Settings.Save(); HideUpdateBanner();
                    Toast(L.T("Проверка при запуске отключена. Включить снова можно в разделе «Обновления»."));
                    Rebuild("updates");
                }));
            });
            var x = U.IconBtn("x", L.T("Позже"), HideUpdateBanner, 14, "B.Text2");
            var row = new Row { MinHeight = 34, Gap = 6 };
            row.Add(U.Icon("download", 18, "B.Acc"), 26).Add(text, -1).Add(bUpd, 130).Add(more, 34).Add(x, 34);
            bar.Child = row;
            updHost.Child = bar;
            updHost.Visibility = W.Visibility.Visible;
        }

        void HideUpdateBanner()
        {
            if (updHost.Child == null) return;
            var b = updHost.Child; updHost.Child = null;
            updHost.Visibility = W.Visibility.Collapsed;
            Life.DisposeTree(b);
        }

        async void OfferUpdate(UpdateInfo u)
        {
            if (Locked() || updBusy) return;
            string text = L.F("Доступна новая версия Foxide Helper: {0} (у вас {1}).", u.Version, Updater.CurrentText) + "\n\n" + L.T("Скачать и установить сейчас? Программа перезапустится.") +
                "\n\n" + L.T("Если отказаться, напоминания об этой версии не будет — её можно установить в разделе «Обновления».");
            if (!FxMessage.ConfirmWith(this, L.T("Обновление"), text, L.T("Что нового"), NotesView(u.Notes), L.T("Обновить")))
            {
                Settings.SkipVersion = u.Version; Settings.Save();
                return;
            }
            if (Locked() || updBusy) return;
            updBusy = true;
            string file = null, err = null;
            try
            {
                file = await Task.Run(() => Updater.Download(u, p => BeginInvoke(new Action(() => { SetUpdStatus(L.F("Скачиваю версию {0}… {1}%", u.Version, p)); if (section != "updates") Toast(updLast); })),
                    System.Threading.CancellationToken.None));
            }
            catch (Exception ex) { err = ex.Message; }
            updBusy = false;
            if (err == null)
            {
                Settings.SkipVersion = ""; Settings.Save();
                Telemetry.Count("action.update_install");
                try { Updater.Install(file); }
                catch (Exception ex) { err = L.T("Не удалось заменить файл программы:") + " " + ex.Message + "\n\n" + L.T("Скачайте новую версию вручную со страницы релизов на GitHub."); }
            }
            if (err != null)
            {
                SetUpdStatus(L.T("Обновление не установлено."));
                FxMessage.Show(this, err, L.T("Обновления"), MessageBoxButtons.OK, MessageBoxIcon.Error);
                Updater.Cleanup();
                return;
            }
            ExitApp();
        }
    }
}
