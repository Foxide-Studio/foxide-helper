using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using WC = System.Windows.Controls;
using WS = System.Windows.Shapes;
using WColor = System.Windows.Media.Color;

namespace FoxideDisk.Ui
{
    /// <summary>Builders shared by the shell, the pages and the dialogs: outline icons, colour tiles, buttons, menus, empty states.</summary>
    public static partial class U
    {
        // tile colours of the sidebar and the lists
        public const string Blue = "#0a84ff", Green = "#30a14e", Orange = "#ff9500", Red = "#ff3b30", Indigo = "#5e5ce6", Purple = "#af52de",
            Teal = "#16a5c0", Gray = "#8e8e93", Dark = "#636368", Pink = "#ff375f", Brown = "#a2845e";

        /// <summary>Outline icon by name or by a code of the old icon font. brush = null takes the text colour of the button around it.</summary>
        public static FrameworkElement Icon(string glyph, double size = 16, string brush = "B.Text", double weight = 0)
        {
            string name = Glyphs.Name(glyph) ?? "info";
            var p = new WS.Path { Data = Glyphs.Geo(name), StrokeThickness = weight > 0 ? weight : Glyphs.Weight(name, size), StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round };
            if (brush == null) p.SetBinding(WS.Shape.StrokeProperty, new Binding { Path = new PropertyPath(System.Windows.Documents.TextElement.ForegroundProperty), RelativeSource = RelativeSource.Self });
            else if (brush[0] == '#') p.Stroke = Hex(brush);
            else p.SetResourceReference(WS.Shape.StrokeProperty, brush);
            var c = new WC.Canvas { Width = 24, Height = 24 }; c.Children.Add(p);
            return new WC.Viewbox { Width = size, Height = size, Child = c, VerticalAlignment = VerticalAlignment.Center };
        }

        public static System.Windows.Media.Brush Hex(string c) { var b = new SolidColorBrush((WColor)ColorConverter.ConvertFromString(c)); b.Freeze(); return b; }

        /// <summary>Icon on a coloured tile: 22 px in the sidebar, 36 px in lists.</summary>
        public static WC.Border Tile(string icon, string color, double size = 22)
        {
            var c = (WColor)ColorConverter.ConvertFromString(color);
            return new WC.Border
            {
                Width = size, Height = size, CornerRadius = new CornerRadius(size / 4), VerticalAlignment = VerticalAlignment.Center,
                Background = new System.Windows.Media.LinearGradientBrush(Fluent.Mix(c, Colors.White, 0.16), c, 90), Child = Icon(icon, Math.Round(size * 0.62), "#FFFFFF", size > 30 ? 1.9 : 2.2)
            };
        }

        /// <summary>Button. style: null, "Accent" (the main one), "Danger", "Subtle", "Link". icon may be null.</summary>
        public static WC.Button Btn(string text, string style, Action click, string icon = null)
        {
            var b = new WC.Button { Content = Content(text, icon) };
            if (style != null) b.Style = Fluent.St(style);
            AutomationProperties.SetName(b, text);
            if (click != null) b.Click += (s, e) => click();
            return b;
        }

        public static WC.Button IconBtn(string icon, string tip, Action click = null, double size = 18, string brush = null)
        {
            var b = new WC.Button { Style = Fluent.St("Subtle"), Content = Icon(icon, size, brush), ToolTip = tip };
            AutomationProperties.SetName(b, tip);
            if (click != null) b.Click += (s, e) => click();
            return b;
        }

        // ------------------------------------------------ menus ------------------------------------------------
        public static WC.MenuItem Item(string text, Action click, bool bold = false, bool enabled = true, bool danger = false, string gesture = null, bool check = false)
        {
            var mi = new WC.MenuItem { Header = new WC.TextBlock { Text = text }, IsEnabled = enabled, IsChecked = check };
            if (gesture != null) mi.InputGestureText = gesture;
            if (bold) mi.FontWeight = FontWeights.SemiBold;
            if (danger) mi.Tag = "danger";
            if (click != null) mi.Click += (s, e) => click();
            return mi;
        }

        /// <summary>Context menu built each time it opens, so it always shows the current state. An empty menu does not open.</summary>
        public static void Menu(FrameworkElement at, Action<WC.ItemCollection> fill)
        {
            var m = new WC.ContextMenu();
            at.ContextMenu = m;
            at.ContextMenuOpening += (s, e) =>
            {
                m.Items.Clear(); fill(m.Items);
                if (m.Items.Count == 0) e.Handled = true;
            };
        }

        /// <summary>Opens a menu under a button ("more").</summary>
        public static void Drop(FrameworkElement at, Action<WC.ItemCollection> fill)
        {
            var m = new WC.ContextMenu { PlacementTarget = at, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom, HorizontalOffset = -10 };
            fill(m.Items);
            if (m.Items.Count > 0) m.IsOpen = true;
        }

        // ------------------------------------------------ states ------------------------------------------------
        public static WS.Ellipse Dot(string brush, double size = 8)
        {
            var d = new WS.Ellipse { Width = size, Height = size, VerticalAlignment = VerticalAlignment.Center };
            d.SetResourceReference(WS.Shape.FillProperty, brush);
            return d;
        }

        /// <summary>Empty page or list: icon, what it is, what to do, optional button.</summary>
        public static WC.StackPanel Empty(string icon, string title, string text, FrameworkElement act = null, double top = 56)
        {
            var sp = new WC.StackPanel { Margin = new Thickness(24, top, 24, 24), HorizontalAlignment = HorizontalAlignment.Center, MaxWidth = 460 };
            sp.Children.Add(Icon(icon, 40, "B.Text2", 1.5));
            var t = Text(title, 17, "B.Text", true); t.TextAlignment = TextAlignment.Center; sp.Children.Add(M(t, 0, 14, 0, 6));
            var d = Text(text, 13.5, "B.Text2"); d.TextAlignment = TextAlignment.Center; sp.Children.Add(d);
            if (act != null) { act.HorizontalAlignment = HorizontalAlignment.Center; act.Margin = new Thickness(0, 18, 0, 0); sp.Children.Add(act); }
            return sp;
        }

        /// <summary>Accent colour choice: "as in Windows" and round samples.</summary>
        public static WC.WrapPanel Swatches(string sel, Action<string> set)
        {
            var wp = new WC.WrapPanel { HorizontalAlignment = HorizontalAlignment.Right };
            KeyboardNavigation.SetDirectionalNavigation(wp, KeyboardNavigationMode.Contained);
            Action<string, string, WColor, bool> add = (k, name, c, text) =>
            {
                UIElement el = new WS.Ellipse { Width = 18, Height = 18, Fill = new SolidColorBrush(c) };
                if (text)
                {
                    var sp = new WC.StackPanel { Orientation = WC.Orientation.Horizontal }; sp.Children.Add(el);
                    sp.Children.Add(new WC.TextBlock { Text = name, Margin = new Thickness(7, 0, 7, 1), VerticalAlignment = VerticalAlignment.Center }); el = sp;
                }
                var r = new WC.RadioButton { Style = Fluent.St("Swatch"), Content = el, ToolTip = text ? null : name, IsChecked = k == sel };
                AutomationProperties.SetName(r, name);
                r.Checked += (s, e) => set(k);
                wp.Children.Add(r);
            };
            add("system", L.T("Как в Windows"), Fluent.SystemAccent(), true);
            for (int i = 0; i + 1 < Fluent.Accents.Length; i += 2) add(Fluent.Accents[i], L.T(Fluent.Accents[i + 1]), Fluent.Accent(Fluent.Accents[i]), false);
            return wp;
        }
    }

    /// <summary>Segmented control: one of 2–5 views.</summary>
    public class Seg : WC.Border, IFx
    {
        readonly WC.StackPanel sp = new WC.StackPanel { Orientation = WC.Orientation.Horizontal };
        bool quiet;
        int sel;
        public event EventHandler Changed;
        public Seg(int selected, params string[] names)
        {
            sel = selected;
            KeyboardNavigation.SetDirectionalNavigation(sp, KeyboardNavigationMode.Contained);
            for (int i = 0; i < names.Length; i++)
            {
                int k = i;
                // the chosen segment is semibold: its width is reserved, so the control never jumps
                var g = new WC.Grid();
                g.Children.Add(new WC.TextBlock { Text = names[i], FontWeight = FontWeights.SemiBold, Visibility = Visibility.Hidden });
                g.Children.Add(new WC.TextBlock { Text = names[i], HorizontalAlignment = HorizontalAlignment.Center });
                var r = new WC.RadioButton { Style = Fluent.St("Seg"), Content = g, IsChecked = i == selected };
                AutomationProperties.SetName(r, names[i]);
                r.Checked += (s, e) => { sel = k; if (!quiet && Changed != null) Changed(this, EventArgs.Empty); };
                sp.Children.Add(r);
            }
            Child = sp; CornerRadius = new CornerRadius(8); Padding = new Thickness(2); Height = 32;
            HorizontalAlignment = HorizontalAlignment.Left; VerticalAlignment = VerticalAlignment.Center;
            SetResourceReference(BackgroundProperty, "B.Fill");
        }
        public int SelectedIndex
        {
            get { return sel; }
            set { if (value < 0 || value >= sp.Children.Count) return; quiet = true; ((WC.RadioButton)sp.Children[value]).IsChecked = true; quiet = false; sel = value; }
        }
        public bool Visible { get { return Visibility == Visibility.Visible; } set { this.SetVisible(value); } }
        public bool Enabled { get { return IsEnabled; } set { IsEnabled = value; } }
        public bool IsDisposed { get; private set; }
        public void Dispose() { IsDisposed = true; }
    }

    /// <summary>Item of the sidebar: colour tile, label, optional second line, a badge or a state dot on the right.</summary>
    public class NavItem : WC.Button
    {
        public readonly string Id;
        readonly string label;
        readonly WC.TextBlock sub = new WC.TextBlock { FontSize = 11.5, Opacity = 0.72, TextTrimming = TextTrimming.CharacterEllipsis };
        readonly WC.TextBlock badge = new WC.TextBlock { FontSize = 12, Opacity = 0.72, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 2, 0), Visibility = Visibility.Collapsed };
        readonly WC.StackPanel texts = new WC.StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(9, 0, 4, 1) };
        readonly WC.StackPanel right = new WC.StackPanel { Orientation = WC.Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        WS.Ellipse dot;
        string tip;

        public NavItem(string id, string label, string icon, string color, string second = null)
        {
            Id = id; this.label = label;
            Style = Fluent.St("Side");
            Height = second != null ? 44 : 34; Margin = new Thickness(0, 1, 0, 1);
            var g = new WC.DockPanel();
            var tile = U.Tile(icon, color); WC.DockPanel.SetDock(tile, WC.Dock.Left); g.Children.Add(tile);
            right.Children.Add(badge);
            WC.DockPanel.SetDock(right, WC.Dock.Right); g.Children.Add(right);
            texts.Children.Add(new WC.TextBlock { Text = label, TextTrimming = TextTrimming.CharacterEllipsis });
            if (second != null) { sub.Text = second; texts.Children.Add(sub); }
            g.Children.Add(texts);
            Content = g;
            AutomationProperties.SetName(this, label);
        }

        public string Label { get { return label; } }
        public string Sub { set { if (sub.Text != value) sub.Text = value ?? ""; } }
        public string Tip { get { return tip; } set { tip = value; if (texts.Visibility == Visibility.Visible) ToolTip = value; } }
        public bool Selected { get { return (Tag as string) == "sel"; } set { Tag = value ? "sel" : null; } }
        public string Badge { set { badge.Text = value ?? ""; badge.Visibility = string.IsNullOrEmpty(value) ? Visibility.Collapsed : Visibility.Visible; } }
        /// <summary>State dot with the state in words in the tooltip; null hides it.</summary>
        public void SetDot(string brush)
        {
            if (dot != null) { right.Children.Remove(dot); dot = null; }
            if (brush == null) return;
            dot = U.Dot(brush); dot.Margin = new Thickness(6, 0, 3, 0); dot.Stroke = System.Windows.Media.Brushes.White; dot.StrokeThickness = 0;
            right.Children.Add(dot);
        }
        /// <summary>Narrow sidebar: only the tile, the label moves to the tooltip.</summary>
        public bool IconOnly
        {
            set
            {
                texts.Visibility = right.Visibility = value ? Visibility.Collapsed : Visibility.Visible;
                ToolTip = value ? label + (string.IsNullOrEmpty(tip) ? "" : "\n" + tip) : tip;
            }
        }
    }
}
