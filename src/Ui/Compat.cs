using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using WC = System.Windows.Controls;
using WI = System.Windows.Input;

// Small WinForms-shaped pieces over WPF: the page code of Foxide Helper builds its UI with Controls.Add, Visible, Enabled,
// Invalidate, timers and message boxes — these keep that code unchanged on top of WPF elements.
namespace FoxideDisk.Ui
{
    public enum MessageBoxButtons { OK, OKCancel, YesNo, YesNoCancel }
    public enum MessageBoxIcon { None, Information, Warning, Error, Question }
    public enum DialogResult { None, OK, Cancel, Yes, No }
    public enum MouseButtons { None, Left, Right, Middle, XButton1, XButton2 }
    public enum ScrollBars { None, Vertical, Horizontal, Both }
    public enum BorderStyle { None, FixedSingle, Fixed3D }
    [Flags] public enum ControlStyles { None = 0, UserPaint = 1, AllPaintingInWmPaint = 2, OptimizedDoubleBuffer = 4, ResizeRedraw = 8, SupportsTransparentBackColor = 16, Selectable = 32 }

    /// <summary>Element with a WinForms-like lifetime: pages are rebuilt by "disposing" the old blocks (timers stop in Disposed).</summary>
    public interface IFx
    {
        bool IsDisposed { get; }
        void Dispose();
    }

    public static class Life
    {
        /// <summary>Disposes an element and everything inside it (depth first).</summary>
        public static void DisposeTree(DependencyObject d)
        {
            if (d == null) return;
            var f = d as IFx;
            if (f != null) { if (!f.IsDisposed) f.Dispose(); return; }   // IFx containers dispose their own children
            DisposeChildren(d);
        }
        public static void DisposeChildren(DependencyObject d)
        {
            foreach (var c in LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>().ToList()) DisposeTree(c);
        }
    }

    public static class Ext
    {
        /// <summary>WinForms PerformLayout: asks WPF to measure again.</summary>
        public static void PerformLayout(this DependencyObject d) { var u = d as UIElement; if (u != null) u.InvalidateMeasure(); }
        public static void Invalidate(this UIElement u) { u.InvalidateVisual(); }
        public static void Invalidate(this UIElement u, bool children) { Theme.Refresh(u); }
        public static void SetVisible(this UIElement u, bool v) { u.Visibility = v ? Visibility.Visible : Visibility.Collapsed; }
        public static bool IsShown(this UIElement u) { return u.Visibility == Visibility.Visible; }
        public static void SuspendLayout(this DependencyObject d) { }
        public static void ResumeLayout(this DependencyObject d) { PerformLayout(d); }
        public static void ResumeLayout(this DependencyObject d, bool now) { PerformLayout(d); }
    }

    /// <summary>Children of a container with the WinForms Controls surface.</summary>
    public class CtlList : IEnumerable<FrameworkElement>
    {
        readonly WC.UIElementCollection list;
        readonly Action<FrameworkElement> added;
        public CtlList(WC.UIElementCollection l, Action<FrameworkElement> onAdded) { list = l; added = onAdded; }
        public int Count { get { return list.Count; } }
        public FrameworkElement this[int i] { get { return (FrameworkElement)list[i]; } }
        public void Add(UIElement e)
        {
            if (e == null) return;
            var p = LogicalTreeHelper.GetParent(e) as WC.Panel;
            if (p != null) p.Children.Remove(e);
            list.Add(e);
            if (added != null) added((FrameworkElement)e);
        }
        public void AddRange(params UIElement[] es) { foreach (var e in es) Add(e); }
        public void Remove(UIElement e) { list.Remove(e); }
        public void Clear() { list.Clear(); }
        public bool Contains(UIElement e) { return list.Contains(e); }
        public int IndexOf(UIElement e) { return list.IndexOf(e); }
        public void Insert(int i, UIElement e) { list.Insert(Math.Max(0, Math.Min(list.Count, i)), e); if (added != null) added((FrameworkElement)e); }
        public void SetChildIndex(UIElement e, int i) { if (!list.Contains(e)) return; list.Remove(e); list.Insert(Math.Max(0, Math.Min(list.Count, i)), e); }
        public IEnumerator<FrameworkElement> GetEnumerator() { return list.Cast<FrameworkElement>().ToList().GetEnumerator(); }
        IEnumerator IEnumerable.GetEnumerator() { return GetEnumerator(); }
    }

    /// <summary>Empty spacer (WinForms "new Panel()" in rows and stacks).</summary>
    public class Panel : FrameworkElement, IFx
    {
        public bool IsDisposed { get; private set; }
        public void Dispose() { IsDisposed = true; }
        public bool Visible { get { return Visibility == Visibility.Visible; } set { this.SetVisible(value); } }
        public bool HasHeight { get { return !double.IsNaN(base.Height); } }
        public new int Height { get { return double.IsNaN(base.Height) ? 0 : (int)base.Height; } set { base.Height = value; } }
    }

    public static class Cursors
    {
        public static WI.Cursor Hand { get { return WI.Cursors.Hand; } }
        public static WI.Cursor Default { get { return null; } }
        public static WI.Cursor Arrow { get { return WI.Cursors.Arrow; } }
        public static WI.Cursor Cross { get { return WI.Cursors.Cross; } }
        public static WI.Cursor SizeWE { get { return WI.Cursors.SizeWE; } }
        public static WI.Cursor IBeam { get { return WI.Cursors.IBeam; } }
    }

    public class MouseEventArgs : EventArgs
    {
        public int X, Y, Delta, Clicks;
        public MouseButtons Button;
        public bool Handled;
        public System.Drawing.Point Location { get { return new System.Drawing.Point(X, Y); } }
    }

    /// <summary>WinForms-style tooltip holder.</summary>
    public class ToolTip : IDisposable
    {
        public void SetToolTip(FrameworkElement e, string text) { if (e != null) e.ToolTip = string.IsNullOrEmpty(text) ? null : text; }
        public void Dispose() { }
    }

    /// <summary>UI-thread timer with the WinForms surface (Interval in ms, Tick, Start/Stop/Dispose).</summary>
    public class UiTimer : IDisposable
    {
        readonly DispatcherTimer t = new DispatcherTimer(DispatcherPriority.Normal);
        public event EventHandler Tick;
        public UiTimer() { t.Tick += (s, e) => { if (Tick != null) Tick(this, e); }; t.Interval = TimeSpan.FromMilliseconds(100); }
        public int Interval { get { return (int)t.Interval.TotalMilliseconds; } set { t.Interval = TimeSpan.FromMilliseconds(Math.Max(1, value)); } }
        public bool Enabled { get { return t.IsEnabled; } set { if (value) t.Start(); else t.Stop(); } }
        public void Start() { t.Start(); }
        public void Stop() { t.Stop(); }
        public void Dispose() { t.Stop(); }
    }

    /// <summary>Text field with the WinForms TextBox surface.</summary>
    public class TextBox : WC.TextBox, IFx
    {
        public TextBox() { SetResourceReference(StyleProperty, typeof(WC.TextBox)); }
        public bool IsDisposed { get; private set; }
        public event EventHandler Disposed;
        public void Dispose() { if (IsDisposed) return; IsDisposed = true; if (Disposed != null) Disposed(this, EventArgs.Empty); }
        public bool Visible { get { return Visibility == Visibility.Visible; } set { this.SetVisible(value); } }
        public bool Enabled { get { return IsEnabled; } set { IsEnabled = value; } }
        public bool ReadOnly { get { return IsReadOnly; } set { IsReadOnly = value; } }
        public bool Multiline
        {
            get { return AcceptsReturn; }
            set { AcceptsReturn = value; if (value) { VerticalContentAlignment = VerticalAlignment.Top; TextWrapping = TextWrapping.Wrap; } }
        }
        public bool WordWrap { get { return TextWrapping == TextWrapping.Wrap; } set { TextWrapping = value ? TextWrapping.Wrap : TextWrapping.NoWrap; } }
        public ScrollBars ScrollBars { set { VerticalScrollBarVisibility = value == ScrollBars.Vertical || value == ScrollBars.Both ? WC.ScrollBarVisibility.Auto : WC.ScrollBarVisibility.Disabled; } }
        public BorderStyle BorderStyle { get; set; }
        public Font Font { set { FontFamily = value.Family; FontSize = value.Px; FontWeight = value.Weight; } }
        public new int Height { get { return (int)ActualHeight; } set { base.Height = value; } }
        public void Invalidate() { InvalidateVisual(); }
        public bool Focused { get { return IsKeyboardFocused; } }
    }

    /// <summary>Numeric field (WinForms NumericUpDown): text box, arrow keys / wheel change the value by Increment.</summary>
    public class NumericUpDown : TextBox
    {
        decimal val, min = 0, max = 100;
        bool sync;
        public int DecimalPlaces;
        public decimal Increment = 1;
        public bool ThousandsSeparator;
        public event EventHandler ValueChanged;
        public NumericUpDown()
        {
            HorizontalContentAlignment = HorizontalAlignment.Right;
            LostKeyboardFocus += (s, e) => Commit();
            KeyDown += (s, e) =>
            {
                if (e.Key == WI.Key.Enter) { Commit(); e.Handled = true; }
                else if (e.Key == WI.Key.Up) { Value = Clamp(val + Increment); e.Handled = true; }
                else if (e.Key == WI.Key.Down) { Value = Clamp(val - Increment); e.Handled = true; }
            };
            PreviewMouseWheel += (s, e) => { if (!IsKeyboardFocused) return; Value = Clamp(val + Math.Sign(e.Delta) * Increment); e.Handled = true; };
            Show();
        }
        public System.Windows.HorizontalAlignment TextAlign { set { HorizontalContentAlignment = value; } }
        public decimal Minimum { get { return min; } set { min = value; if (val < min) Value = min; } }
        public decimal Maximum { get { return max; } set { max = value; if (val > max) Value = max; } }
        decimal Clamp(decimal v) { return Math.Max(min, Math.Min(max, v)); }
        public decimal Value
        {
            get { return val; }
            set { var v = Clamp(Math.Round(value, DecimalPlaces)); bool ch = v != val; val = v; Show(); if (ch && ValueChanged != null) ValueChanged(this, EventArgs.Empty); }
        }
        void Show() { sync = true; Text = val.ToString((ThousandsSeparator ? "N" : "F") + DecimalPlaces, System.Globalization.CultureInfo.CurrentCulture); sync = false; }
        void Commit()
        {
            if (sync) return;
            decimal v;
            var s = (Text ?? "").Replace(" ", "").Replace(" ", "");
            if (decimal.TryParse(s, System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.CurrentCulture, out v)) Value = v; else Show();
        }
    }

    /// <summary>Builders shared by the shell and the dialogs (Segoe Fluent Icons glyphs, texts with theme brushes).</summary>
    public static class U
    {
        public static WC.TextBlock Text(string s, double size = 14, string brush = "B.Text", bool bold = false, bool wrap = true)
        {
            var t = new WC.TextBlock { Text = s ?? "", FontSize = size, TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap };
            if (!wrap) t.TextTrimming = TextTrimming.CharacterEllipsis;
            if (bold) t.FontWeight = FontWeights.SemiBold;
            t.SetResourceReference(WC.TextBlock.ForegroundProperty, brush);
            return t;
        }
        public static WC.TextBlock Icon(string glyph, double size = 16, string brush = "B.Text")
        {
            var t = new WC.TextBlock { Text = glyph, FontFamily = Fluent.Icons, FontSize = size, VerticalAlignment = VerticalAlignment.Center };
            if (brush != null) t.SetResourceReference(WC.TextBlock.ForegroundProperty, brush);
            return t;
        }
        public static object Content(string text, string glyph, double iconSize = 14)
        {
            if (string.IsNullOrEmpty(glyph)) return new WC.TextBlock { Text = text ?? "", TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
            var sp = new WC.StackPanel { Orientation = WC.Orientation.Horizontal };
            var ic = Icon(glyph, iconSize, null);
            sp.Children.Add(ic);
            if (!string.IsNullOrEmpty(text))
            {
                ic.Margin = new Thickness(0, 1, 8, 0);
                sp.Children.Add(new WC.TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
            }
            return sp;
        }
        public static T M<T>(T e, double l, double t, double r, double b) where T : FrameworkElement { e.Margin = new Thickness(l, t, r, b); return e; }
    }
}
