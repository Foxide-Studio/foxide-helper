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
using WM = System.Windows.Media;
using WI = System.Windows.Input;

namespace FoxideDisk
{
    // ---------- Base of the drawn views ----------
    /// <summary>
    /// A view drawn in code (charts, tables, disk cards). WinForms-shaped: OnPaint(PaintEventArgs) with a GDI-like Graphics,
    /// OnMouseDown(MouseEventArgs), Click, Width/Height in pixels, Invalidate(); underneath it is a WPF FrameworkElement.
    /// </summary>
    public class FxControl : W.FrameworkElement, IThemed, IFx
    {
        string text = "";
        bool hoverIn, downIn;

        public FxControl()
        {
            SnapsToDevicePixels = true;
            UseLayoutRounding = true;
            IsEnabledChanged += (s, e) => { OnEnabledChanged(EventArgs.Empty); InvalidateVisual(); };
        }

        public string Text { get { return text; } set { value = value ?? ""; if (text == value) return; text = value; OnTextChanged(EventArgs.Empty); } }
        protected virtual void OnTextChanged(EventArgs e) { Invalidate(); }
        public Font Font { get; set; }
        public object Tag2;

        public new int Width { get { return (int)Math.Round(ActualWidth); } set { base.Width = value; } }
        public new int Height { get { return (int)Math.Round(ActualHeight > 0 ? ActualHeight : (double.IsNaN(base.Height) ? 0 : base.Height)); } set { base.Height = value; } }
        public Rectangle ClientRectangle { get { return new Rectangle(0, 0, Width, Height); } }
        public Size ClientSize { get { return new Size(Width, Height); } }
        public bool Visible { get { return Visibility == W.Visibility.Visible; } set { this.SetVisible(value); } }
        public bool Enabled { get { return IsEnabled; } set { IsEnabled = value; } }
        public bool Focused { get { return IsKeyboardFocused; } }
        public bool ShowFocusCues { get { return IsKeyboardFocused; } }
        public bool TabStop { get { return Focusable; } set { Focusable = value; } }
        public bool Capture { get { return IsMouseCaptured; } set { if (value) CaptureMouse(); else ReleaseMouseCapture(); } }
        protected void SetStyle(ControlStyles s, bool on) { if ((s & ControlStyles.Selectable) != 0) Focusable = on; }
        /// <summary>Colour under the view: card surface inside a card, the page layer otherwise.</summary>
        public Color BackColor { get { return Theme.BackOf(this); } set { } }

        public virtual void ApplyTheme() { InvalidateVisual(); }
        public void Invalidate() { InvalidateVisual(); if (this is IAutoHeight) InvalidateMeasure(); }
        public void PerformLayout() { InvalidateMeasure(); }

        // ---- lifetime
        public bool IsDisposed { get; private set; }
        public event EventHandler Disposed;
        public void Dispose() { if (IsDisposed) return; IsDisposed = true; Dispose(true); if (Disposed != null) Disposed(this, EventArgs.Empty); }
        protected virtual void Dispose(bool disposing) { }

        // ---- layout: fixed Height, or HeightFor(width) for IAutoHeight views
        protected override W.Size MeasureOverride(W.Size avail)
        {
            var ah = this as IAutoHeight;
            double w = double.IsInfinity(avail.Width) ? 0 : avail.Width;
            if (ah != null) return new W.Size(w, Math.Max(0, ah.HeightFor((int)Math.Floor(w))));
            return new W.Size(w, double.IsNaN(base.Height) ? 0 : base.Height);
        }

        // ---- painting
        protected override void OnRender(WM.DrawingContext dc)
        {
            dc.DrawRectangle(WM.Brushes.Transparent, null, new W.Rect(0, 0, ActualWidth, ActualHeight));   // whole area hit-testable
            try { TextRenderer.PixelsPerDip = WM.VisualTreeHelper.GetDpi(this).PixelsPerDip; } catch { }
            var g = new Graphics(dc, ActualWidth, ActualHeight);
            try { OnPaint(new PaintEventArgs(g, ClientRectangle)); }
            finally { g.End(); }
        }
        protected virtual void OnPaint(PaintEventArgs e) { }
        protected static Graphics Prep(PaintEventArgs e) { return e.Graphics; }
        protected static void DrawT(Graphics g, string s, Font f, Rectangle r, Color c, TextFormatFlags flags) { g.Text(s, f, r, c, flags); }
        protected static void DrawT(Graphics g, string s, Font f, RectangleF r, Color c, TextFormatFlags flags) { g.Text(s, f, r, c, flags); }
        protected const TextFormatFlags LeftMid = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine;
        protected const TextFormatFlags CenterMid = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine;
        protected const TextFormatFlags RightMid = TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine;

        // ---- WinForms-shaped input
        public event EventHandler Click;
        public event EventHandler<MouseEventArgs> MouseClick;
        protected virtual void OnClick(EventArgs e) { if (Click != null) Click(this, e); }
        protected virtual void OnMouseClick(MouseEventArgs e) { if (MouseClick != null) MouseClick(this, e); }
        protected virtual void OnMouseDown(MouseEventArgs e) { }
        protected virtual void OnMouseUp(MouseEventArgs e) { }
        protected virtual void OnMouseMove(MouseEventArgs e) { }
        protected virtual void OnMouseDoubleClick(MouseEventArgs e) { }
        protected virtual void OnMouseWheel(MouseEventArgs e) { }
        protected virtual void OnMouseEnter(EventArgs e) { }
        protected virtual void OnMouseLeave(EventArgs e) { }
        protected virtual void OnEnabledChanged(EventArgs e) { }

        MouseEventArgs Args(WI.MouseEventArgs e, MouseButtons b)
        {
            var p = e.GetPosition(this);
            return new MouseEventArgs { X = (int)Math.Floor(p.X), Y = (int)Math.Floor(p.Y), Button = b };
        }
        static MouseButtons Btn(WI.MouseButton b) { return b == WI.MouseButton.Left ? MouseButtons.Left : b == WI.MouseButton.Right ? MouseButtons.Right : b == WI.MouseButton.Middle ? MouseButtons.Middle : b == WI.MouseButton.XButton1 ? MouseButtons.XButton1 : b == WI.MouseButton.XButton2 ? MouseButtons.XButton2 : MouseButtons.None; }

        protected override void OnMouseDown(WI.MouseButtonEventArgs e)
        {
            base.OnMouseDown(e);
            if (!IsEnabled) return;
            var a = Args(e, Btn(e.ChangedButton)); a.Clicks = e.ClickCount;
            if (Focusable) Focus();
            OnMouseDown(a);
            if (e.ChangedButton == WI.MouseButton.Left && e.ClickCount == 2) OnMouseDoubleClick(a);
            downIn = true;
            if (a.Handled) e.Handled = true;
        }
        protected override void OnMouseUp(WI.MouseButtonEventArgs e)
        {
            base.OnMouseUp(e);
            var a = Args(e, Btn(e.ChangedButton));
            OnMouseUp(a);
            bool inside = a.X >= 0 && a.Y >= 0 && a.X < ActualWidth && a.Y < ActualHeight;
            if (downIn && inside && IsEnabled)
            {
                OnMouseClick(a);
                if (e.ChangedButton == WI.MouseButton.Left) OnClick(EventArgs.Empty);
            }
            downIn = false;
        }
        protected override void OnMouseMove(WI.MouseEventArgs e)
        {
            base.OnMouseMove(e);
            OnMouseMove(Args(e, e.LeftButton == WI.MouseButtonState.Pressed ? MouseButtons.Left : MouseButtons.None));
        }
        protected override void OnMouseEnter(WI.MouseEventArgs e) { base.OnMouseEnter(e); hoverIn = true; OnMouseEnter(EventArgs.Empty); }
        protected override void OnMouseLeave(WI.MouseEventArgs e) { base.OnMouseLeave(e); hoverIn = false; downIn = false; OnMouseLeave(EventArgs.Empty); }
        protected override void OnMouseWheel(WI.MouseWheelEventArgs e)
        {
            base.OnMouseWheel(e);
            var a = Args(e, MouseButtons.None); a.Delta = e.Delta;
            OnMouseWheel(a);
            if (a.Handled) e.Handled = true;
        }
        protected bool Hovered { get { return hoverIn; } }
    }

    // ---------- Layout containers ----------
    /// <summary>Vertical stack: Pad around, Gap between visible children. Card = group in the style of iOS settings: the title (and a button)
    /// stand above the card, the explanation below it. Lines = rows of at least 46 px separated by hairlines.</summary>
    public class Stack : WC.Panel, IThemed, IAutoHeight, IFx
    {
        public int Pad = 0, Gap = 10;
        public bool Card, Scrolls, Lines;
        public Func<Color> Bg;
        public readonly CtlList Controls;
        public event EventHandler<ControlEventArgs> ControlAdded;

        WC.DockPanel head; WC.TextBlock headText; W.FrameworkElement headRight; WC.TextBlock foot;
        double cardTop, cardH;

        /// <summary>Lines mode: the element takes the whole width of the card (rows that are buttons).</summary>
        public static readonly W.DependencyProperty FlushProperty = W.DependencyProperty.RegisterAttached("Flush", typeof(bool), typeof(Stack), new W.PropertyMetadata(false));

        public Stack()
        {
            Controls = new CtlList(Children, c => { if (ControlAdded != null) ControlAdded(this, new ControlEventArgs(c)); });
            UseLayoutRounding = true;
        }

        // ---- title and explanation: visual children outside of Controls
        W.FrameworkElement[] Extra { get { return head != null && foot != null ? new W.FrameworkElement[] { head, foot } : head != null ? new W.FrameworkElement[] { head } : foot != null ? new W.FrameworkElement[] { foot } : new W.FrameworkElement[0]; } }
        protected override int VisualChildrenCount { get { return base.VisualChildrenCount + (head != null ? 1 : 0) + (foot != null ? 1 : 0); } }
        protected override WM.Visual GetVisualChild(int index) { int n = base.VisualChildrenCount; return index < n ? base.GetVisualChild(index) : Extra[index - n]; }

        /// <summary>The title and the explanation must be listed here as well: a change of the palette travels down the logical tree.</summary>
        protected override System.Collections.IEnumerator LogicalChildren
        {
            get
            {
                var all = new List<object>(Extra);
                var own = base.LogicalChildren;
                while (own != null && own.MoveNext()) all.Add(own.Current);
                return all.GetEnumerator();
            }
        }

        WC.DockPanel Head
        {
            get
            {
                if (head != null) return head;
                head = new WC.DockPanel { Margin = new W.Thickness(14, 0, 4, 7) };
                headText = U.Text("", 13, "B.Text", true);
                headText.VerticalAlignment = W.VerticalAlignment.Center;
                head.Children.Add(headText);
                AddVisualChild(head); AddLogicalChild(head);
                InvalidateMeasure();
                return head;
            }
        }
        /// <summary>Title above the card.</summary>
        public string Title
        {
            get { return headText != null ? headText.Text : ""; }
            set { var h = Head; headText.Text = value ?? ""; }
        }
        /// <summary>Button (or a row of them) at the right end of the title.</summary>
        public W.FrameworkElement HeadRight
        {
            get { return headRight; }
            set
            {
                var h = Head;
                if (headRight != null) h.Children.Remove(headRight);
                headRight = value;
                if (value == null) return;
                value.VerticalAlignment = W.VerticalAlignment.Center;
                value.Margin = new W.Thickness(12, 0, 0, 0);
                WC.DockPanel.SetDock(value, WC.Dock.Right);
                h.Children.Insert(0, value);
            }
        }
        /// <summary>The whole title acts as a button (folded cards).</summary>
        public void HeadClick(Action click)
        {
            var h = Head;
            h.Background = WM.Brushes.Transparent; h.Cursor = WI.Cursors.Hand;
            h.MouseLeftButtonUp += (s, e) => { if (!e.Handled) click(); };
        }

        /// <summary>Explanation under the card.</summary>
        public string Foot
        {
            get { return foot != null ? foot.Text : ""; }
            set
            {
                if (foot == null)
                {
                    if (string.IsNullOrEmpty(value)) return;
                    foot = U.Text("", 12, "B.Text2"); foot.LineHeight = 17; foot.MaxWidth = 900;
                    foot.HorizontalAlignment = W.HorizontalAlignment.Left; foot.Margin = new W.Thickness(14, 7, 14, 0);
                    AddVisualChild(foot); AddLogicalChild(foot);
                }
                foot.Text = value ?? "";
                foot.Visibility = string.IsNullOrEmpty(value) ? W.Visibility.Collapsed : W.Visibility.Visible;
                InvalidateMeasure();
            }
        }

        public bool AutoScrollEnabled { set { Scrolls = value; } }
        public bool Visible { get { return Visibility == W.Visibility.Visible; } set { this.SetVisible(value); } }
        public bool Enabled { get { return IsEnabled; } set { IsEnabled = value; } }
        public void ApplyTheme() { InvalidateVisual(); }
        public void Invalidate() { InvalidateVisual(); }
        public void PerformLayout() { InvalidateMeasure(); }

        public bool IsDisposed { get; private set; }
        public event EventHandler Disposed;
        public void Dispose()
        {
            if (IsDisposed) return;
            IsDisposed = true;
            foreach (var c in Controls.ToList()) Life.DisposeTree(c);
            if (Disposed != null) Disposed(this, EventArgs.Empty);
        }

        public int HeightFor(int width)
        {
            Measure(new W.Size(Math.Max(1, width), double.PositiveInfinity));
            return (int)Math.Ceiling(DesiredSize.Height);
        }

        const double LineX = 14, LineY = 7, LineMin = 46;
        static bool Flush(W.UIElement c) { return (bool)c.GetValue(FlushProperty); }
        static double LineH(W.UIElement c) { return Flush(c) ? c.DesiredSize.Height : Math.Max(LineMin, c.DesiredSize.Height + LineY * 2); }

        protected override W.Size MeasureOverride(W.Size avail)
        {
            double pad = Lines ? 0 : Pad, gap = Lines ? 1 : Gap;
            double w = double.IsInfinity(avail.Width) ? double.PositiveInfinity : Math.Max(0, avail.Width - pad * 2);
            double y = pad, maxW = 0; int n = 0;
            foreach (W.UIElement c in Children)
            {
                if (c.Visibility == W.Visibility.Collapsed) continue;
                c.Measure(new W.Size(Lines && !Flush(c) ? Math.Max(0, w - LineX * 2) : w, double.PositiveInfinity));
                y += (Lines ? LineH(c) : c.DesiredSize.Height) + gap; n++;
                maxW = Math.Max(maxW, c.DesiredSize.Width);
            }
            if (n > 0) y -= gap;
            y = n > 0 ? y + pad : 0;      // a folded card is its title only
            foreach (var x in Extra) { x.Measure(new W.Size(avail.Width, double.PositiveInfinity)); y += x.DesiredSize.Height; }
            return new W.Size(double.IsInfinity(avail.Width) ? maxW + pad * 2 : avail.Width, y);
        }

        readonly List<double> seps = new List<double>();
        protected override W.Size ArrangeOverride(W.Size fin)
        {
            double pad = Lines ? 0 : Pad, gap = Lines ? 1 : Gap, w = Math.Max(0, fin.Width - pad * 2);
            cardTop = head != null ? head.DesiredSize.Height : 0;
            cardH = Math.Max(0, fin.Height - cardTop - (foot != null ? foot.DesiredSize.Height : 0));
            if (head != null) head.Arrange(new W.Rect(0, 0, fin.Width, cardTop));
            if (foot != null) foot.Arrange(new W.Rect(0, cardTop + cardH, fin.Width, foot.DesiredSize.Height));
            double y = cardTop + pad;
            seps.Clear();
            foreach (W.UIElement c in Children)
            {
                if (c.Visibility == W.Visibility.Collapsed) continue;
                if (Lines)
                {
                    double h = LineH(c);
                    if (y > cardTop) seps.Add(y - 1);
                    if (Flush(c))
                    {
                        c.Arrange(new W.Rect(0, y, w, h));
                        c.Clip = new WM.RectangleGeometry(new W.Rect(0, cardTop - y, w, cardH), 12, 12);   // hover follows the corners of the card
                    }
                    else c.Arrange(new W.Rect(LineX, y + Math.Round((h - c.DesiredSize.Height) / 2), Math.Max(0, w - LineX * 2), c.DesiredSize.Height));
                    y += h + gap;
                }
                else { double h = c.DesiredSize.Height; c.Arrange(new W.Rect(pad, y, w, h)); y += h + gap; }
            }
            InvalidateVisual();
            return fin;
        }

        protected override void OnRender(WM.DrawingContext dc)
        {
            if (Card)
            {
                dc.DrawRoundedRectangle(Theme.P.Surface.Brush(), null, new W.Rect(0, cardTop, ActualWidth, cardH), 12, 12);
                foreach (var y in seps) dc.DrawRectangle(Theme.P.Border.Brush(), null, new W.Rect(LineX, y, Math.Max(0, ActualWidth - LineX), 1));
            }
            else if (Bg != null) dc.DrawRectangle(Bg().Brush(), null, new W.Rect(0, 0, ActualWidth, ActualHeight));
        }

        public void ClearAll()
        {
            var list = Controls.ToList();
            Children.Clear();
            foreach (var c in list) Life.DisposeTree(c);
        }
    }

    public class ControlEventArgs : EventArgs { public readonly Control Control; public ControlEventArgs(Control c) { Control = c; } }

    /// <summary>Horizontal row. Width per child in px, -1 = fill. Buttons wider than 40 px size to their content.</summary>
    public class Row : WC.Panel, IThemed, IAutoHeight, IFx
    {
        public int Gap = 8;
        public new int MinHeight = 34;
        readonly Dictionary<W.UIElement, int> widths = new Dictionary<W.UIElement, int>();
        readonly Dictionary<W.UIElement, double> laid = new Dictionary<W.UIElement, double>();
        public readonly CtlList Controls;
        public Row() { Controls = new CtlList(Children, null); }

        public Row Add(W.UIElement c, int widthDp)
        {
            widths[c] = widthDp;
            Controls.Add(c);
            return this;
        }
        public bool Visible { get { return Visibility == W.Visibility.Visible; } set { this.SetVisible(value); } }
        public bool Enabled { get { return IsEnabled; } set { IsEnabled = value; } }
        public void ApplyTheme() { }
        public void PerformLayout() { InvalidateMeasure(); }
        public bool IsDisposed { get; private set; }
        public event EventHandler Disposed;
        public void Dispose()
        {
            if (IsDisposed) return;
            IsDisposed = true;
            foreach (var c in Controls.ToList()) Life.DisposeTree(c);
            if (Disposed != null) Disposed(this, EventArgs.Empty);
        }

        static bool IsSpacer(W.UIElement c) { var p = c as Ui.Panel; return p != null && !p.HasHeight; }
        bool Auto(W.UIElement c, int spec)
        {
            var fb = c as FlatButton;
            if (fb != null) return spec > 0 && !fb.IconOnly && !string.IsNullOrEmpty(fb.Text);   // buttons size to their label
            return spec > 40 && c is Toggle;
        }

        public int HeightFor(int width)
        {
            Measure(new W.Size(Math.Max(1, width), double.PositiveInfinity));
            return (int)Math.Ceiling(DesiredSize.Height);
        }

        protected override W.Size MeasureOverride(W.Size avail)
        {
            var vis = Children.Cast<W.UIElement>().Where(c => c.Visibility != W.Visibility.Collapsed).ToList();
            double total = avail.Width, fixedSum = 0; int fills = 0;
            laid.Clear();
            foreach (var c in vis)
            {
                int spec; widths.TryGetValue(c, out spec);
                if (spec < 0) { fills++; continue; }
                double w;
                if (Auto(c, spec)) { c.Measure(new W.Size(double.PositiveInfinity, double.PositiveInfinity)); w = Math.Ceiling(c.DesiredSize.Width); }
                else w = spec;
                laid[c] = w; fixedSum += w;
            }
            double gaps = Gap * Math.Max(0, vis.Count - 1);
            double rest = double.IsInfinity(total) ? 200 * fills : Math.Max(0, total - fixedSum - gaps);
            double h = MinHeight;
            foreach (var c in vis)
            {
                if (!laid.ContainsKey(c)) laid[c] = fills > 0 ? Math.Floor(rest / fills) : 0;
                int sp; widths.TryGetValue(c, out sp);
                // auto-sized children keep an unbounded constraint, so a later growth of their content reaches this row
                if (Auto(c, sp)) c.Measure(new W.Size(double.PositiveInfinity, double.PositiveInfinity));
                else c.Measure(new W.Size(laid[c], double.PositiveInfinity));
                if (!IsSpacer(c)) h = Math.Max(h, c.DesiredSize.Height);
            }
            return new W.Size(double.IsInfinity(total) ? fixedSum + gaps + rest : total, h);
        }

        protected override W.Size ArrangeOverride(W.Size fin)
        {
            double x = 0;
            foreach (W.UIElement c in Children)
            {
                if (c.Visibility == W.Visibility.Collapsed) continue;
                double w; if (!laid.TryGetValue(c, out w)) w = 0;
                double h = Math.Min(fin.Height, c.DesiredSize.Height);
                c.Arrange(new W.Rect(x, Math.Round((fin.Height - h) / 2), w, h));
                x += w + Gap;
            }
            return fin;
        }
    }

    /// <summary>Uniform grid of tiles: as many columns of at least MinTile px as fit.</summary>
    public class TileGrid : WC.Panel, IThemed, IAutoHeight, IFx
    {
        public int MinTile = 180, TileH = 96, Gap = 8;
        public readonly CtlList Controls;
        public TileGrid() { Controls = new CtlList(Children, null); }
        public bool Visible { get { return Visibility == W.Visibility.Visible; } set { this.SetVisible(value); } }
        public void ApplyTheme() { }
        public bool IsDisposed { get; private set; }
        public void Dispose() { if (IsDisposed) return; IsDisposed = true; foreach (var c in Controls.ToList()) Life.DisposeTree(c); }

        int Cols(double w) { return Math.Max(1, Math.Min(Math.Max(1, Children.Count), (int)((w + Gap) / (MinTile + Gap)))); }
        public int HeightFor(int width)
        {
            int n = Children.Count; if (n == 0) return 0;
            int cols = Cols(width), rows = (n + cols - 1) / cols;
            return rows * TileH + (rows - 1) * Gap;
        }
        protected override W.Size MeasureOverride(W.Size avail)
        {
            double w = double.IsInfinity(avail.Width) ? MinTile * 3 : avail.Width;
            int cols = Cols(w);
            double tw = (w - Gap * (cols - 1)) / cols;
            foreach (W.UIElement c in Children) { var fe = c as W.FrameworkElement; if (fe != null && fe.Height != TileH) fe.Height = TileH; c.Measure(new W.Size(tw, TileH)); }
            return new W.Size(w, HeightFor((int)w));
        }
        protected override W.Size ArrangeOverride(W.Size fin)
        {
            int n = Children.Count; if (n == 0) return fin;
            int cols = Cols(fin.Width);
            double tw = (fin.Width - Gap * (cols - 1)) / cols;
            for (int i = 0; i < n; i++) Children[i].Arrange(new W.Rect((i % cols) * (tw + Gap), (i / cols) * (TileH + Gap), tw, TileH));
            return fin;
        }
    }

    // ---------- Text ----------
    public enum TStyle { Body, Muted, Small, Bold, Section, Title, Subtitle, Mono }

    /// <summary>Text: Title 20 bold, Section and Bold 14 semibold, Body 14, Muted 13 / Small 12 in the secondary colour.</summary>
    public class TextBlock : WC.TextBlock, IFx, IAutoHeight
    {
        TStyle style;
        Func<Color> colorFn;
        bool single;

        public TextBlock(string text, TStyle style = TStyle.Body)
        {
            Text = text ?? "";
            Style = style;
        }

        public new TStyle Style
        {
            get { return style; }
            set
            {
                style = value;
                switch (value)
                {
                    case TStyle.Small: FontSize = 12; break;
                    case TStyle.Muted: FontSize = 13; break;
                    case TStyle.Bold: FontSize = 14; FontWeight = W.FontWeights.SemiBold; break;
                    case TStyle.Section: FontSize = 14; FontWeight = W.FontWeights.SemiBold; break;
                    case TStyle.Title: FontSize = 20; FontWeight = W.FontWeights.Bold; FontFamily = Fluent.Display; break;
                    case TStyle.Subtitle: FontSize = 14; break;
                    case TStyle.Mono: FontSize = 13; FontFamily = Fluent.Mono; break;
                    default: FontSize = 14; break;
                }
                if (style != TStyle.Title && style != TStyle.Mono) FontFamily = Fluent.Ui;
                if (style != TStyle.Bold && style != TStyle.Section && style != TStyle.Title) FontWeight = W.FontWeights.Normal;
                Recolor();
                TextWrapping = single ? W.TextWrapping.NoWrap : W.TextWrapping.Wrap;
            }
        }
        public Func<Color> ColorFn { get { return colorFn; } set { colorFn = value; Recolor(); } }
        public bool Single
        {
            get { return single; }
            set { single = value; TextWrapping = value ? W.TextWrapping.NoWrap : W.TextWrapping.Wrap; TextTrimming = value ? W.TextTrimming.CharacterEllipsis : W.TextTrimming.None; }
        }
        void Recolor()
        {
            if (colorFn != null) { Foreground = colorFn().Brush(); return; }
            SetResourceReference(ForegroundProperty, style == TStyle.Muted || style == TStyle.Small || style == TStyle.Subtitle ? "B.Text2" : "B.Text");
        }
        public new string Text { get { return base.Text; } set { base.Text = value ?? ""; } }
        public bool Visible { get { return Visibility == W.Visibility.Visible; } set { this.SetVisible(value); } }
        public bool Enabled { get { return IsEnabled; } set { IsEnabled = value; } }
        public void Invalidate() { Recolor(); }
        public object Tag2;
        public int HeightFor(int width) { Measure(new W.Size(Math.Max(1, width), double.PositiveInfinity)); return (int)Math.Ceiling(DesiredSize.Height); }
        public bool IsDisposed { get; private set; }
        public event EventHandler Disposed;
        public void Dispose() { if (IsDisposed) return; IsDisposed = true; if (Disposed != null) Disposed(this, EventArgs.Empty); }
    }

    // ---------- Buttons ----------
    public enum BtnKind { Primary, Secondary, Danger, Ghost }

    /// <summary>Button: Primary = accent (one per screen), Secondary = standard, Ghost = without a background, Danger = red.</summary>
    public class FlatButton : WC.Button, IFx
    {
        BtnKind kind;
        string text, glyph;
        bool iconOnly;

        public FlatButton(string text, BtnKind kind, string glyph = null)
        {
            this.text = text ?? ""; this.glyph = glyph; Kind = kind;
            Build();
        }

        public BtnKind Kind
        {
            get { return kind; }
            set
            {
                kind = value;
                string key = value == BtnKind.Primary ? "Accent" : value == BtnKind.Danger ? "Danger" : value == BtnKind.Ghost ? "Subtle" : null;
                if (key == null) SetResourceReference(StyleProperty, typeof(WC.Button)); else Style = Fluent.St(key);
                if (value == BtnKind.Ghost && text.Length > 0) { Width = double.NaN; Padding = new W.Thickness(10, 0, 10, 0); }
                Build();
            }
        }
        public string Text { get { return text; } set { text = value ?? ""; Build(); } }
        public string Glyph { get { return glyph; } set { glyph = value; Build(); } }
        public bool IconOnly { get { return iconOnly; } set { iconOnly = value; Build(); } }
        public bool Visible { get { return Visibility == W.Visibility.Visible; } set { this.SetVisible(value); } }
        public bool Enabled { get { return IsEnabled; } set { IsEnabled = value; } }
        public void Invalidate() { InvalidateVisual(); }
        public bool IsDisposed { get; private set; }
        public event EventHandler Disposed;
        public void Dispose() { if (IsDisposed) return; IsDisposed = true; if (Disposed != null) Disposed(this, EventArgs.Empty); }

        public int PreferredWidth()
        {
            Measure(new W.Size(double.PositiveInfinity, double.PositiveInfinity));
            return (int)Math.Ceiling(DesiredSize.Width);
        }

        void Build()
        {
            Content = U.Content(iconOnly ? null : text, glyph, string.IsNullOrEmpty(text) || iconOnly ? 15 : 14);
            if (string.IsNullOrEmpty(text) && !string.IsNullOrEmpty(glyph)) { Padding = new W.Thickness(8, 0, 8, 0); MinWidth = 32; }
        }
    }

    // ---------- Toggle switch ----------
    /// <summary>Switch row: the label on the left, the switch at the right edge.</summary>
    public class Toggle : WC.CheckBox, IFx
    {
        public string Hint;
        public event EventHandler CheckedChanged;
        bool quiet;
        public Toggle(string text, bool value)
        {
            Style = Fluent.St("SwitchRow");
            quiet = true; IsChecked = value; quiet = false;
            Text = text;
            MinHeight = 32;
            VerticalContentAlignment = W.VerticalAlignment.Center;
        }
        public new bool Checked { get { return IsChecked == true; } set { IsChecked = value; } }
        readonly WC.StackPanel box = new WC.StackPanel { VerticalAlignment = W.VerticalAlignment.Center };
        readonly WC.TextBlock label = new WC.TextBlock { TextWrapping = W.TextWrapping.Wrap };
        WC.TextBlock note;
        public string Text { get { return label.Text; } set { label.Text = value ?? ""; System.Windows.Automation.AutomationProperties.SetName(this, value ?? ""); if (Content == null) { box.Children.Add(label); Content = box; } } }
        /// <summary>Second line in the secondary colour: a state or a short explanation.</summary>
        public string Note
        {
            get { return note != null ? note.Text : ""; }
            set
            {
                if (note == null) { note = U.M(U.Text("", 12, "B.Text2"), 0, 1, 0, 0); box.Children.Add(note); }
                note.Text = value ?? ""; note.Visibility = string.IsNullOrEmpty(value) ? W.Visibility.Collapsed : W.Visibility.Visible;
            }
        }
        protected override void OnChecked(W.RoutedEventArgs e) { base.OnChecked(e); if (!quiet && CheckedChanged != null) CheckedChanged(this, EventArgs.Empty); }
        protected override void OnUnchecked(W.RoutedEventArgs e) { base.OnUnchecked(e); if (!quiet && CheckedChanged != null) CheckedChanged(this, EventArgs.Empty); }
        public bool Visible { get { return Visibility == W.Visibility.Visible; } set { this.SetVisible(value); } }
        public bool Enabled { get { return IsEnabled; } set { IsEnabled = value; } }
        public void Invalidate() { InvalidateVisual(); }
        public bool IsDisposed { get; private set; }
        public void Dispose() { IsDisposed = true; }
    }

    /// <summary>Label on the left, a control of its own width on the right; the control moves under the label when there is no room.</summary>
    public class FitPanel : WC.Panel
    {
        bool under;
        protected override W.Size MeasureOverride(W.Size a)
        {
            var l = Children[0]; var c = Children[1];
            double w = double.IsInfinity(a.Width) ? 600 : a.Width;
            c.Measure(new W.Size(double.PositiveInfinity, double.PositiveInfinity)); l.Measure(new W.Size(double.PositiveInfinity, double.PositiveInfinity));
            under = l.DesiredSize.Width + 16 + c.DesiredSize.Width > w;
            if (!under) return new W.Size(w, Math.Max(l.DesiredSize.Height, c.DesiredSize.Height));
            l.Measure(new W.Size(w, double.PositiveInfinity)); c.Measure(new W.Size(w, double.PositiveInfinity));
            return new W.Size(w, l.DesiredSize.Height + 8 + c.DesiredSize.Height);
        }
        protected override W.Size ArrangeOverride(W.Size f)
        {
            var l = Children[0]; var c = Children[1];
            if (under) { l.Arrange(new W.Rect(0, 0, f.Width, l.DesiredSize.Height)); c.Arrange(new W.Rect(0, l.DesiredSize.Height + 8, Math.Min(f.Width, c.DesiredSize.Width), c.DesiredSize.Height)); return f; }
            l.Arrange(new W.Rect(0, 0, l.DesiredSize.Width, f.Height));
            c.Arrange(new W.Rect(f.Width - c.DesiredSize.Width, 0, c.DesiredSize.Width, f.Height));
            return f;
        }
    }

    // ---------- Slider ----------
    /// <summary>Fluent slider with integer (long) values and a Step.</summary>
    public class Slider : WC.Slider, IFx
    {
        long step = 1;
        bool quiet;
        public new event EventHandler ValueChanged;
        public Slider()
        {
            Style = Fluent.St("FxSlider");
            IsMoveToPointEnabled = true;
            MinHeight = 28;
            VerticalAlignment = W.VerticalAlignment.Center;
        }
        public long Step { get { return step; } set { step = Math.Max(1, value); TickFrequency = step; IsSnapToTickEnabled = step > 1; SmallChange = step; LargeChange = step * 10; } }
        public new long Minimum { get { return (long)base.Minimum; } set { base.Minimum = value; if (base.Maximum < value) base.Maximum = value; } }
        public new long Maximum { get { return (long)base.Maximum; } set { base.Maximum = Math.Max(base.Minimum, value); } }
        public new long Value { get { return (long)Math.Round(base.Value); } set { base.Value = Math.Max(base.Minimum, Math.Min(base.Maximum, value)); } }
        /// <summary>Sets the position without raising ValueChanged (for syncing from another input).</summary>
        public void SetSilently(long v) { quiet = true; try { base.Value = Math.Max(base.Minimum, Math.Min(base.Maximum, v)); } finally { quiet = false; } }
        protected override void OnValueChanged(double oldValue, double newValue)
        {
            base.OnValueChanged(oldValue, newValue);
            if (!quiet && ValueChanged != null && Math.Round(oldValue) != Math.Round(newValue)) ValueChanged(this, EventArgs.Empty);
        }
        public bool Visible { get { return Visibility == W.Visibility.Visible; } set { this.SetVisible(value); } }
        public bool Enabled { get { return IsEnabled; } set { IsEnabled = value; } }
        public void Invalidate() { }
        public bool IsDisposed { get; private set; }
        public void Dispose() { IsDisposed = true; }
    }

    // ---------- Combo ----------
    /// <summary>Fluent drop-down list with the WinForms ComboBox surface (Items.Add/AddRange, SelectedIndexChanged…).</summary>
    public class ThemedCombo : WC.ComboBox, IFx
    {
        public new readonly ComboItems Items;
        public event EventHandler SelectedIndexChanged;
        public ThemedCombo(params string[] items)
        {
            Items = new ComboItems(this, base.Items);
            SetResourceReference(StyleProperty, typeof(WC.ComboBox));
            foreach (var s in items) base.Items.Add(s);
            MinHeight = 32;
            VerticalAlignment = W.VerticalAlignment.Center;
        }
        protected override void OnSelectionChanged(WC.SelectionChangedEventArgs e)
        {
            base.OnSelectionChanged(e);
            if (SelectedIndexChanged != null) SelectedIndexChanged(this, EventArgs.Empty);
        }
        public bool DroppedDown { get { return IsDropDownOpen; } set { IsDropDownOpen = value; } }
        public void BeginUpdate() { }
        public void EndUpdate() { }
        public bool Visible { get { return Visibility == W.Visibility.Visible; } set { this.SetVisible(value); } }
        public bool Enabled { get { return IsEnabled; } set { IsEnabled = value; } }
        public void Invalidate() { }
        public bool IsDisposed { get; private set; }
        public void Dispose() { IsDisposed = true; }
        public Font Font { set { } }

        public class ComboItems : IEnumerable<object>
        {
            readonly WC.ComboBox owner;
            readonly WC.ItemCollection c;
            public ComboItems(WC.ComboBox owner, WC.ItemCollection c) { this.owner = owner; this.c = c; }
            public int Count { get { return c.Count; } }
            public object this[int i]
            {
                get { return c[i]; }
                set
                {   // WPF drops the selection when the selected item is replaced
                    bool selected = owner.SelectedIndex == i;
                    c[i] = value;
                    if (selected) owner.SelectedIndex = i;
                }
            }
            public void Add(object o) { c.Add(o); }
            public void AddRange(object[] os) { foreach (var o in os) c.Add(o); }
            public void Clear() { c.Clear(); }
            public int IndexOf(object o) { return c.IndexOf(o); }
            public bool Contains(object o) { return c.Contains(o); }
            public IEnumerator<object> GetEnumerator() { return c.Cast<object>().ToList().GetEnumerator(); }
            System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() { return GetEnumerator(); }
        }
    }

    // ---------- Visual blocks ----------
    /// <summary>Tile with a caption, a big value and a note. With Opens = true it is a button: hover, keyboard, chevron.</summary>
    public class StatTile : FxControl
    {
        string title, value, sub, glyph;
        bool opens;
        public string Title { get { return title; } set { title = value; System.Windows.Automation.AutomationProperties.SetName(this, value ?? ""); Invalidate(); } }
        public string Value { get { return value; } set { this.value = value; Invalidate(); } }
        public string Sub { get { return sub; } set { sub = value; Invalidate(); } }
        public string Glyph { get { return glyph; } set { glyph = value; Invalidate(); } }
        /// <summary>Colour of the icon tile; null = a plain grey icon.</summary>
        public string TileColor;
        Func<Color> valueColor;
        public Func<Color> ValueColor { get { return valueColor; } set { valueColor = value; Invalidate(); } }
        public StatTile(string title, string value, string sub = null, string glyph = null)
        { this.title = title; this.value = value; this.sub = sub; this.glyph = glyph; Height = 96; }

        public bool Opens
        {
            get { return opens; }
            set
            {
                opens = value; Focusable = value; Cursor = value ? Cursors.Hand : null;
                FocusVisualStyle = value ? Fluent.St("FocusVis") : null;
                System.Windows.Automation.AutomationProperties.SetName(this, title ?? "");
            }
        }
        protected override void OnKeyDown(WI.KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (opens && (e.Key == WI.Key.Enter || e.Key == WI.Key.Space)) { e.Handled = true; OnClick(EventArgs.Empty); }
        }
        protected override void OnMouseEnter(EventArgs e) { if (opens) Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { if (opens) Invalidate(); }

        public void Set(string value, string sub)
        {
            if (this.value == value && this.sub == sub) return;
            this.value = value; this.sub = sub; Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = Prep(e); var P = Theme.P;
            var bk = BackColor; bool inCard = bk.R == P.Surface.R && bk.G == P.Surface.G && bk.B == P.Surface.B;
            var bg = inCard ? P.Inset : P.Surface;
            if (opens && Hovered) bg = Theme.Over(Color.FromArgb(P.Dark ? 0x10FFFFFFu : 0x0A000000u), bg);
            Theme.FillRound(g, bg, new RectangleF(0, 0, Width, Height), inCard ? 10 : 12);
            int pad = 14, tx = pad, top = pad - 2, cw = Width - pad;
            if (glyph != null)
            {
                if (TileColor != null)
                {
                    var tr = new RectangleF(pad, pad - 2, 22, 22);
                    var c = (WM.Color)WM.ColorConverter.ConvertFromString(TileColor);
                    g.Dc.DrawRoundedRectangle(new WM.LinearGradientBrush(Fluent.Mix(c, WM.Colors.White, 0.16), c, 90), null, new W.Rect(tr.X, tr.Y, 22, 22), 5.5, 5.5);
                    TextRenderer.DrawIcon(g.Dc, Glyphs.Name(glyph) ?? "info", 14, tr, Color.White, CenterMid);
                    tx += 30; top = pad - 1;
                }
                else { DrawT(g, glyph, Theme.Glyph(10.5f), new Rectangle(pad, pad - 2, 16, 18), P.Muted, CenterMid); tx += 22; }
            }
            if (opens) { TextRenderer.DrawIcon(g.Dc, "fwd", 12, new RectangleF(Width - pad - 10, top + 3, 12, 12), P.Muted, CenterMid); cw -= 16; }
            DrawT(g, title, Theme.Small, new Rectangle(tx, top, cw - tx, 18), P.Muted, LeftMid);
            bool hasSub = !string.IsNullOrEmpty(sub);
            DrawT(g, value ?? "—", Theme.Big, new Rectangle(pad, Height - pad - 16 - 32, Width - pad * 2, 32),
                valueColor != null ? valueColor() : P.Text, LeftMid);
            if (hasSub) DrawT(g, sub, Theme.Small, new Rectangle(pad, Height - pad - 16, Width - pad * 2, 18), P.Muted, LeftMid);
        }
    }

    public enum BannerKind { Info, Success, Warning, Danger }

    /// <summary>Message on a page: tinted background, status icon, bold title and text.</summary>
    public class Banner : FxControl, IAutoHeight
    {
        BannerKind kind; string title, body, glyph;
        public BannerKind Kind { get { return kind; } set { kind = value; Invalidate(); } }
        public string Title { get { return title; } set { title = value; Invalidate(); } }
        public string Body { get { return body; } set { body = value; Invalidate(); } }
        public string Glyph { get { return glyph; } set { glyph = value; Invalidate(); } }
        public Banner(BannerKind kind, string title, string body, string glyph = null)
        { this.kind = kind; this.title = title; this.body = body; this.glyph = glyph; }

        Color KC
        {
            get
            {
                switch (kind)
                {
                    case BannerKind.Success: return Theme.P.Success;
                    case BannerKind.Warning: return Theme.P.Warning;
                    case BannerKind.Danger: return Theme.P.Danger;
                    default: return Theme.P.AccentHover;
                }
            }
        }
        Color Bg
        {
            get
            {
                string key = kind == BannerKind.Success ? "B.OkBg" : kind == BannerKind.Warning ? "B.WarnBg" : kind == BannerKind.Danger ? "B.BadBg" : "B.InfoBg";
                var b = Fluent.Br(key) as WM.SolidColorBrush;
                return b != null ? Theme.Over(b.Color, Theme.P.ListBack) : Theme.P.Surface;
            }
        }
        string G
        {
            get
            {
                if (!string.IsNullOrEmpty(glyph)) return Glyphs.Name(glyph) ?? "info";
                return kind == BannerKind.Success ? "checkc" : kind == BannerKind.Warning ? "warn" : kind == BannerKind.Danger ? "errc" : "info";
            }
        }
        const int TextLeft = 46;

        public int HeightFor(int width)
        {
            int w = Math.Max(1, width - TextLeft - 16);
            int h = 14 + TextRenderer.MeasureText(title ?? "", Theme.Bold, new Size(w, 100000), TextFormatFlags.WordBreak).Height;
            if (!string.IsNullOrEmpty(body))
                h += 4 + TextRenderer.MeasureText(body, Theme.Body, new Size(w, 100000), TextFormatFlags.WordBreak).Height;
            return Math.Max(52, h + 15);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = Prep(e); var P = Theme.P; var kc = KC;
            Theme.FillRound(g, Bg, new RectangleF(0, 0, Width, Height), 12);
            TextRenderer.DrawIcon(g.Dc, G, 20, new RectangleF(14, 13, 20, 20), kc, CenterMid);
            int x = TextLeft, y = 14, w = Width - x - 16;
            int th = TextRenderer.MeasureText(title ?? "", Theme.Bold, new Size(w, 100000), TextFormatFlags.WordBreak).Height;
            DrawT(g, title, Theme.Bold, new Rectangle(x, y, w, th), P.Text, TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.WordBreak);
            if (!string.IsNullOrEmpty(body))
                DrawT(g, body, Theme.Body, new Rectangle(x, y + th + 4, w, Height), P.Text, TextFormatFlags.WordBreak | TextFormatFlags.Left | TextFormatFlags.Top);
        }
    }

    /// <summary>Thin progress bar; Busy = indeterminate sweep.</summary>
    public class ProgressLine : FxControl
    {
        double v;
        public double Value { get { return v; } set { v = Math.Max(0, Math.Min(1, value)); Invalidate(); } }
        public ProgressLine() { Height = 4; }

        bool busyAnim;
        double phase;
        UiTimer anim;
        public bool Busy
        {
            get { return busyAnim; }
            set
            {
                if (busyAnim == value) return;
                busyAnim = value;
                if (value)
                {
                    if (anim == null) { anim = new UiTimer { Interval = 16 }; anim.Tick += (s, e) => { phase = (phase + 0.008) % 1.5; Invalidate(); }; }
                    anim.Start();
                }
                else if (anim != null) anim.Stop();
                Invalidate();
            }
        }
        protected override void Dispose(bool disposing) { if (anim != null) anim.Dispose(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = Prep(e); var P = Theme.P;
            float h = Math.Min(Height, 12), y = (Height - h) / 2f;
            Theme.FillRound(g, P.Surface2, new RectangleF(0, y, Width, h), h / 2);
            if (v > 0) Theme.FillRound(g, IsEnabled ? P.Accent : P.Muted, new RectangleF(0, y, Math.Max(h, (float)(Width * v)), h), h / 2);
            if (busyAnim)
            {
                double a = phase - 0.25, wFrac = 0.3;
                float x0 = (float)(Math.Max(0, a) * Width), x1 = (float)(Math.Min(1, a + wFrac) * Width);
                if (x1 > x0) Theme.FillRound(g, P.Accent, new RectangleF(x0, y, Math.Max(h, x1 - x0), h), h / 2);
            }
        }
    }

    /// <summary>Two-column list of "name — value" rows.</summary>
    public class KVGrid : FxControl, IAutoHeight
    {
        public readonly List<KeyValuePair<string, string>> Items = new List<KeyValuePair<string, string>>();
        public void Add(string k, string v) { Items.Add(new KeyValuePair<string, string>(k, string.IsNullOrEmpty(v) ? "—" : v)); }

        int Cols(int w) { return w > 720 ? 2 : 1; }
        const int RowH = 32;

        public int HeightFor(int width)
        {
            int c = Cols(width);
            return ((Items.Count + c - 1) / c) * RowH;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; var P = Theme.P;
            int cols = Cols(Width), gap = 28;
            int cw = (Width - gap * (cols - 1)) / cols;
            int rows = (Items.Count + cols - 1) / cols;
            for (int i = 0; i < Items.Count; i++)
            {
                int col = i / rows, row = i % rows;
                int x = col * (cw + gap), y = row * RowH;
                int kw = Math.Min(180, cw * 45 / 100);
                DrawT(g, Items[i].Key, Theme.Body, new Rectangle(x, y, kw, RowH), P.Muted, LeftMid);
                DrawT(g, Items[i].Value, Theme.Body, new Rectangle(x + kw, y, cw - kw, RowH), P.Text, LeftMid);
                if (row < rows - 1)
                    using (var pen = new Pen(P.Border)) g.DrawLine(pen, x, y + RowH - 1, x + cw, y + RowH - 1);
            }
        }
    }
}
