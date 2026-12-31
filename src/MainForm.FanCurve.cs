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
    /// <summary>
    /// Fan control by curves (FanCurves): the regulator runs twice a second on its own timer and sets board fans
    /// (PawnIO) and NVIDIA graphics card fans; the Cooling page shows a mode switch, a speed slider or a curve editor per fan.
    /// </summary>
    public partial class MainForm
    {
        class FanLive
        {
            public int? Applied, Target;                 // speed set now, speed the fan is moving to
            public double? Temp; public string Why;
            public readonly FanCurves.Ramp Ramp = new FanCurves.Ramp();
            public double WroteAt, RetryAt;
        }
        readonly Dictionary<string, FanLive> fanLive = new Dictionary<string, FanLive>();   // regulator thread only
        volatile Dictionary<string, FanLive> fanView = new Dictionary<string, FanLive>();    // copy for the UI

        static string BoardFanKey(int index) { return "board." + index; }
        static string GpuFanKey(int gpu, int fan) { return "gpu." + gpu + "." + fan; }

        /// <summary>Temperature sources for curves: id → (name, value).</summary>
        List<KeyValuePair<string, KeyValuePair<string, double?>>> FanSources()
        {
            var res = new List<KeyValuePair<string, KeyValuePair<string, double?>>>();
            Action<string, string, double?> add = (id, name, v) => res.Add(new KeyValuePair<string, KeyValuePair<string, double?>>(id, new KeyValuePair<string, double?>(name, v)));
            var h = hw;
            double? cpu = PawnCpuTemp ?? (h != null ? h.CpuTempC : null);
            double? gpu = null;
            if (h != null) foreach (var g in h.Gpus) if (g.TempC.HasValue && (!gpu.HasValue || g.TempC.Value > gpu.Value)) gpu = g.TempC;
            if (Demo.On) { cpu = cpu ?? 58; gpu = gpu ?? 64; }
            add("cpu", L.T("Процессор"), cpu);
            add("gpu", L.T("Видеокарта"), gpu);
            add("max", L.T("Максимум: процессор или видеокарта"), cpu.HasValue && gpu.HasValue ? Math.Max(cpu.Value, gpu.Value) : (cpu ?? gpu));
            double? ram = PawnRamTemp ?? (h != null ? h.RamTempC : null);
            if (ram.HasValue) add("ram", L.T("Оперативная память"), ram);
            foreach (var bv in pawnBoardValues.Where(x => x.Kind == "temp")) add("b:" + bv.Name, L.T("Плата:") + " " + bv.Name, bv.Value);
            return res;
        }

        static double? SourceValue(List<KeyValuePair<string, KeyValuePair<string, double?>>> srcs, string id)
        {
            foreach (var s in srcs) if (s.Key == id) return s.Value.Value;
            return null;
        }

        BoardFan FindBoardFan(int index)
        {
            if (!PawnOn) return null;
            return pawnFans.FirstOrDefault(f => f.Index == index && f.CanControl);
        }

        FanInfo FindGpuFan(int gpu, int fan)
        {
            var h = hw; if (h == null) return null;
            return h.Fans.FirstOrDefault(f => f.GpuIndex == gpu && f.FanIndex == fan && f.CanControl);
        }

        bool ApplyFan(string key, int? pct, out string why)
        {
            why = null;
            var a = key.Split('.');
            if (Demo.On) return true;
            if (a[0] == "board")
            {
                int idx = int.Parse(a[1]);
                return PawnSetFan(idx, pct.HasValue ? Math.Max(20, pct.Value) : 0, out why);
            }
            var h = hw; if (h == null) { why = L.T("Датчики уже закрыты"); return false; }
            int gi = int.Parse(a[1]), fi = int.Parse(a[2]);
            return pct.HasValue ? h.SetGpuFanPercent(gi, fi, Math.Max(30, pct.Value), out why) : h.ResetGpuFan(gi, fi, out why);
        }

        System.Threading.Timer fanTimer;
        int fanBusy;
        readonly System.Diagnostics.Stopwatch fanClock = System.Diagnostics.Stopwatch.StartNew();
        double fanLastStep;

        /// <summary>The regulator has its own 0.5 s timer: sensors are read every 4 s, the speed changes smoothly in between.</summary>
        void StartFanRegulator()
        {
            if (fanTimer != null) return;
            fanTimer = new System.Threading.Timer(_ =>
            {
                if (System.Threading.Interlocked.Exchange(ref fanBusy, 1) == 1) return;
                try { RegulateFans(); }
                catch { }
                finally { System.Threading.Interlocked.Exchange(ref fanBusy, 0); }
            }, null, 2000, 500);
        }

        void StopFanRegulator()
        {
            try { if (fanTimer != null) fanTimer.Dispose(); } catch { }
            fanTimer = null;
        }

        /// <summary>One regulator step (fanTimer thread; works with the values of the last sensor poll).</summary>
        void RegulateFans()
        {
            double now = fanClock.Elapsed.TotalSeconds;
            double dt = Math.Max(0, Math.Min(1, now - fanLastStep));   // after a pause (sleep, busy bus) — no jump
            fanLastStep = now;
            var cfgs = FanCurves.Snapshot();

            // fans switched back to automatic: give them to the chip / driver once
            foreach (var key in fanLive.Keys.ToList())
            {
                FanCfg c;
                if (cfgs.TryGetValue(key, out c) && c.Mode != "auto") continue;
                if (fanLive[key].Applied.HasValue) { string w; ApplyFan(key, null, out w); }
                fanLive.Remove(key);
            }
            if (cfgs.Values.Any(c => c.Mode != "auto"))
            {
                var srcs = FanSources();
                foreach (var kv in cfgs)
                {
                    if (kv.Value.Mode == "auto") continue;
                    FanLive l;
                    if (!fanLive.TryGetValue(kv.Key, out l)) fanLive[kv.Key] = l = new FanLive();
                    RegulateFan(kv.Key, kv.Value, l, srcs, now, dt);
                }
            }
            fanView = fanLive.ToDictionary(kv => kv.Key, kv => new FanLive { Applied = kv.Value.Applied, Temp = kv.Value.Temp, Target = kv.Value.Target, Why = kv.Value.Why });
        }

        void RegulateFan(string key, FanCfg c, FanLive l, List<KeyValuePair<string, KeyValuePair<string, double?>>> srcs, double now, double dt)
        {
            var a = key.Split('.');
            double? measured = null; bool found;
            if (a[0] == "board") { var bf = FindBoardFan(int.Parse(a[1])); found = bf != null; if (bf != null) measured = bf.Percent; }
            else { var gf = a.Length == 3 ? FindGpuFan(int.Parse(a[1]), int.Parse(a[2])) : null; found = gf != null; if (gf != null) measured = gf.Percent; }
            if (!found)
            {
                l.Why = L.T("Вентилятор сейчас недоступен — им управляет плата.");
                l.Target = null; l.Applied = null; l.Ramp.Pos = null;
                return;
            }
            if (now < l.RetryAt) return;       // the last write failed: its message stays until the next attempt
            int floor = a[0] == "board" ? 20 : 30;
            if (!l.Ramp.Pos.HasValue && measured.HasValue) l.Ramp.Pos = Math.Max(floor, Math.Min(100, measured.Value));   // start from the current speed

            l.Why = null; l.Temp = null;
            int tgt; bool urgent = false;
            if (c.Mode == "fixed") tgt = c.Pct;
            else
            {
                l.Temp = SourceValue(srcs, c.Src);
                tgt = l.Ramp.Target(c, l.Temp, dt);
                urgent = l.Ramp.SensorLost || l.Temp >= FanCurves.HotC;
                if (l.Ramp.SensorLost) l.Why = L.T("Датчик температуры не читается — вентилятор на 100 %.");
            }
            tgt = Math.Max(floor, Math.Min(100, tgt));
            l.Target = tgt;
            int pct = l.Ramp.Move(c, tgt, dt, urgent);

            // the chip shows another speed although we have not changed it for a while (sleep, another program): set it again
            bool drift = l.Applied == pct && measured.HasValue && now - l.WroteAt > 10 && Math.Abs(measured.Value - pct) > 4;
            if (l.Applied == pct && !drift) return;
            string why;
            if (ApplyFan(key, pct, out why)) { l.Applied = pct; l.WroteAt = now; }
            else
            {
                l.RetryAt = now + 4;
                l.Why = L.T("Не удалось изменить скорость вентилятора.") + (string.IsNullOrEmpty(why) ? "" : " " + why);
            }
        }

        FanLive FanState(string key) { FanLive l; return fanView.TryGetValue(key, out l) ? l : null; }

        /// <summary>Control block of one fan on the Cooling page: mode, fixed speed or curve. Returns a refresh action (2 s timer).</summary>
        Control FanControlBlock(string key, out Action refresh)
        {
            var cfg = FanCurves.Get(key);
            Action save = () => FanCurves.Set(key, cfg);
            var box = new Stack { Pad = 0, Gap = 8 };

            string[] modes = { "auto", "fixed", "curve" };
            string[] names = { L.T("Автоматически"), L.T("Постоянная скорость"), L.T("По температуре") };
            var mseg = new Seg(Math.Max(0, Array.IndexOf(modes, cfg.Mode)), names);
            box.Controls.Add(mseg);

            // fixed
            var slider = new Slider { Minimum = 20, Maximum = 100, Step = 5 };
            slider.SetSilently(cfg.Pct);
            var sval = new TextBlock(cfg.Pct + " %", TStyle.Bold) { Single = true };
            var frow = new Row { MinHeight = 34 }.Add(new TextBlock(L.T("Скорость"), TStyle.Body) { Single = true }, 150).Add(slider, -1).Add(sval, 60);
            box.Controls.Add(frow);

            // curve
            var srcIds = new List<string>();
            var src = new ThemedCombo();
            var min = new ThemedCombo(new[] { 0, 20, 30, 40, 50, 60 }.Select(v => v == 0 ? L.T("нет") : v + " %").ToArray());
            int[] minVals = { 0, 20, 30, 40, 50, 60 };
            min.SelectedIndex = Math.Max(0, Array.IndexOf(minVals, minVals.LastOrDefault(v => v <= cfg.Min)));
            var crow1 = new Row { MinHeight = 36 }.Add(new TextBlock(L.T("Датчик"), TStyle.Body) { Single = true }, 150).Add(src, -1);
            var crow2 = new Row { MinHeight = 36 }.Add(new TextBlock(L.T("Не ниже"), TStyle.Body) { Single = true }, 150).Add(min, 110).Add(new Panel(), -1);
            src.MaxWidth = 440; src.HorizontalAlignment = System.Windows.HorizontalAlignment.Left;
            var editor = new FanCurveEditor { Points = cfg.Curve.Select(p => new[] { p[0], p[1] }).ToList() };
            var hint = new TextBlock(L.T("Перетаскивайте точки мышью. Двойной щелчок по графику — новая точка, по точке (или правая кнопка) — удалить. Пунктир — текущая температура."), TStyle.Small);
            var prow = new Row { MinHeight = 36, Gap = 6 };
            string[] pk = { "quiet", "balanced", "cool" };
            string[] pn = { L.T("Тихая"), L.T("Сбалансированная"), L.T("Холодная") };
            for (int i = 0; i < 3; i++)
            {
                var b = new FlatButton(pn[i], BtnKind.Secondary);
                string k = pk[i];
                b.Click += (s, e) => { editor.Points = FanCurves.Preset(k); editor.Invalidate(); cfg.Curve = editor.Points.Select(p => new[] { p[0], p[1] }).ToList(); save(); };
                prow.Add(b, (int)Math.Ceiling(b.PreferredWidth() / Theme.Scale) + 8);
            }
            prow.Add(new Panel(), -1);
            box.Controls.Add(crow1); box.Controls.Add(crow2); box.Controls.Add(editor); box.Controls.Add(prow); box.Controls.Add(hint);

            // reaction (both manual modes)
            string[] rn = { L.T("Плавная"), L.T("Средняя"), L.T("Резкая") };
            string[] rh = {
                L.T("Самая тихая работа: обороты растут на 1–4 % в секунду, снижаются на 1 % в секунду."),
                L.T("Компромисс: обороты растут на 2–7 % в секунду, снижаются на 2 % в секунду."),
                L.T("Быстрый ответ на нагрев: обороты растут на 5–15 % в секунду, снижаются на 5 % в секунду. Смена скорости заметнее на слух.") };
            var rseg = new Seg(Math.Max(0, Array.IndexOf(FanCurves.Reactions, cfg.React)), rn);
            var rrow = new Row { MinHeight = 36 }.Add(new TextBlock(L.T("Резкость"), TStyle.Body) { Single = true }, 150).Add(rseg, -1);
            var rhint = new TextBlock("", TStyle.Small);
            box.Controls.Add(rrow); box.Controls.Add(rhint);

            var why = new TextBlock("", TStyle.Small) { ColorFn = () => Theme.P.Warning };
            box.Controls.Add(why);

            Action layout = () =>
            {
                mseg.SelectedIndex = Math.Max(0, Array.IndexOf(modes, cfg.Mode));
                int ri = Math.Max(0, Array.IndexOf(FanCurves.Reactions, cfg.React));
                rseg.SelectedIndex = ri;
                rhint.Text = rh[ri];
                rrow.Visible = rhint.Visible = cfg.Mode != "auto";
                frow.Visible = cfg.Mode == "fixed";
                crow1.Visible = crow2.Visible = editor.Visible = prow.Visible = hint.Visible = cfg.Mode == "curve";
                box.PerformLayout();
                if (box.Parent != null) box.Parent.PerformLayout();
                if (page != null) page.PerformLayout();
            };
            Action fillSources = () =>
            {
                var srcs = FanSources();
                var ids = srcs.Select(s => s.Key).ToList();
                if (!ids.Contains(cfg.Src)) ids.Add(cfg.Src);
                var labels = ids.Select(id =>
                {
                    var s = srcs.FirstOrDefault(x => x.Key == id);
                    if (s.Key == null) return id.StartsWith("b:") ? L.T("Плата:") + " " + id.Substring(2) + " (" + L.T("нет данных") + ")" : id;
                    return s.Value.Key + (s.Value.Value.HasValue ? "  ·  " + s.Value.Value.Value.ToString("0") + " °C" : "");
                }).ToArray();
                bool same = ids.SequenceEqual(srcIds);
                if (!same)
                {
                    srcIds.Clear(); srcIds.AddRange(ids);
                    src.BeginUpdate(); src.Items.Clear(); src.Items.AddRange(labels); src.EndUpdate();
                    src.SelectedIndex = Math.Max(0, ids.IndexOf(cfg.Src));
                }
                else if (!src.DroppedDown)
                    for (int i = 0; i < labels.Length; i++) if ((string)src.Items[i] != labels[i]) src.Items[i] = labels[i];
            };
            fillSources();

            {
                mseg.Changed += (s, e) =>
                {
                    string m = modes[mseg.SelectedIndex];
                    if (cfg.Mode == m) return;
                    if (m != "auto" && cfg.Mode == "auto" && !Settings.CollapsedCards.Contains("fanwarn"))
                    {
                        if (!FxMessage.ConfirmWarning(this, L.T("Ручное управление вентилятором"),
                            L.T("Программа будет сама задавать скорость этого вентилятора, пока она открыта (в том числе свёрнута в трей). При выходе вентилятор вернётся под управление платы. Слишком низкая скорость под нагрузкой может привести к перегреву. Продолжить?"),
                            L.T("Продолжить"))) { layout(); return; }
                        Settings.CollapsedCards.Add("fanwarn");
                    }
                    cfg.Mode = m; save(); layout();
                    Telemetry.Count("action.fan_mode_" + m);
                };
            }
            rseg.Changed += (s, e) => { string r = FanCurves.Reactions[rseg.SelectedIndex]; if (cfg.React == r) return; cfg.React = r; save(); layout(); Telemetry.Count("action.fan_react_" + r); };
            var debounce = new UiTimer { Interval = 500 };
            debounce.Tick += (s, e) => { debounce.Stop(); save(); };
            slider.ValueChanged += (s, e) => { cfg.Pct = (int)slider.Value; sval.Text = cfg.Pct + " %"; sval.Invalidate(); debounce.Stop(); debounce.Start(); };
            src.SelectedIndexChanged += (s, e) => { if (src.SelectedIndex >= 0 && src.SelectedIndex < srcIds.Count && cfg.Src != srcIds[src.SelectedIndex]) { cfg.Src = srcIds[src.SelectedIndex]; save(); } };
            min.SelectedIndexChanged += (s, e) => { if (min.SelectedIndex >= 0) { cfg.Min = minVals[min.SelectedIndex]; save(); } };
            editor.CurveChanged += (s, e) => { cfg.Curve = editor.Points.Select(p => new[] { p[0], p[1] }).ToList(); save(); };
            box.Disposed += (s, e) => debounce.Dispose();

            refresh = () =>
            {
                fillSources();
                var st = FanState(key);
                var srcs = FanSources();
                editor.Temp = cfg.Mode == "curve" ? (st != null && st.Temp.HasValue ? st.Temp : SourceValue(srcs, cfg.Src)) : null;
                editor.Target = cfg.Mode == "curve" && st != null ? st.Applied : null;
                editor.Invalidate();
                string w = cfg.Mode != "auto" && st != null ? st.Why : null;
                if ((why.Text ?? "") != (w ?? "")) { why.Text = w ?? ""; why.Visible = !string.IsNullOrEmpty(w); layout(); }
            };
            why.Visible = false;
            layout();
            return box;
        }
    }
}
