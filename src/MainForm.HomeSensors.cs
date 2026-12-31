using System;
using System.Collections.Generic;
using System.Linq;
using FoxideDisk.Ui;
using Color = FoxideDisk.Ui.Color;
using Rectangle = System.Drawing.Rectangle;
using RectangleF = System.Drawing.RectangleF;
using Point = System.Drawing.Point;
using PointF = System.Drawing.PointF;
using Size = System.Drawing.Size;
using Control = System.Windows.FrameworkElement;
using W = System.Windows;
using WC = System.Windows.Controls;

namespace FoxideDisk
{
    /// <summary>"My sensors" on Home: any numeric sensor from the component pages pinned as a live tile.</summary>
    public partial class MainForm
    {
        // page id → (page title, provider)
        List<KeyValuePair<string, KeyValuePair<string, Func<List<SensorRow>>>>> SensorPages()
        {
            var l = new List<KeyValuePair<string, KeyValuePair<string, Func<List<SensorRow>>>>>();
            Action<string, string, Func<List<SensorRow>>> add = (id, t, f) => l.Add(new KeyValuePair<string, KeyValuePair<string, Func<List<SensorRow>>>>(id, new KeyValuePair<string, Func<List<SensorRow>>>(t, f)));
            add("cpu", L.T("Процессор"), CpuSensorRows);
            add("gpu", L.T("Видеокарта"), GpuSensorRows);
            add("ram", L.T("Оперативная память"), RamSensorRows);
            add("cooling", L.T("Охлаждение"), CoolingSensorRows);
            if (BatteryService.HasBattery) add("battery", L.T("Аккумулятор"), BatterySensorRows);
            return l;
        }

        static string SensorKey(string page, SensorRow r) { return page + "|" + (r.Id ?? r.Group + "|" + r.Name); }

        static List<string> HomeSensorKeys()
        {
            return (Settings.HomeSensors ?? "").Split(new[] { ";;" }, StringSplitOptions.RemoveEmptyEntries).ToList();
        }

        static void SaveHomeSensorKeys(IEnumerable<string> keys)
        {
            Settings.HomeSensors = string.Join(";;", keys.Distinct().ToArray());
            Settings.Save();
        }

        static string FormatSensor(SensorRow r)
        {
            if (!r.Value.HasValue) return r.Text ?? "—";
            return r.Value.Value.ToString(r.Format) + (string.IsNullOrEmpty(r.Unit) ? "" : " " + r.Unit);
        }

        /// <summary>The "My sensors" card on Home.</summary>
        Control HomeSensorsCard()
        {
            var card = Card(L.T("Мои датчики"));
            var grid = new TileGrid { MinTile = 200, TileH = 96 };
            var empty = new TextBlock(L.T("Пока ничего не добавлено. Нажмите «Добавить датчики» и отметьте, какие значения показывать здесь."), TStyle.Muted);
            var addBtn = new FlatButton(L.T("Добавить датчики"), BtnKind.Secondary, "");
            addBtn.Click += (s, e) => { if (ShowSensorPicker()) Rebuild("home"); };
            card.Controls.Add(grid);
            card.Controls.Add(empty);
            card.HeadRight = addBtn;

            var keys = HomeSensorKeys();
            empty.Visible = keys.Count == 0;
            grid.Visible = keys.Count > 0;
            var tiles = new Dictionary<string, StatTile>();
            foreach (var k in keys)
            {
                var parts = k.Split('|');
                if (parts.Length < 2) continue;
                var t = new StatTile("…", "—", null) { Opens = true };
                string own = k;
                U.Menu(t, m =>
                {
                    m.Add(U.Item(L.T("Открыть"), () => SelectSection(parts[0]), true));
                    m.Add(U.Item(L.T("Копировать"), () => CopyText(t.Title + ": " + t.Value)));
                    m.Add(U.Item(L.T("Убрать с «Главной»"), () => { SaveHomeSensorKeys(HomeSensorKeys().Where(x => x != own)); Rebuild("home"); }));
                });
                string page = parts[0];
                t.Click += (s, e) => { Telemetry.Count("home.sensor"); SelectSection(page); };
                tiles[k] = t;
                grid.Controls.Add(t);
            }
            if (tiles.Count == 0) return card;

            Action refresh = () =>
            {
                var pagesNeeded = new HashSet<string>(tiles.Keys.Select(k => k.Split('|')[0]));
                foreach (var p in SensorPages().Where(x => pagesNeeded.Contains(x.Key)))
                {
                    List<SensorRow> rows;
                    try { rows = p.Value.Value() ?? new List<SensorRow>(); } catch { rows = new List<SensorRow>(); }
                    foreach (var r in rows)
                    {
                        StatTile t;
                        if (!tiles.TryGetValue(SensorKey(p.Key, r), out t)) continue;
                        if (t.Title != r.Name) { t.Title = r.Name; }
                        t.Set(FormatSensor(r), r.Group);
                        double? v = r.Value;
                        if (r.Unit == "°C") t.ValueColor = TempColor(v, 75, 88);
                        else t.ValueColor = null;
                    }
                }
            };
            var timer = new UiTimer { Interval = 2000 };
            timer.Tick += (s, e) => { if (section == "home" && Visible) refresh(); };
            timer.Start();
            card.Disposed += (s, e) => timer.Dispose();
            StartHwPoller();
            refresh();
            return card;
        }

        /// <summary>Dialog with every available sensor grouped by page; toggles pin / unpin. True when something changed.</summary>
        string pickerShot;
        public void ShotPicker(string path) { pickerShot = path; try { ShowSensorPicker(); } finally { pickerShot = null; } }

        bool ShowSensorPicker()
        {
            var selected = new HashSet<string>(HomeSensorKeys());
            var before = new HashSet<string>(selected);
            {
                var f = new FluentWindow { Title = L.T("Мои датчики"), Width = 620, Height = Math.Min(720, W.SystemParameters.WorkArea.Height - 80), MinWidth = 480, MinHeight = 360, ShowInTaskbar = false };
                if (IsVisible) { f.Owner = this; f.WindowStartupLocation = W.WindowStartupLocation.CenterOwner; }
                var root = new WC.Grid();
                root.RowDefinitions.Add(new WC.RowDefinition { Height = W.GridLength.Auto });
                root.RowDefinitions.Add(new WC.RowDefinition { Height = new W.GridLength(1, W.GridUnitType.Star) });
                root.RowDefinitions.Add(new WC.RowDefinition { Height = W.GridLength.Auto });
                var head = new WC.StackPanel { Margin = new W.Thickness(24, 16, 150, 10) };
                head.Children.Add(U.Text(L.T("Мои датчики"), 20, "B.Text", true));
                head.Children.Add(U.M(U.Text(L.T("Отметьте датчики, которые нужно показывать на «Главной». Значения обновляются каждые 2 секунды."), 12, "B.Text2"), 0, 2, 0, 0));
                root.Children.Add(head);
                var list = new Stack { Pad = 0, Gap = 22, Margin = new W.Thickness(24, 6, 24, 20) };
                var scroll = new WC.ScrollViewer { Content = list, VerticalScrollBarVisibility = WC.ScrollBarVisibility.Auto };
                WC.Grid.SetRow(scroll, 1); root.Children.Add(scroll);
                var bottom = new Stack { Pad = 0, Margin = new W.Thickness(20, 14, 20, 16) };
                WC.Grid.SetRow(bottom, 2); root.Children.Add(bottom);
                f.Chrome(root, 50);
                bool done = false;
                var ok = new FlatButton(L.T("Готово"), BtnKind.Primary);
                ok.Click += (s, e) => { done = true; f.Close(); };
                var none = new FlatButton(L.T("Убрать все"), BtnKind.Secondary);
                bottom.Controls.Add(new Row { MinHeight = 34 }.Add(none, 160).Add(new Panel(), -1).Add(ok, 140));

                var toggles = new List<Toggle>();
                int count = 0;
                foreach (var p in SensorPages())
                {
                    List<SensorRow> rows;
                    try { rows = p.Value.Value() ?? new List<SensorRow>(); } catch { rows = new List<SensorRow>(); }
                    rows = rows.Where(r => r.Value.HasValue).ToList();
                    if (rows.Count == 0) continue;
                    Stack box = null;
                    string grp = null;
                    foreach (var r in rows)
                    {
                        if (r.Group != grp || box == null) { grp = r.Group; box = Group(p.Value.Key + (string.IsNullOrEmpty(grp) ? "" : "  ·  " + grp)); list.Controls.Add(box); }
                        string key = SensorKey(p.Key, r);
                        var tg = new Toggle(r.Name, selected.Contains(key)) { Note = FormatSensor(r) };
                        tg.CheckedChanged += (s, e) => { if (tg.Checked) selected.Add(key); else selected.Remove(key); };
                        toggles.Add(tg);
                        box.Controls.Add(tg);
                        count++;
                    }
                }
                if (count == 0) list.Controls.Add(new TextBlock(L.T("Датчики ещё не опрошены — подождите пару секунд и откройте окно снова."), TStyle.Muted));
                none.Click += (s, e) => { foreach (var t in toggles) t.Checked = false; selected.Clear(); };

                if (pickerShot != null)
                {   // diagnostics (--shot picker): render the dialog to a PNG instead of showing it modally
                    f.WindowStartupLocation = W.WindowStartupLocation.Manual; f.Owner = null; f.Left = -20000; f.Top = -20000; f.ShowActivated = false;
                    f.Show();
                    Demo.Save((W.FrameworkElement)f.Content, f.Width, f.Height, Demo.On ? 1.5 : 1, pickerShot);
                    f.Close();
                    return false;
                }
                f.ShowDialog();
                if (!done) return false;
            }
            // keep the user's order: old keys first, new ones appended
            var keys = HomeSensorKeys().Where(selected.Contains).ToList();
            keys.AddRange(selected.Where(k => !keys.Contains(k)));
            SaveHomeSensorKeys(keys);
            Telemetry.Count("action.home_sensors");
            return !before.SetEquals(selected);
        }
    }
}
