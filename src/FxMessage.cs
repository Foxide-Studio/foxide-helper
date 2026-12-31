using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using FoxideDisk.Ui;
using WC = System.Windows.Controls;
using DR = FoxideDisk.Ui.DialogResult;

namespace FoxideDisk
{
    /// <summary>Dialog sheet: icon and title with a close button, the content, buttons at the bottom right — the main one is the last.</summary>
    public class Dlg : FluentWindow
    {
        public readonly WC.StackPanel Body = new WC.StackPanel { Margin = new Thickness(22, 2, 22, 4) };
        public readonly WC.StackPanel Footer = new WC.StackPanel { Orientation = WC.Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(22, 18, 22, 20) };
        public DR Result = DR.Cancel;

        public Dlg(Window owner, string title, double width, BannerKind kind = BannerKind.Info)
        {
            Title = title; Width = width; SizeToContent = SizeToContent.Height;
            WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = owner == null || !owner.IsVisible;
            if (owner != null && owner.IsVisible) { Owner = owner; WindowStartupLocation = WindowStartupLocation.CenterOwner; }
            else WindowStartupLocation = WindowStartupLocation.CenterScreen;
            var head = new WC.DockPanel { Margin = new Thickness(22, 14, 12, 8), Background = Brushes.Transparent };
            var x = U.IconBtn("x", L.T("Закрыть"), Close, 15, "B.Text2"); x.IsTabStop = false; x.VerticalAlignment = VerticalAlignment.Top;
            WC.DockPanel.SetDock(x, WC.Dock.Right); head.Children.Add(x);
            if (kind != BannerKind.Info)
            {
                var ic = U.Icon(kind == BannerKind.Success ? "checkc" : kind == BannerKind.Warning ? "warn" : "errc", 22, kind == BannerKind.Success ? "B.Ok" : kind == BannerKind.Warning ? "B.Warn" : "B.Bad");
                ic.Margin = new Thickness(0, 5, 10, 0); ic.VerticalAlignment = VerticalAlignment.Top;
                WC.DockPanel.SetDock(ic, WC.Dock.Left); head.Children.Add(ic);
            }
            head.Children.Add(U.M(U.Text(title, 17, "B.Text", true), 0, 4, 8, 4));
            head.MouseLeftButtonDown += (s, e) => { try { DragMove(); } catch { } };
            var sp = new WC.StackPanel(); sp.Children.Add(head); sp.Children.Add(Body); sp.Children.Add(Footer);
            var b = new WC.Border { Child = sp, BorderThickness = new Thickness(1) };
            b.SetResourceReference(WC.Border.BorderBrushProperty, "B.MenuStroke");
            b.SetResourceReference(WC.Border.BackgroundProperty, "B.Back");
            Content = b;
            PreviewKeyDown += (s, e) => { if (e.Key == Key.Escape) { e.Handled = true; Close(); } };
        }

        /// <summary>The first added button is the main one and stands at the right end.</summary>
        public WC.Button AddButton(string text, string style, Action click)
        {
            var b = new WC.Button { Content = text, MinWidth = 100, Margin = new Thickness(8, 0, 0, 0) };
            if (style != null) b.Style = Fluent.St(style);
            if (click != null) b.Click += (s, e) => click();
            Footer.Children.Insert(0, b);
            return b;
        }

        public DR Run()
        {
            try { ShowDialog(); } catch (InvalidOperationException) { }
            return Result;
        }

        public void Close(DR r) { Result = r; try { DialogResult = r == DR.OK || r == DR.Yes; } catch { Close(); } }
    }

    /// <summary>Message boxes and small questions (replacement for MessageBox.Show).</summary>
    public static class FxMessage
    {
        static Window Owner(object owner)
        {
            var w = owner as Window;
            if (w == null && Application.Current != null) w = Application.Current.MainWindow;
            return w != null && w.IsVisible ? w : null;
        }

        static Dlg Make(object owner, string caption, string text, BannerKind kind, double width = 0)
        {
            var d = new Dlg(Owner(owner), caption, width > 0 ? width : (text != null && text.Length > 220 ? 540 : 440), kind);
            if (!string.IsNullOrEmpty(text))
            {
                var t = U.M(U.Text(text, 14, "B.Text2"), 0, 0, 10, 0); t.LineHeight = 20;
                d.Body.Children.Add(new WC.ScrollViewer { Content = t, MaxHeight = 420, VerticalScrollBarVisibility = WC.ScrollBarVisibility.Auto, Focusable = false });
            }
            return d;
        }

        static BannerKind Kind(MessageBoxIcon icon)
        {
            switch (icon)
            {
                case MessageBoxIcon.Error: return BannerKind.Danger;
                case MessageBoxIcon.Warning: return BannerKind.Warning;
                case MessageBoxIcon.Information: return BannerKind.Success;
                default: return BannerKind.Info;
            }
        }

        /// <summary>Same shape as MessageBox.Show. OK → OK; OKCancel / YesNo → OK|Cancel / Yes|No.</summary>
        public static DR Show(object owner, string text, string caption, MessageBoxButtons buttons, MessageBoxIcon icon)
        {
            var d = Make(owner, caption, text, Kind(icon));
            bool two = buttons == MessageBoxButtons.OKCancel || buttons == MessageBoxButtons.YesNo || buttons == MessageBoxButtons.YesNoCancel;
            bool yesNo = buttons == MessageBoxButtons.YesNo || buttons == MessageBoxButtons.YesNoCancel;
            var ok = d.AddButton(yesNo ? L.T("Да") : "OK", "Accent", () => d.Close(yesNo ? DR.Yes : DR.OK));
            ok.IsDefault = true;
            if (two) d.AddButton(yesNo ? L.T("Нет") : L.T("Отмена"), null, () => d.Close(yesNo ? DR.No : DR.Cancel)).IsCancel = true;
            else ok.IsCancel = true;
            d.Result = yesNo ? DR.No : two ? DR.Cancel : DR.OK;
            return d.Run();
        }

        public static DR Show(string text, string caption, MessageBoxButtons buttons, MessageBoxIcon icon) { return Show(null, text, caption, buttons, icon); }

        static bool Ask(object owner, string caption, string text, BannerKind kind, string okText, bool danger, Action<Dlg> extra = null)
        {
            var d = Make(owner, caption, text, kind);
            if (extra != null) extra(d);
            var ok = d.AddButton(okText, danger ? "Danger" : "Accent", () => d.Close(DR.OK));
            ok.IsDefault = true;
            d.AddButton(L.T("Отмена"), null, () => d.Close(DR.Cancel)).IsCancel = true;
            d.Loaded += (s, e) => ok.Focus();
            return d.Run() == DR.OK;
        }

        /// <summary>Confirmation with a warning — e.g. before a stress test.</summary>
        public static bool ConfirmWarning(object owner, string caption, string text, string okText) { return Ask(owner, caption, text, BannerKind.Warning, okText, false); }

        /// <summary>Two-button confirmation; returns true when the user accepts.</summary>
        public static bool Confirm(object owner, string caption, string text, string okText, bool danger)
        {
            return Ask(owner, caption, text, danger ? BannerKind.Danger : BannerKind.Info, okText, danger);
        }

        /// <summary>Confirmation with a scrolled block of details under the text (release notes).</summary>
        public static bool ConfirmWith(object owner, string caption, string text, string title, FrameworkElement details, string okText)
        {
            var d = Make(owner, caption, text, BannerKind.Info, 560);
            d.Body.Children.Add(U.M(U.Text(title, 13, "B.Text", true), 0, 16, 0, 7));
            var box = new WC.Border { CornerRadius = new CornerRadius(12), Padding = new Thickness(14, 4, 4, 10), Child = new WC.ScrollViewer { Content = U.M(details, 0, 0, 14, 0), MaxHeight = 300, VerticalScrollBarVisibility = WC.ScrollBarVisibility.Auto } };
            box.SetResourceReference(WC.Border.BackgroundProperty, "B.Card");
            d.Body.Children.Add(box);
            d.AddButton(okText, "Accent", () => d.Close(DR.OK)).IsDefault = true;
            d.AddButton(L.T("Отмена"), null, () => d.Close(DR.Cancel)).IsCancel = true;
            return d.Run() == DR.OK;
        }

        static FrameworkElement FormRow(string label, FrameworkElement ctl, double labelW)
        {
            var g = new WC.Grid { Margin = new Thickness(0, 16, 0, 0) };
            g.ColumnDefinitions.Add(new WC.ColumnDefinition { Width = new GridLength(labelW) });
            g.ColumnDefinitions.Add(new WC.ColumnDefinition());
            var t = U.Text(label, 14, "B.Text", false, false); t.VerticalAlignment = VerticalAlignment.Center;
            g.Children.Add(t);
            WC.Grid.SetColumn(ctl, 1); g.Children.Add(ctl);
            return g;
        }

        /// <summary>Asks for a drive letter. Returns false on cancel; letter '\0' = remove the letter.</summary>
        public static bool AskLetter(object owner, PartInfo p, out char letter)
        {
            letter = p.Letter;
            var free = VolumeOps.FreeLetters(p.Letter);
            var items = new List<string> { L.T("Без буквы (скрыть том)") };
            items.AddRange(free.Select(c => c + ":" + (c == p.Letter ? L.T("  (текущая)") : "")));
            var combo = new ThemedCombo(items.ToArray());
            int cur = p.Letter == '\0' ? 0 : free.IndexOf(char.ToUpperInvariant(p.Letter)) + 1;
            combo.SelectedIndex = Math.Max(0, cur);
            string name = (p.Letter != '\0' ? p.Letter + ": " : "") + (p.Label.Length > 0 ? p.Label : p.Type) + ", " + DiskService.FormatSize(p.Size);
            if (!Ask(owner, L.T("Изменить букву тома"), name + "\n" + L.T("Программы, которые ссылаются на старую букву, могут перестать находить свои файлы."),
                BannerKind.Info, L.T("Применить"), false, d => d.Body.Children.Add(FormRow(L.T("Новая буква"), combo, 120)))) return false;
            letter = combo.SelectedIndex <= 0 ? '\0' : free[combo.SelectedIndex - 1];
            return letter != p.Letter;
        }

        /// <summary>Confirmation with a drop-down choice; returns the chosen index or -1 on cancel.</summary>
        public static int AskChoice(object owner, string caption, string text, string label, string[] items, int selected, string okText, bool danger)
        {
            var combo = new ThemedCombo(items);
            combo.SelectedIndex = Math.Max(0, Math.Min(items.Length - 1, selected));
            return Ask(owner, caption, text, danger ? BannerKind.Danger : BannerKind.Info, okText, danger, d => d.Body.Children.Add(FormRow(label, combo, 150)))
                ? combo.SelectedIndex : -1;
        }

        /// <summary>Diagnostics (--shot msg): a sample dialog.</summary>
        internal static Dlg Sample()
        {
            var d = Make(null, L.T("Безопасное извлечение"), L.F("«{0}» можно отключить от компьютера.", "ST500LM0 12 HN-M500MBB"), BannerKind.Success);
            d.AddButton("OK", "Accent", () => d.Close(DR.OK));
            return d;
        }
    }

    /// <summary>"Type the disk number" confirmation before erasing.</summary>
    public class ConfirmDialog : IDisposable
    {
        public readonly Dlg Dialog;
        public ConfirmDialog(DiskInfo d, WipeOptions o) : this(null, d, o) { }
        public ConfirmDialog(Window owner, DiskInfo d, WipeOptions o)
        {
            string expected = d.Number.ToString(CultureInfo.InvariantCulture);
            string parts = d.Partitions.Count == 0 ? L.T("разделов нет")
                : string.Join(", ", d.Partitions.Select(p => (p.Letter != '\0' ? p.Letter + ": " : "") + p.Type + " " + DiskService.FormatSize(p.Size)));
            string what = o.Describe();
            if (o.ZeroFill) what += " " + L.T("Диск будет полностью перезаписан нулями — это может занять несколько часов.");
            var dlg = new Dlg(owner, L.F("Стереть диск {0}?", d.Number), 520, BannerKind.Danger);
            Dialog = dlg;
            var body = U.Text(L.F("{0}, {1}.\nРазделы: {2}.\n\nВСЕ данные будут удалены без возможности восстановления. {3}", d.Model, DiskService.FormatSize(d.Size), parts, what), 14, "B.Text2"); body.LineHeight = 20;
            dlg.Body.Children.Add(body);
            dlg.Body.Children.Add(U.M(U.Text(L.F("Для подтверждения введите номер диска: {0}", expected), 14, "B.Text", true), 0, 16, 0, 8));
            var box = new Ui.TextBox { FontSize = 16 };
            dlg.Body.Children.Add(box);
            var ok = dlg.AddButton(L.T("Стереть диск"), "Danger", () => dlg.Close(DR.OK));
            ok.IsEnabled = false; ok.IsDefault = true;
            dlg.AddButton(L.T("Отмена"), null, () => dlg.Close(DR.Cancel)).IsCancel = true;
            box.TextChanged += (s, e) => ok.IsEnabled = box.Text.Trim() == expected;
            dlg.Loaded += (s, e) => Keyboard.Focus(box);
        }
        public DR ShowDialog(Window owner)
        {
            if (owner != null && owner.IsVisible && Dialog.Owner == null) { Dialog.Owner = owner; Dialog.WindowStartupLocation = WindowStartupLocation.CenterOwner; Dialog.ShowInTaskbar = false; }
            return Dialog.Run();
        }
        public void Dispose() { }
    }
}
