using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows.Shell;
using FoxideDisk.Ui;
using Control = System.Windows.FrameworkElement;
using W = System.Windows;
using WC = System.Windows.Controls;
using WI = System.Windows.Input;
using WM = System.Windows.Media;

namespace FoxideDisk
{
    /// <summary>The shell: sidebar with search and disks, page header with Back / Forward, history, hot keys, short messages.</summary>
    public partial class MainForm
    {
        WC.Grid shell, mainCol;
        WC.ColumnDefinition sideCol;
        WC.Border side, subHost, updHost, toastBox;
        WC.StackPanel navBox, navDisks, foundBox, brand;
        WC.TextBlock hTitle, hSub, toastText;
        WC.TextBox find;
        WC.Button btnBack, btnFwd, btnSide, btnFind;
        WC.Border headLine;
        WC.ScrollViewer pageScroll;
        Stack page;
        W.FrameworkElement navFoot;
        readonly List<W.UIElement> wideOnly = new List<W.UIElement>();      // captions that disappear in the narrow sidebar
        readonly Dictionary<string, NavItem> nav = new Dictionary<string, NavItem>();
        bool narrow;                     // the sidebar shows only icons now
        bool? narrowUser;                // chosen by the button until the window crosses the threshold
        const double SideMin = 220, SideMax = 420, SideDef = 256, SideNarrow = 62, NarrowAt = 900;

        static WC.ScrollViewer Scroll(W.UIElement c)
        {
            return new WC.ScrollViewer { Content = c, VerticalScrollBarVisibility = WC.ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = WC.ScrollBarVisibility.Disabled, Focusable = false };
        }

        static T Hit<T>(T e) where T : W.UIElement { WindowChrome.SetIsHitTestVisibleInChrome(e, true); return e; }

        void BuildShell()
        {
            shell = new WC.Grid();
            sideCol = new WC.ColumnDefinition { Width = new W.GridLength(Settings.SideWidth), MinWidth = SideNarrow, MaxWidth = SideMax };
            shell.ColumnDefinitions.Add(sideCol);
            shell.ColumnDefinitions.Add(new WC.ColumnDefinition());

            // ---------------------------------------------------------------- sidebar
            var sg = new WC.Grid();
            foreach (var h in new[] { W.GridLength.Auto, W.GridLength.Auto, new W.GridLength(1, W.GridUnitType.Star), W.GridLength.Auto }) sg.RowDefinitions.Add(new WC.RowDefinition { Height = h });
            side = new WC.Border { Child = sg };
            side.SetResourceReference(WC.Border.BackgroundProperty, "B.Side");
            shell.Children.Add(side);

            var top = new WC.DockPanel { Height = 50, Margin = new W.Thickness(14, 0, 8, 0) };
            btnSide = Hit(U.IconBtn("sidebar", L.T("Свернуть панель") + " (Ctrl+B)", () => SetSidebarCollapsed(!narrow, true), 18, "B.Text2"));
            WC.DockPanel.SetDock(btnSide, WC.Dock.Right); top.Children.Add(btnSide);
            brand = new WC.StackPanel { Orientation = WC.Orientation.Horizontal, VerticalAlignment = W.VerticalAlignment.Center };
            try { brand.Children.Add(new WC.Image { Source = Fluent.Img(Logo.Render(96)), Width = 24, Height = 24 }); } catch { }
            brand.Children.Add(U.M(U.Text("Foxide Helper", 14, "B.Text", true, false), 9, 0, 0, 1));
            top.Children.Add(brand);
            sg.Children.Add(top);

            var fg = new WC.Grid { Margin = new W.Thickness(10, 0, 10, 8) };
            find = new WC.TextBox { Tag = L.T("Поиск"), Padding = new W.Thickness(30, 5, 8, 6), FontSize = 13.5 };
            System.Windows.Automation.AutomationProperties.SetName(find, L.T("Поиск"));
            find.TextChanged += (s, e) => ShowFound();
            find.PreviewKeyDown += FindKeys;
            var ic = U.Icon("search", 15, "B.Text2"); ic.HorizontalAlignment = W.HorizontalAlignment.Left; ic.Margin = new W.Thickness(9, 0, 0, 0); ic.IsHitTestVisible = false;
            btnFind = U.IconBtn("search", L.T("Поиск") + " (Ctrl+F)", FocusSearch, 17, "B.Text2"); btnFind.Visibility = W.Visibility.Collapsed; btnFind.HorizontalAlignment = W.HorizontalAlignment.Center;
            fg.Children.Add(find); fg.Children.Add(ic); fg.Children.Add(btnFind);
            wideOnly.Add(find); wideOnly.Add(ic);
            WC.Grid.SetRow(fg, 1); sg.Children.Add(fg);

            navBox = new WC.StackPanel { Margin = new W.Thickness(10, 0, 10, 10) };
            AddNav(navBox, "home", L.T("Главная"), "home", U.Blue);
            NavCaption(navBox, L.T("Диски"));
            AddNav(navBox, "all", L.T("Все диски"), "hdd", U.Dark);
            navDisks = new WC.StackPanel(); navBox.Children.Add(navDisks);
            NavCaption(navBox, L.T("Компьютер"));
            AddNav(navBox, "cpu", L.T("Процессор"), "chip", U.Indigo);
            AddNav(navBox, "gpu", L.T("Видеокарта"), "gpu", U.Purple);
            AddNav(navBox, "ram", L.T("Оперативная память"), "ram", U.Teal);
            AddNav(navBox, "cooling", L.T("Охлаждение"), "fan", U.Blue);
            if (BatteryService.HasBattery) AddNav(navBox, "battery", L.T("Аккумулятор"), "battery", U.Green);
            NavCaption(navBox, L.T("Устройства"));
            AddNav(navBox, "gamepad", L.T("Геймпад"), "gamepad", U.Dark);
            AddNav(navBox, "keyboard", L.T("Клавиатура"), "keyboard", U.Gray);
            AddNav(navBox, "mouse", L.T("Мышь"), "mouse", U.Gray);
            AddNav(navBox, "light", L.T("Подсветка"), "light", U.Orange);
            NavCaption(navBox, L.T("Программа"));
            AddNav(navBox, "background", L.T("Фон и уведомления"), "bell", U.Red);
            AddNav(navBox, "updates", L.T("Обновления"), "download", U.Green);
            AddNav(navBox, "settings", L.T("Настройки"), "settings", U.Gray);
            AddNav(navBox, "about", L.T("О программе"), "info", U.Blue);
            foundBox = new WC.StackPanel { Margin = new W.Thickness(10, 0, 10, 10), Visibility = W.Visibility.Collapsed };
            var both = new WC.Grid(); both.Children.Add(navBox); both.Children.Add(foundBox);
            var ns = Scroll(both); WC.Grid.SetRow(ns, 2); sg.Children.Add(ns);

            var foot = new WC.StackPanel { Margin = new W.Thickness(10, 6, 10, 10) };
            var pat = new NavItem("patreon", L.T("Поддержать на Patreon"), "heart", U.Pink);
            pat.Click += (s, e) => { Telemetry.Count("action.patreon_sidebar"); OpenUrl(PatreonUrl); };
            nav["patreon"] = pat; foot.Children.Add(pat);
            if (!Program.IsAdmin)
            {
                var adm = U.Text(L.T("Без прав администратора — очистка недоступна"), 11.5, "B.Warn"); adm.Margin = new W.Thickness(8, 5, 8, 0);
                foot.Children.Add(adm); wideOnly.Add(adm);
            }
            navFoot = foot;
            WC.Grid.SetRow(foot, 3); sg.Children.Add(foot);

            var split = new WC.GridSplitter { Width = 7, HorizontalAlignment = W.HorizontalAlignment.Right, VerticalAlignment = W.VerticalAlignment.Stretch, Background = WM.Brushes.Transparent, ResizeBehavior = WC.GridResizeBehavior.CurrentAndNext, Focusable = false, Margin = new W.Thickness(0, 50, -3, 0) };
            WC.Panel.SetZIndex(split, 5);
            split.DragCompleted += (s, e) => { if (narrow) return; Settings.SideWidth = (int)Math.Max(SideMin, Math.Min(SideMax, sideCol.ActualWidth)); Settings.Save(); };
            split.MouseDoubleClick += (s, e) => { if (narrow) return; Settings.SideWidth = (int)SideDef; Settings.Save(); sideCol.Width = new W.GridLength(SideDef); };
            shell.Children.Add(split);

            // ---------------------------------------------------------------- header, sub-header, page
            mainCol = new WC.Grid();
            foreach (var h in new[] { W.GridLength.Auto, W.GridLength.Auto, W.GridLength.Auto, new W.GridLength(1, W.GridUnitType.Star) }) mainCol.RowDefinitions.Add(new WC.RowDefinition { Height = h });
            WC.Grid.SetColumn(mainCol, 1);
            shell.Children.Add(mainCol);

            var bar = new WC.DockPanel { Height = 60, Margin = new W.Thickness(14, 0, 148, 0) };
            var arrows = new WC.StackPanel { Orientation = WC.Orientation.Horizontal, VerticalAlignment = W.VerticalAlignment.Center };
            btnBack = Hit(U.IconBtn("back", L.T("Назад") + " (Alt+←)", () => GoHistory(-1), 17));
            btnFwd = Hit(U.IconBtn("fwd", L.T("Вперёд") + " (Alt+→)", () => GoHistory(1), 17));
            arrows.Children.Add(btnBack); arrows.Children.Add(btnFwd);
            WC.DockPanel.SetDock(arrows, WC.Dock.Left); bar.Children.Add(arrows);
            var tt = new WC.StackPanel { VerticalAlignment = W.VerticalAlignment.Center, Margin = new W.Thickness(8, 0, 0, 0) };
            hTitle = U.Text("", 20, "B.Text", false, false); hTitle.FontWeight = W.FontWeights.Bold; hTitle.FontFamily = Fluent.Display;
            hSub = U.Text("", 12, "B.Text2", false, false);
            tt.Children.Add(hTitle); tt.Children.Add(hSub); bar.Children.Add(tt);
            mainCol.Children.Add(bar);

            updHost = new WC.Border { Visibility = W.Visibility.Collapsed, Margin = new W.Thickness(24, 2, 24, 10), MaxWidth = 1400 };
            WC.Grid.SetRow(updHost, 1); mainCol.Children.Add(updHost);
            subHost = new WC.Border { Visibility = W.Visibility.Collapsed, Margin = new W.Thickness(24, 0, 24, 8), MaxWidth = 1400 };
            WC.Grid.SetRow(subHost, 2); mainCol.Children.Add(subHost);

            page = new Stack { Pad = 0, Gap = 22, Margin = new W.Thickness(24, 8, 24, 32), MaxWidth = 1400 };
            pageScroll = Scroll(page);
            WC.Grid.SetRow(pageScroll, 3); mainCol.Children.Add(pageScroll);
            headLine = new WC.Border { Height = 1, VerticalAlignment = W.VerticalAlignment.Top, Opacity = 0, IsHitTestVisible = false };
            headLine.SetResourceReference(WC.Border.BackgroundProperty, "B.Sep");
            WC.Grid.SetRow(headLine, 3); mainCol.Children.Add(headLine);
            pageScroll.ScrollChanged += (s, e) => headLine.Opacity = pageScroll.VerticalOffset > 2 ? 1 : 0;

            toastText = U.Text("", 13.5, "B.Text"); toastText.MaxWidth = 520; toastText.TextAlignment = W.TextAlignment.Center;
            toastBox = new WC.Border { Child = toastText, CornerRadius = new W.CornerRadius(12), Padding = new W.Thickness(18, 10, 18, 11), HorizontalAlignment = W.HorizontalAlignment.Center, VerticalAlignment = W.VerticalAlignment.Bottom, Margin = new W.Thickness(24, 0, 24, 24), BorderThickness = new W.Thickness(1), Visibility = W.Visibility.Collapsed };
            toastBox.SetResourceReference(WC.Border.BackgroundProperty, "B.Menu"); toastBox.SetResourceReference(WC.Border.BorderBrushProperty, "B.MenuStroke");
            toastBox.Effect = new WM.Effects.DropShadowEffect { BlurRadius = 22, ShadowDepth = 5, Direction = 270, Opacity = 0.28 };
            toastBox.MouseLeftButtonUp += (s, e) => HideToast();
            WC.Grid.SetRow(toastBox, 3); mainCol.Children.Add(toastBox);
            toastTimer.Tick += (s, e) => HideToast();

            Chrome(shell, 50);
            SizeChanged += (s, e) =>
            {
                bool was = e.PreviousSize.Width > 0 && e.PreviousSize.Width < NarrowAt, now = e.NewSize.Width < NarrowAt;
                if (was != now) narrowUser = null;
                ApplySidebar();
            };
            ApplySidebar();
            MarkArrows();
        }

        void AddNav(WC.Panel to, string id, string text, string icon, string color)
        {
            var b = new NavItem(id, text, icon, color);
            b.Click += (s, e) => SelectSection(id);
            nav[id] = b;
            to.Children.Add(b);
        }

        void NavCaption(WC.Panel to, string text)
        {
            var t = U.M(U.Text(text, 11.5, "B.Text2", true, false), 8, 14, 8, 4);
            to.Children.Add(t); wideOnly.Add(t);
        }

        // ---------------------------------------------------------------- narrow / wide sidebar
        void SetSidebarCollapsed(bool collapsed, bool save)
        {
            narrowUser = collapsed;
            if (save && ActualWidth >= NarrowAt) { Settings.SidebarCollapsed = collapsed; Settings.Save(); }
            ApplySidebar();
        }

        void ApplySidebar()
        {
            double w = ActualWidth > 0 ? ActualWidth : Width;
            bool n = narrowUser ?? (Settings.SidebarCollapsed || w < NarrowAt);
            if (n && find.Text.Length > 0) find.Text = "";
            narrow = n;
            sideCol.MinWidth = n ? SideNarrow : SideMin; sideCol.MaxWidth = n ? SideNarrow : SideMax;
            sideCol.Width = new W.GridLength(n ? SideNarrow : Math.Max(SideMin, Math.Min(SideMax, Settings.SideWidth)));
            brand.Visibility = n ? W.Visibility.Collapsed : W.Visibility.Visible;
            foreach (var e in wideOnly) e.Visibility = n ? W.Visibility.Collapsed : W.Visibility.Visible;
            btnFind.Visibility = n ? W.Visibility.Visible : W.Visibility.Collapsed;
            btnSide.ToolTip = (n ? L.T("Развернуть панель") : L.T("Свернуть панель")) + " (Ctrl+B)";
            System.Windows.Automation.AutomationProperties.SetName(btnSide, n ? L.T("Развернуть панель") : L.T("Свернуть панель"));
            ((WC.DockPanel)btnSide.Parent).Margin = new W.Thickness(n ? 0 : 14, 0, n ? 0 : 8, 0);
            WC.DockPanel.SetDock(btnSide, WC.Dock.Right);
            btnSide.HorizontalAlignment = W.HorizontalAlignment.Center; btnSide.VerticalAlignment = W.VerticalAlignment.Center;
            if (n) btnSide.Margin = new W.Thickness(0, 0, 15, 0); else btnSide.Margin = new W.Thickness(0);
            foreach (var b in AllNav()) b.IconOnly = n;
        }

        IEnumerable<NavItem> AllNav() { return nav.Values.Concat(navDisks.Children.Cast<NavItem>()); }

        // ---------------------------------------------------------------- disks in the sidebar
        public static string DiskIcon(DiskInfo d) { return d.Kind == DiskKind.SSD ? "ssd" : d.Kind == DiskKind.Removable ? "usb" : d.Kind == DiskKind.HDD ? "hdd" : "grid"; }
        public static string DiskTile(DiskInfo d) { return d.Kind == DiskKind.SSD ? U.Indigo : d.Kind == DiskKind.Removable ? U.Orange : d.Kind == DiskKind.HDD ? U.Teal : U.Gray; }
        static string DiskName(DiskInfo d) { return d.Model.Length > 0 ? d.Model : L.F("Диск {0}", d.Number); }

        static string DiskSub(DiskInfo d)
        {
            var p = new List<string>();
            if (d.Letters.Length > 0) p.Add(d.Letters);
            p.Add(DiskService.FormatSize(d.Size));
            if (d.TempC.HasValue) p.Add(d.TempC + " °C");
            return string.Join("  ·  ", p.ToArray());
        }

        void BuildNavDisks()
        {
            navDisks.Children.Clear();
            foreach (var d in disks.Where(x => IsShown(x)))
            {
                var dd = d;
                var b = new NavItem("disk:" + d.Signature, DiskName(d), DiskIcon(d), DiskTile(d), DiskSub(d)) { DataContext = d };
                b.Click += (s, e) => ShowDisk(dd);
                U.Menu(b, m => FillDiskMenu(m, dd));
                MarkDisk(b, d);
                b.IconOnly = narrow;
                navDisks.Children.Add(b);
            }
            MarkNav();
        }

        void MarkDisk(NavItem b, DiskInfo d)
        {
            string issue = DiskIssues.Badge(d);
            bool hot = d.TempC.HasValue && d.TempC.Value >= d.TempBad;
            b.SetDot(d.Health == HealthState.Bad || hot ? "B.Bad" : d.Health == HealthState.Warning || issue != null ? "B.Warn" : null);
            b.Sub = DiskSub(d);
            b.Tip = DiskName(d) + "\n" + DiskService.HealthName(d.Health) + (d.HealthPercent.HasValue ? " " + d.HealthPercent + " %" : "") + (d.TempC.HasValue ? "  ·  " + d.TempC + " °C" : "") + (issue != null ? "\n" + issue : "");
        }

        /// <summary>Everything that can be done with a disk — the same in the sidebar, the disk list and the "more" button of the page.</summary>
        void FillDiskMenu(WC.ItemCollection m, DiskInfo d)
        {
            m.Add(U.Item(L.T("Открыть"), () => ShowDisk(d), true));
            m.Add(U.Item(L.T("Здоровье"), () => { ShowDisk(d); SelectTab(1); }));
            m.Add(U.Item(L.T("Тест скорости"), () => { ShowDisk(d); SelectTab(2); }));
            foreach (var p in d.Partitions.Where(x => x.Letter != '\0').Take(4)) { char c = p.Letter; m.Add(U.Item(L.F("Открыть {0}: в Проводнике", c), () => OpenVolume(c))); }
            m.Add(new WC.Separator());
            m.Add(U.Item(L.T("Копировать модель"), () => CopyText(d.Model)));
            if (d.Serial.Length > 0) m.Add(U.Item(L.T("Копировать серийный номер"), () => CopyText(d.Serial)));
            if (CanEject(d)) { m.Add(new WC.Separator()); m.Add(U.Item(L.T("Безопасно извлечь"), () => EjectDisk(d), false, !busy)); }
            if (!d.IsProtected) { m.Add(new WC.Separator()); m.Add(U.Item(L.T("Очистка диска…"), () => { ShowDisk(d); SelectTab(3); }, false, true, true)); }
        }

        static bool CanEject(DiskInfo d) { return d.Kind == DiskKind.Removable && !d.IsProtected; }

        void CopyText(string s)
        {
            try { W.Clipboard.SetText(s ?? ""); Toast(L.T("Скопировано")); }
            catch (Exception ex) { Toast(ex.Message); }
        }

        // ---------------------------------------------------------------- short messages
        readonly UiTimer toastTimer = new UiTimer { Interval = 3500 };
        public void Toast(string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            toastText.Text = text;
            toastBox.Visibility = W.Visibility.Visible;
            toastBox.BeginAnimation(OpacityProperty, new WM.Animation.DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(140)));
            toastTimer.Stop(); toastTimer.Interval = Math.Max(3000, 1500 + text.Length * 55); toastTimer.Start();
        }
        void HideToast() { toastTimer.Stop(); toastBox.Visibility = W.Visibility.Collapsed; }

        /// <summary>True while a test or an operation runs: the page must stay, the reason is shown.</summary>
        bool Locked()
        {
            if (!busy) return false;
            Toast(L.T("Сначала остановите проверку или дождитесь конца операции — её ход виден на этой странице."));
            return true;
        }

        // ---------------------------------------------------------------- history
        readonly List<string> hist = new List<string>();
        int histPos = -1;
        bool histGo;

        string Route()
        {
            if (section == "disk") return "disk:" + (sel != null ? sel.Signature : "") + "\n" + tab;
            return section == "accessories" ? accTab : section;
        }

        void PushHistory()
        {
            if (histGo) { MarkArrows(); return; }
            string r = Route();
            if (histPos >= 0 && hist[histPos] == r) return;
            // tabs of the same disk are one step: Back returns to the previous page
            if (histPos >= 0 && r.StartsWith("disk:") && hist[histPos].Split('\n')[0] == r.Split('\n')[0]) { hist[histPos] = r; return; }
            if (histPos < hist.Count - 1) hist.RemoveRange(histPos + 1, hist.Count - histPos - 1);
            hist.Add(r); histPos = hist.Count - 1;
            if (hist.Count > 60) { hist.RemoveAt(0); histPos--; }
            MarkArrows();
        }

        void MarkArrows() { btnBack.IsEnabled = histPos > 0; btnFwd.IsEnabled = histPos < hist.Count - 1; }

        void GoHistory(int step)
        {
            if (Locked()) return;
            int i = histPos + step;
            while (i >= 0 && i < hist.Count && !Reachable(hist[i])) i += step;      // the disk may be gone
            if (i < 0 || i >= hist.Count) return;
            histPos = i; histGo = true;
            try { OpenRoute(hist[i]); } finally { histGo = false; MarkArrows(); }
        }

        bool Reachable(string r) { return !r.StartsWith("disk:") || disks.Any(d => "disk:" + d.Signature == r.Split('\n')[0]); }

        void OpenRoute(string r)
        {
            if (!r.StartsWith("disk:")) { SelectSection(r); return; }
            var p = r.Split('\n');
            var d = disks.FirstOrDefault(x => "disk:" + x.Signature == p[0]);
            if (d == null) return;
            int t; tab = p.Length > 1 && int.TryParse(p[1], out t) ? t : 0;
            ShowDisk(d);
        }

        // ---------------------------------------------------------------- hot keys
        bool TestPage(string id) { return section == "accessories" && accTab == id; }

        protected override void OnPreviewKeyDown(WI.KeyEventArgs e)
        {
            base.OnPreviewKeyDown(e);
            if (e.Handled || TestPage("keyboard") && !find.IsKeyboardFocused) return;      // every key belongs to the keyboard check
            var k = e.Key == WI.Key.System ? e.SystemKey : e.Key;
            var mod = WI.Keyboard.Modifiers;
            bool done = true;
            if (mod == WI.ModifierKeys.None && k == WI.Key.F5) { if (!Locked()) RefreshAll(); }
            else if (mod == WI.ModifierKeys.Control && k == WI.Key.F) FocusSearch();
            else if (mod == WI.ModifierKeys.Control && k == WI.Key.B) SetSidebarCollapsed(!narrow, true);
            else if (mod == WI.ModifierKeys.Control && k == WI.Key.OemComma) SelectSection("settings");
            else if (mod == WI.ModifierKeys.Alt && k == WI.Key.Left) GoHistory(-1);
            else if (mod == WI.ModifierKeys.Alt && k == WI.Key.Right) GoHistory(1);
            else if (mod == WI.ModifierKeys.Control && section == "disk" && k >= WI.Key.D1 && k <= WI.Key.D4) SelectTab(k - WI.Key.D1);
            else done = false;
            if (done) e.Handled = true;
        }

        protected override void OnPreviewMouseDown(WI.MouseButtonEventArgs e)
        {
            base.OnPreviewMouseDown(e);
            if (TestPage("mouse")) return;
            if (e.ChangedButton == WI.MouseButton.XButton1) { GoHistory(-1); e.Handled = true; }
            else if (e.ChangedButton == WI.MouseButton.XButton2) { GoHistory(1); e.Handled = true; }
        }

        /// <summary>F5: the disk list and the data of the open page.</summary>
        void RefreshAll()
        {
            if (section == "updates") { LoadReleases(true); return; }
            RefreshDisks();
        }

        // ---------------------------------------------------------------- search
        class Found { public string Title, Path, Icon, Color, Anchor; public Action Go; public string Words; }

        void FocusSearch()
        {
            if (narrow) SetSidebarCollapsed(false, false);
            find.Focus(); find.SelectAll();
        }

        void FindKeys(object s, WI.KeyEventArgs e)
        {
            if (e.Key == WI.Key.Escape) { find.Text = ""; WI.Keyboard.ClearFocus(); Focus(); e.Handled = true; }
            else if (e.Key == WI.Key.Enter)
            {
                var b = foundBox.Children.OfType<NavItem>().FirstOrDefault();
                if (b != null) b.RaiseEvent(new W.RoutedEventArgs(WC.Primitives.ButtonBase.ClickEvent));
                e.Handled = true;
            }
            else if (e.Key == WI.Key.Down) { var b = foundBox.Children.OfType<NavItem>().FirstOrDefault(); if (b != null) { b.Focus(); e.Handled = true; } }
        }

        List<Found> SearchIndex()
        {
            var l = new List<Found>();
            foreach (var d in disks.Where(x => IsShown(x)))
            {
                var dd = d;
                l.Add(new Found { Title = DiskName(d), Path = L.T("Диски"), Icon = DiskIcon(d), Color = DiskTile(d), Words = d.Serial + " " + d.Letters + " " + string.Join(" ", d.Partitions.Select(p => p.Label).ToArray()) + " " + d.KindName, Go = () => ShowDisk(dd) });
            }
            foreach (var b in nav.Values.Where(x => x.Id != "patreon")) { string id = b.Id; l.Add(new Found { Title = b.Label, Path = "", Icon = NavIcon(id), Color = NavColor(id), Go = () => SelectSection(id) }); }
            Action<string, string, string> add = (id, text, words) => l.Add(new Found { Title = text, Path = nav[id].Label, Icon = NavIcon(id), Color = NavColor(id), Words = words, Anchor = text, Go = () => SelectSection(id) });
            var first = sel ?? disks.FirstOrDefault(x => IsShown(x));
            if (first != null)
                for (int i = 1; i < TabNames.Length; i++)
                {
                    int t = i;
                    l.Add(new Found { Title = new[] { "", L.T("Здоровье и SMART"), L.T("Тест скорости диска"), L.T("Очистка и форматирование") }[i], Path = DiskName(first), Icon = DiskIcon(first), Color = DiskTile(first), Go = () => { ShowDisk(first); SelectTab(t); } });
                }
            add("cpu", L.T("Стресс-тест процессора"), "burn");
            add("gpu", L.T("Стресс-тест видеокарты"), "burn");
            add("ram", L.T("Быстрая проверка в Windows"), "memtest");
            add("ram", L.T("Полная проверка при перезагрузке"), "mdsched");
            add("home", L.T("Мои датчики"), "");
            add("cooling", L.T("Вентиляторы"), "fan");
            if (nav.ContainsKey("battery")) add("battery", L.T("Проверка разрядом"), "");
            add("settings", L.T("Тема"), "dark light"); add("settings", L.T("Цвет акцента"), "accent"); add("settings", L.T("Язык / Language"), "русский english srpski");
            add("settings", L.T("Показывать виртуальные диски (VHD, Storage Spaces)"), ""); add("settings", L.T("Обновлять список при подключении и отключении устройств"), "");
            add("settings", L.T("Размер тестового файла"), ""); add("settings", L.T("Длительность тестов 4K"), "");
            add("settings", L.T("Файловая система"), "ntfs exfat fat32"); add("settings", L.T("Стиль разделов"), "gpt mbr"); add("settings", L.T("Быстрое форматирование"), "");
            add("settings", L.T("Показывать график и обновлять температуру выбранного диска"), ""); add("settings", L.T("Использовать драйвер PawnIO"), "pawnio");
            add("background", L.T("Запускать вместе с Windows"), "autostart"); add("background", L.T("При закрытии сворачивать в трей"), "tray");
            add("background", L.T("Уведомлять о перегреве дисков"), ""); add("background", L.T("Порог для SSD / NVMe"), ""); add("background", L.T("Порог для HDD"), "");
            add("background", L.T("Проверять температуру"), "");
            add("updates", L.T("Проверять обновления при запуске"), ""); add("updates", L.T("История версий"), "changelog");
            add("about", L.T("Отправлять анонимную статистику и отчёты о сбоях"), "privacy"); add("about", L.T("Открыть папку данных"), ""); add("about", L.T("Открыть папку программы"), "");
            add("about", L.T("Перезапустить программу"), ""); add("about", L.T("Исходный код на GitHub"), "");
            return l;
        }

        static string NavIcon(string id)
        {
            switch (id)
            {
                case "all": return "hdd"; case "cpu": return "chip"; case "cooling": return "fan"; case "background": return "bell"; case "updates": return "download"; case "about": return "info";
                default: return id;
            }
        }
        static string NavColor(string id)
        {
            switch (id)
            {
                case "home": case "cooling": case "about": return U.Blue;
                case "cpu": return U.Indigo; case "gpu": return U.Purple; case "ram": return U.Teal;
                case "battery": case "updates": return U.Green; case "light": return U.Orange; case "background": return U.Red;
                case "all": case "gamepad": return U.Dark;
                default: return U.Gray;
            }
        }

        void ShowFound()
        {
            string q = find.Text.Trim();
            foundBox.Children.Clear();
            navBox.Visibility = q.Length == 0 ? W.Visibility.Visible : W.Visibility.Collapsed;
            foundBox.Visibility = q.Length == 0 ? W.Visibility.Collapsed : W.Visibility.Visible;
            if (q.Length == 0) return;
            var words = q.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            var ci = CultureInfo.CurrentCulture.CompareInfo;
            Func<string, string, int> at = (hay, w) => ci.IndexOf(hay ?? "", w, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace);
            var res = SearchIndex().Where(f => words.All(w => at(f.Title, w) >= 0 || at(f.Words, w) >= 0 || at(f.Path, w) >= 0))
                .OrderBy(f => at(f.Title, words[0]) == 0 ? 0 : at(f.Title, words[0]) > 0 ? 1 : 2).Take(14).ToList();
            foreach (var f in res)
            {
                var ff = f;
                var b = new NavItem("found", f.Title, f.Icon, f.Color, f.Path.Length > 0 ? f.Path : null) { ToolTip = f.Title };
                b.Click += (s, e) =>
                {
                    if (Locked()) return;
                    ff.Go();
                    if (ff.Anchor != null) Dispatcher.BeginInvoke(new Action(() => ShowRow(ff.Anchor)), System.Windows.Threading.DispatcherPriority.ContextIdle);
                };
                b.PreviewKeyDown += (s, e) => { if (e.Key == WI.Key.Escape) { find.Text = ""; find.Focus(); e.Handled = true; } };
                foundBox.Children.Add(b);
            }
            if (res.Count == 0)
            {
                foundBox.Children.Add(U.M(U.Text(L.T("Ничего не найдено"), 14, "B.Text", true), 8, 14, 8, 3));
                foundBox.Children.Add(U.M(U.Text(L.T("Попробуйте название раздела, модель или букву диска, название настройки."), 12, "B.Text2"), 8, 0, 8, 0));
            }
        }

        /// <summary>Scrolls the page to the row with this text and blinks it.</summary>
        void ShowRow(string text)
        {
            var el = FindText(page, text);
            if (el == null) return;
            var row = el;
            for (W.DependencyObject x = el; x != null && x != page; x = WM.VisualTreeHelper.GetParent(x))
            { if (x is Row || x is Toggle) { row = (Control)x; break; } }
            row.BringIntoView();
            var a = new WM.Animation.DoubleAnimation(1, 0.25, TimeSpan.FromMilliseconds(240)) { AutoReverse = true, RepeatBehavior = new WM.Animation.RepeatBehavior(2), FillBehavior = WM.Animation.FillBehavior.Stop };
            row.BeginAnimation(OpacityProperty, a);
        }

        static Control FindText(W.DependencyObject root, string text)
        {
            var t = root as WC.TextBlock;
            if (t != null && t.Text == text) return t;
            int n = WM.VisualTreeHelper.GetChildrenCount(root);
            for (int i = 0; i < n; i++) { var r = FindText(WM.VisualTreeHelper.GetChild(root, i), text); if (r != null) return r; }
            return null;
        }

        // ---------------------------------------------------------------- header
        void Header(string title, string sub, Control under = null)
        {
            hTitle.Text = title; hTitle.ToolTip = title;
            SetSub(sub);
            subHost.Child = under;
            subHost.Visibility = under == null ? W.Visibility.Collapsed : W.Visibility.Visible;
        }
        void SetSub(string sub)
        {
            hSub.Text = sub ?? ""; hSub.ToolTip = string.IsNullOrEmpty(sub) ? null : sub;
            hSub.Visibility = string.IsNullOrEmpty(sub) ? W.Visibility.Collapsed : W.Visibility.Visible;
        }

        void MarkNav()
        {
            string cur = section == "disk" ? "disk:" + (sel != null ? sel.Signature : "") : section == "accessories" ? accTab : Array.IndexOf(SectionIds, section) >= 0 ? "all" : section;
            foreach (var b in AllNav())
            {
                bool now = b.Id == cur, fresh = now && !b.Selected;
                b.Selected = now;
                if (fresh) { var it = b; Dispatcher.BeginInvoke(new Action(() => it.BringIntoView()), System.Windows.Threading.DispatcherPriority.Loaded); }      // the panel may be scrolled
            }
        }

        // ---------------------------------------------------------------- window size
        void RestoreSize()
        {
            if (Demo.On) return;
            var wa = W.SystemParameters.WorkArea;
            Width = Math.Min(Math.Max(MinWidth, Settings.WinW), wa.Width); Height = Math.Min(Math.Max(MinHeight, Settings.WinH), wa.Height);
            if (Settings.WinMax) WindowState = W.WindowState.Maximized;
        }

        void SaveSize()
        {
            if (Demo.On || !IsLoaded) return;
            var r = RestoreBounds;
            if (r.IsEmpty || r.Width < 100) return;
            bool max = WindowState == W.WindowState.Maximized;
            if (Settings.WinW == (int)r.Width && Settings.WinH == (int)r.Height && Settings.WinMax == max) return;
            Settings.WinW = (int)r.Width; Settings.WinH = (int)r.Height; Settings.WinMax = max;
            Settings.Save();
        }
    }
}
