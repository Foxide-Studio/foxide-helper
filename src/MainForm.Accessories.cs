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

namespace FoxideDisk
{
    /// <summary>"Accessories" section: gamepad, keyboard and mouse checks plus the battery (moved here in 1.3).</summary>
    public partial class MainForm
    {
        string accTab = "gamepad";
        Row accRow;
        readonly Dictionary<string, FlatButton> accTabs = new Dictionary<string, FlatButton>();

        static readonly string[] AccIds = { "gamepad", "keyboard", "mouse", "battery" };

        Row BuildAccRow()
        {
            accRow = new Row { Gap = 4, MinHeight = 44 };
            string[] names = { L.T("Геймпад"), L.T("Клавиатура"), L.T("Мышь"), L.T("Аккумулятор") };
            string[] glyphs = { "\uE7FC", "\uE765", "\uE962", "\uEBA7" };
            for (int i = 0; i < AccIds.Length; i++)
            {
                if (AccIds[i] == "battery" && !BatteryService.HasBattery) continue;
                var b = new FlatButton(names[i], BtnKind.Tab, glyphs[i]) { Height = Theme.Dp(44) };
                string id = AccIds[i];
                b.Click += (s, e) => SelectAccTab(id);
                accTabs[id] = b;
                accRow.Add(b, (int)Math.Ceiling(b.PreferredWidth() / Theme.Scale));
            }
            accRow.Add(new Panel(), -1);
            accRow.Visible = false;
            return accRow;
        }

        void SelectAccTab(string id)
        {
            if (busy || id == accTab && section == "accessories") return;
            if (started) Telemetry.Count("tab.acc_" + id);
            accTab = id;
            using (Freeze()) BuildAccessories();
        }

        void BuildAccessories()
        {
            if (accTab == "battery" && !BatteryService.HasBattery) accTab = "gamepad";
            foreach (var kv in accTabs) kv.Value.Selected = kv.Key == accTab;
            switch (accTab)
            {
                case "keyboard": hSub.Text = L.T("Проверка каждой клавиши, дребезга и одновременных нажатий"); break;
                case "mouse": hSub.Text = L.T("Кнопки, колесо, ложные двойные клики и частота опроса"); break;
                case "battery": hSub.Text = L.T("Здоровье, износ и проверка разрядом"); break;
                default: hSub.Text = L.T("Кнопки, стики, курки и вибрация игрового контроллера"); break;
            }
            UpdateHeaderHeight();
            switch (accTab)
            {
                case "keyboard": BuildKeyboardTest(); break;
                case "mouse": BuildMouseTest(); break;
                case "battery": BuildBattery(); break;
                default: BuildGamepadTest(); break;
            }
        }

        bool AccShown(string tab) { return section == "accessories" && accTab == tab && !IsDisposed; }

        // ---------------------------------------------------------------- gamepad
        void BuildGamepadTest()
        {
            BeginPage();
            var card = Card(L.T("Проверка геймпада"), L.T("Нажмите каждую кнопку и курок до упора, покрутите стики по кругу. Нажатое светится, проверенное — зелёное."));
            var pick = new ThemedCombo();
            var pickRow = new Row { MinHeight = 34 }.Add(new TextBlock(L.T("Контроллер"), TStyle.Body) { Single = true }, 130).Add(pick, -1);
            var none = new Banner(BannerKind.Info, L.T("Геймпад не найден"),
                L.T("Подключите контроллер кабелем или по Bluetooth. Контроллеры Xbox и совместимые (XInput) показываются со схемой и вибрацией, остальные — осями и кнопками."));
            var view = new GamepadView();
            var grid = new TileGrid { MinTile = 170, TileH = 92 };
            var tDone = new StatTile(L.T("Проверено"), "—");
            var tL = new StatTile(L.T("Левый стик в покое"), "—", L.T("не трогайте стик"));
            var tR = new StatTile(L.T("Правый стик в покое"), "—", L.T("не трогайте стик"));
            var tBat = new StatTile(L.T("Питание"), "—");
            grid.Controls.Add(tDone); grid.Controls.Add(tL); grid.Controls.Add(tR); grid.Controls.Add(tBat);
            var vibL = new FlatButton(L.T("Левый мотор"), BtnKind.Secondary, "\uE877");
            var vibR = new FlatButton(L.T("Правый мотор"), BtnKind.Secondary, "\uE877");
            var reset = new FlatButton(L.T("Сбросить"), BtnKind.Ghost, "\uE72C");
            var btnRow = new Row { MinHeight = 38 }.Add(vibL, 170).Add(vibR, 170).Add(new Panel(), -1).Add(reset, 140);
            card.Controls.Add(pickRow); card.Controls.Add(none); card.Controls.Add(view); card.Controls.Add(grid); card.Controls.Add(btnRow);
            var hint = new TextBlock(L.T("Стик, который в покое показывает больше 10 %, скорее всего изношен (дрейф): персонаж или камера будут двигаться сами. Небольшое смещение до 5 % — норма."), TStyle.Small);
            card.Controls.Add(hint);
            page.Controls.Add(card);

            List<PadState> pads = new List<PadState>();
            string sig = null, current = null;
            DateTime vibUntil = DateTime.MinValue;
            int vibSlot = -1;
            Func<PadState, string> key = p => (p.XInput ? "x" : "j") + p.Index;
            pick.SelectedIndexChanged += (s, e) =>
            {
                int i = pick.SelectedIndex;
                string k = i >= 0 && i < pads.Count ? key(pads[i]) : null;
                if (k != current) { current = k; view.Reset(); }
            };
            reset.Click += (s, e) => view.Reset();
            Action<bool, float, float> vib = (on, l, r) =>
            {
                var p = view.Pad;
                if (p == null || !p.XInput) return;
                Gamepads.Vibrate(p.Index, l, r);
                vibSlot = p.Index;
                vibUntil = on ? DateTime.UtcNow.AddSeconds(1) : DateTime.MinValue;
            };
            vibL.Click += (s, e) => { Telemetry.Count("action.gamepad_vibrate"); vib(true, 1, 0); };
            vibR.Click += (s, e) => { Telemetry.Count("action.gamepad_vibrate"); vib(true, 0, 1); };

            Func<float, float, string> rest = (x, y) => ((float)Math.Sqrt(x * x + y * y) * 100).ToString("0") + " %";
            Func<float, float, Func<Color>> restColor = (x, y) =>
            {
                float m = (float)Math.Sqrt(x * x + y * y);
                return () => m > 0.3f ? Theme.P.Text : m > 0.1f ? Theme.P.Warning : Theme.P.Success;
            };
            Action tick = () =>
            {
                if (!AccShown("gamepad")) return;
                List<PadState> now;
                try { now = Demo.On ? new List<PadState> { Gamepads.DemoPad() } : Gamepads.Poll(); } catch (Exception) { now = new List<PadState>(); }
                string ns = string.Join("|", now.Select(p => key(p) + p.Name).ToArray());
                if (ns != sig)
                {
                    sig = ns; pads = now;
                    pick.Items.Clear();
                    foreach (var p in pads) pick.Items.Add(p.Name);
                    int idx = Math.Max(0, pads.FindIndex(p => key(p) == current));
                    if (pads.Count > 0) pick.SelectedIndex = idx; else current = null;
                    bool any = pads.Count > 0;
                    none.Visible = !any; view.Visible = grid.Visible = btnRow.Visible = hint.Visible = any; pickRow.Visible = pads.Count > 1;
                    page.PerformLayout();
                }
                else pads = now;
                var cur = pads.FirstOrDefault(p => key(p) == current);
                view.Feed(cur);
                if (cur == null) return;
                if (vibUntil != DateTime.MinValue && DateTime.UtcNow > vibUntil) { Gamepads.Vibrate(vibSlot, 0, 0); vibUntil = DateTime.MinValue; }
                vibL.Visible = vibR.Visible = cur.XInput;
                int total = view.TotalControls;
                tDone.Set(Math.Min(view.Tested.Count, total) + " / " + total, total > 0 && view.Tested.Count >= total ? L.T("всё работает") : L.T("кнопок и курков"));
                tDone.ValueColor = total > 0 && view.Tested.Count >= total ? (Func<Color>)(() => Theme.P.Success) : null;
                float lx = cur.XInput ? cur.LX : cur.Axes[0], ly = cur.XInput ? cur.LY : cur.Axes[1];
                tL.Set(rest(lx, ly), L.F("макс. отклонение {0:0} %", view.Max[0] * 100)); tL.ValueColor = restColor(lx, ly);
                bool right = cur.XInput || cur.AxisCount >= 4;
                tR.Visible = right;
                if (right)
                {
                    float rx = cur.XInput ? cur.RX : cur.Axes[2], ry = cur.XInput ? cur.RY : cur.Axes[3];
                    tR.Set(rest(rx, ry), L.F("макс. отклонение {0:0} %", view.Max[1] * 100)); tR.ValueColor = restColor(rx, ry);
                }
                string bat = Demo.On ? cur.Battery : Gamepads.BatteryOf(cur);
                tBat.Visible = bat != null;
                if (bat != null) tBat.Set(bat.Contains(":") ? bat.Substring(bat.IndexOf(':') + 1).Trim() : bat, cur.Name);
            };
            var timer = new UiTimer { Interval = 16 };
            int slow = 0;
            timer.Tick += (s, e) =>
            {
                // the battery and device list are cheap but not free: full refresh 60×/s only while a pad is present
                if (view.Pad == null && ++slow % 30 != 0) return;
                tick();
            };
            card.Disposed += (s, e) => { timer.Dispose(); if (vibSlot >= 0) Gamepads.Vibrate(vibSlot, 0, 0); };
            tick();
            timer.Start();
            EndPage();
        }

        // ---------------------------------------------------------------- keyboard
        void BuildKeyboardTest()
        {
            BeginPage();
            var card = Card(L.T("Проверка клавиатуры"), L.T("Нажмите по очереди все клавиши. Зажатая клавиша светится, проверенная становится зелёной, оранжевая — дребезг (лишнее срабатывание)."));
            var view = new KeyboardView();
            var grid = new TileGrid { MinTile = 170, TileH = 92 };
            var tDone = new StatTile(L.T("Проверено клавиш"), "0 / " + view.KeyCount);
            var tMax = new StatTile(L.T("Одновременно"), "0", L.T("зажмите несколько клавиш сразу"));
            var tBounce = new StatTile(L.T("Дребезг"), "0", L.F("повтор быстрее {0} мс", 30));
            var tPress = new StatTile(L.T("Нажатий"), "0");
            grid.Controls.Add(tDone); grid.Controls.Add(tMax); grid.Controls.Add(tBounce); grid.Controls.Add(tPress);
            var last = new TextBlock(L.T("Последняя клавиша: —"), TStyle.Body) { Single = true };
            var others = new TextBlock("", TStyle.Small) { Visible = false };
            var reset = new FlatButton(L.T("Сбросить"), BtnKind.Ghost, "\uE72C");
            card.Controls.Add(view);
            card.Controls.Add(last);
            card.Controls.Add(others);
            card.Controls.Add(grid);
            card.Controls.Add(new Row { MinHeight = 38 }.Add(new Panel(), -1).Add(reset, 140));
            card.Controls.Add(new TextBlock(L.T("Клавиши читаются, только пока окно программы активно, и работают как обычно (Win, Alt+Tab, Print Screen). Клавишу Fn и часть мультимедийных клавиш обрабатывает сама клавиатура — Windows их не видит. «Одновременно» показывает, сколько клавиш клавиатура передаёт сразу: у многих недорогих моделей некоторые сочетания из 3–4 клавиш не проходят."), TStyle.Small));
            page.Controls.Add(card);

            view.Changed += (s, e) =>
            {
                int done = view.Tested.Count(id => true);
                tDone.Set(Math.Min(done, view.KeyCount) + " / " + view.KeyCount, null);
                tMax.Set(view.MaxTogether.ToString(), view.Down.Count > 0 ? L.F("сейчас зажато: {0}", view.Down.Count) : L.T("зажмите несколько клавиш сразу"));
                tBounce.Set(view.Chatter.Count.ToString(), L.F("повтор быстрее {0} мс", 30));
                tBounce.ValueColor = view.Chatter.Count > 0 ? (Func<Color>)(() => Theme.P.Warning) : null;
                tPress.Set(view.Presses.ToString(), null);
                last.Text = L.T("Последняя клавиша:") + " " + (view.Last ?? "—");
                bool o = view.Others.Count > 0;
                if (o) others.Text = L.T("Другие клавиши:") + " " + string.Join(", ", view.Others.ToArray());
                if (others.Visible != o) { others.Visible = o; page.PerformLayout(); }
            };
            reset.Click += (s, e) => view.Reset();
            if (Demo.On)
            {
                foreach (var vk in new[] { 0x1B, 0x41, 0x53, 0x44, 0x57, 0x20, 0xA0, 0xA2, 0x0D, 0x31, 0x32, 0x33, 0x70, 0x71, 0x26, 0x28, 0x25, 0x27 })
                { view.OnKey(vk, 0, vk >= 0x25 && vk <= 0x28, true, 1000); view.OnKey(vk, 0, vk >= 0x25 && vk <= 0x28, false, 1100); }
                view.OnKey(0x45, 0, false, true, 2000); view.OnKey(0x45, 0, false, false, 2050); view.OnKey(0x45, 0, false, true, 2060);
                view.OnKey(0x57, 0, false, true, 3000);
            }
            KeyHook hook = null;
            try { hook = new KeyHook(this, (vk, sc, ext, down, t) => { if (AccShown("keyboard")) view.OnKey(vk, sc, ext, down, t); }); } catch (Exception) { }
            if (hook == null || !hook.Active)
                card.Controls.Add(new Banner(BannerKind.Warning, L.T("Не удалось включить чтение клавиш"), L.T("Windows не разрешила программе следить за клавиатурой.")));
            card.Disposed += (s, e) => { if (hook != null) hook.Dispose(); };
            EndPage();
        }

        // ---------------------------------------------------------------- mouse
        void BuildMouseTest()
        {
            BeginPage();
            var card = Card(L.T("Проверка мыши"), L.T("Щёлкайте каждой кнопкой и крутите колесо в рамке. Зелёная кнопка работает, оранжевая — ложные двойные клики (изношенный переключатель)."));
            var view = new MouseView();
            var grid = new TileGrid { MinTile = 170, TileH = 92 };
            var tBtn = new StatTile(L.T("Нажатия кнопок"), "—");
            var tBounce = new StatTile(L.T("Ложные двойные клики"), "0", L.F("повтор быстрее {0} мс", MouseView.BounceMs));
            var tDbl = new StatTile(L.T("Двойной щелчок"), "—", L.F("порог Windows {0} мс", System.Windows.Forms.SystemInformation.DoubleClickTime));
            var tRate = new StatTile(L.T("Частота опроса"), "—", L.T("быстро водите мышью в рамке"));
            var tWheel = new StatTile(L.T("Колесо"), "—");
            foreach (var t in new[] { tBtn, tBounce, tDbl, tRate, tWheel }) grid.Controls.Add(t);
            var reset = new FlatButton(L.T("Сбросить"), BtnKind.Ghost, "\uE72C");
            card.Controls.Add(view);
            card.Controls.Add(grid);
            card.Controls.Add(new Row { MinHeight = 38 }.Add(new Panel(), -1).Add(reset, 140));
            card.Controls.Add(new TextBlock(L.T("Частота опроса — сколько раз в секунду мышь сообщает о движении: обычно 125, у игровых 500–1000 Гц и выше. Беспроводные мыши в режиме экономии могут показывать меньше. Кнопки 4 и 5 — боковые («назад» и «вперёд»)."), TStyle.Small));
            page.Controls.Add(card);

            string[] names = { L.T("левая"), L.T("правая"), L.T("средняя"), "4", "5" };
            view.Changed += (s, e) =>
            {
                tBtn.Set(string.Join(" · ", MouseView.Ids.Select(i => view.Clicks[i].ToString()).ToArray()), L.T("левая · правая · колесо · 4 · 5"));
                int b = view.Bounces.Values.Sum();
                var bad = MouseView.Ids.Select((id, i) => view.Bounces[id] > 0 ? names[i] + " " + view.Bounces[id] : null).Where(x => x != null).ToArray();
                tBounce.Set(b.ToString(), b > 0 ? string.Join(", ", bad) : L.F("повтор быстрее {0} мс", MouseView.BounceMs));
                tBounce.ValueColor = b > 0 ? (Func<Color>)(() => Theme.P.Warning) : null;
                tDbl.Set(view.LastDoubleMs >= 0 ? view.LastDoubleMs + " " + L.T("мс") : "—", L.F("порог Windows {0} мс", System.Windows.Forms.SystemInformation.DoubleClickTime));
                tRate.Set(view.RateNow > 0 ? view.RateNow + " " + L.T("Гц") : view.RateMax > 0 ? "—" : "—",
                    view.RateMax > 0 ? L.F("макс. {0} Гц", view.RateMax) : L.T("быстро водите мышью в рамке"));
                tWheel.Set("▲" + view.WheelUp + "  ▼" + view.WheelDown, view.WheelLeft + view.WheelRight > 0 ? L.F("наклон: влево {0}, вправо {1}", view.WheelLeft, view.WheelRight) : L.T("вверх · вниз"));
            };
            reset.Click += (s, e) => view.Reset();
            view.Reset();
            if (Demo.On) { view.WheelUp = 14; view.WheelDown = 9; view.RateMax = 1000; view.RateNow = 998; view.LastDoubleMs = 142; view.Press("L", true); view.Press("L", false); view.Press("M", true); view.Press("M", false); view.Press("R", true); }
            EndPage();
        }
    }
}
