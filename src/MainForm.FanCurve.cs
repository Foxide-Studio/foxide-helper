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
    /// Fan control by curves (FanCurves): the regulator runs on the sensor worker after every poll (≈4 s) and sets board fans
    /// (PawnIO) and NVIDIA graphics card fans; the Cooling page shows a mode switch, a speed slider or a curve editor per fan.
    /// </summary>
    public partial class MainForm
    {
        class FanLive { public int? Applied; public double? LastT; public double? Temp; public int? Target; public string Why; }
        readonly Dictionary<string, FanLive> fanLive = new Dictionary<string, FanLive>();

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

        /// <summary>One regulator step (sensor worker thread, after hw.Poll and PollPawn).</summary>
        void RegulateFans()
        {
            var cfgs = FanCurves.Snapshot();
            lock (fanLive)
            {
                // fans switched back to automatic: give them to the chip / driver once
                foreach (var key in fanLive.Keys.ToList())
                {
                    FanCfg c;
                    if (cfgs.TryGetValue(key, out c) && c.Mode != "auto") continue;
                    var l = fanLive[key];
                    if (l.Applied.HasValue) { string w; ApplyFan(key, null, out w); }
                    fanLive.Remove(key);
                }
                if (!cfgs.Values.Any(c => c.Mode != "auto")) return;
                var srcs = FanSources();
                foreach (var kv in cfgs)
                {
                    var c = kv.Value;
                    if (c.Mode == "auto") continue;
                    FanLive l;
                    if (!fanLive.TryGetValue(kv.Key, out l)) fanLive[kv.Key] = l = new FanLive();
                    var a = kv.Key.Split('.');
                    double? measured = null; bool found;
                    if (a[0] == "board") { var bf = FindBoardFan(int.Parse(a[1])); found = bf != null; if (bf != null) measured = bf.Percent; }
                    else { var gf = a.Length == 3 ? FindGpuFan(int.Parse(a[1]), int.Parse(a[2])) : null; found = gf != null; if (gf != null) measured = gf.Percent; }
                    if (!found) { l.Why = L.T("Вентилятор сейчас недоступен — им управляет плата."); l.Target = null; l.Applied = null; continue; }
                    l.Why = null; l.Temp = null;
                    int tgt;
                    if (c.Mode == "fixed") tgt = Math.Max(0, Math.Min(100, c.Pct));
                    else
                    {
                        double? t = SourceValue(srcs, c.Src);
                        l.Temp = t;
                        if (!t.HasValue) { tgt = 100; l.Why = L.T("Датчик температуры не читается — вентилятор на 100 %."); }
                        else
                        {
                            // hysteresis: cooling by less than 3 °C does not lower the speed (no back-and-forth)
                            double teff = t.Value;
                            if (l.LastT.HasValue && t.Value < l.LastT.Value && l.LastT.Value - t.Value < FanCurves.Hyst) teff = l.LastT.Value; else l.LastT = t.Value;
                            tgt = Math.Max(FanCurves.At(c.Curve, teff), Math.Max(0, Math.Min(100, c.Min)));
                            if (l.Applied.HasValue)
                                tgt = tgt > l.Applied.Value ? Math.Min(tgt, l.Applied.Value + FanCurves.StepUp) : Math.Max(tgt, l.Applied.Value - FanCurves.StepDown);
                        }
                    }
                    l.Target = tgt;
                    int floor = a[0] == "board" ? 20 : 30;
                    bool drift = measured.HasValue && Math.Abs(measured.Value - Math.Max(floor, tgt)) > 4;
                    if (l.Applied != tgt || drift)
                    {
                        string why;
                        if (ApplyFan(kv.Key, tgt, out why)) l.Applied = tgt;
                        else l.Why = L.T("Не удалось изменить скорость вентилятора.") + (string.IsNullOrEmpty(why) ? "" : " " + why);
                    }
                }
            }
        }

        FanLive FanState(string key)
        {
            lock (fanLive) { FanLive l; return fanLive.TryGetValue(key, out l) ? new FanLive { Applied = l.Applied, Temp = l.Temp, Target = l.Target, Why = l.Why } : null; }
        }

        /// <summary>Control block of one fan on the Cooling page: mode, fixed speed or curve. Returns a refresh action (2 s timer).</summary>
        Control FanControlBlock(string key, out Action refresh)
        {
            var cfg = FanCurves.Get(key);
            Action save = () => FanCurves.Set(key, cfg);
            var box = new Stack { Pad = 0, Gap = 8 };

            string[] modes = { "auto", "fixed", "curve" };
            string[] names = { L.T("Автоматически"), L.T("Постоянная скорость"), L.T("По температуре") };
            var mrow = new Row { MinHeight = 36, Gap = 6 };
            var mbtn = new FlatButton[3];
            for (int i = 0; i < 3; i++)
            {
                mbtn[i] = new FlatButton(names[i], BtnKind.Secondary);
                mrow.Add(mbtn[i], (int)Math.Ceiling(mbtn[i].PreferredWidth() / Theme.Scale) + 8);
            }
            mrow.Add(new Panel(), -1);
            box.Controls.Add(mrow);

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
            var crow1 = new Row { MinHeight = 36 }.Add(new TextBlock(L.T("Датчик"), TStyle.Body) { Single = true }, 150).Add(src, 320)
                .Add(new Panel(), 12).Add(new TextBlock(L.T("Не ниже"), TStyle.Body) { Single = true }, 90).Add(min, 110).Add(new Panel(), -1);
            var editor = new FanCurveEditor { Points = cfg.Curve.Select(p => new[] { p[0], p[1] }).ToList() };
            var hint = new TextBlock(L.T("Перетаскивайте точки мышью. Двойной щелчок по графику — новая точка, по точке (или правая кнопка) — удалить. Пунктир — текущая температура."), TStyle.Small);
            var prow = new Row { MinHeight = 36, Gap = 6 };
            string[] pk = { "quiet", "balanced", "cool" };
            string[] pn = { L.T("Тихая"), L.T("Сбалансированная"), L.T("Холодная") };
            for (int i = 0; i < 3; i++)
            {
                var b = new FlatButton(pn[i], BtnKind.Ghost);
                string k = pk[i];
                b.Click += (s, e) => { editor.Points = FanCurves.Preset(k); editor.Invalidate(); cfg.Curve = editor.Points.Select(p => new[] { p[0], p[1] }).ToList(); save(); };
                prow.Add(b, (int)Math.Ceiling(b.PreferredWidth() / Theme.Scale) + 8);
            }
            prow.Add(new Panel(), -1);
            box.Controls.Add(crow1); box.Controls.Add(editor); box.Controls.Add(prow); box.Controls.Add(hint);
            var why = new TextBlock("", TStyle.Small) { ColorFn = () => Theme.P.Warning };
            box.Controls.Add(why);

            Action layout = () =>
            {
                for (int i = 0; i < 3; i++) { mbtn[i].Kind = modes[i] == cfg.Mode ? BtnKind.Primary : BtnKind.Secondary; mbtn[i].Invalidate(); }
                frow.Visible = cfg.Mode == "fixed";
                crow1.Visible = editor.Visible = prow.Visible = hint.Visible = cfg.Mode == "curve";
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

            for (int i = 0; i < 3; i++)
            {
                string m = modes[i];
                mbtn[i].Click += (s, e) =>
                {
                    if (cfg.Mode == m) return;
                    if (m != "auto" && cfg.Mode == "auto" && !Settings.CollapsedCards.Contains("fanwarn"))
                    {
                        if (!FxMessage.ConfirmWarning(this, L.T("Ручное управление вентилятором"),
                            L.T("Программа будет сама задавать скорость этого вентилятора, пока она открыта (в том числе свёрнута в трей). При выходе вентилятор вернётся под управление платы. Слишком низкая скорость под нагрузкой может привести к перегреву. Продолжить?"),
                            L.T("Продолжить"))) return;
                        Settings.CollapsedCards.Add("fanwarn");
                    }
                    cfg.Mode = m; save(); layout();
                    Telemetry.Count("action.fan_mode_" + m);
                };
            }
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
                editor.Target = cfg.Mode == "curve" && st != null ? st.Target : null;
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
