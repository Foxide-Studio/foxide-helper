using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shell;
using Microsoft.Win32;

namespace FoxideDisk
{
    /// <summary>Оформление в духе iOS 18 / macOS 15: светлая и тёмная палитра, акцент системы или свой, окна без системного заголовка.</summary>
    public static class Fluent
    {
        public static bool Dark;
        public static string Mode = "system";
        /// <summary>Без Mica (снимки для проверки вёрстки — фон тогда сплошной и предсказуемый).</summary>
        public static bool NoMica;
        public static readonly FontFamily Ui = new FontFamily("Segoe UI Variable Text, Segoe UI");
        public static readonly FontFamily Display = new FontFamily("Segoe UI Variable Display, Segoe UI");
        public static readonly FontFamily Icons = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");
        public static readonly FontFamily Mono = new FontFamily("Cascadia Mono, Consolas");
        public static Color BackColor;
        public static ImageSource AppIcon;

        /// <summary>Акцент: "system" или "#RRGGBB" (Settings.Accent).</summary>
        public static string AccentMode = "system";
        /// <summary>Готовые цвета акцента: код и русское название (перевод — L.T).</summary>
        public static readonly string[] Accents = { "#0071E3", "Синий", "#7D5CF0", "Фиолетовый", "#D6409F", "Розовый", "#DC3B33", "Красный", "#D9730D", "Оранжевый", "#2E9E4F", "Зелёный", "#0F8F9C", "Бирюзовый", "#6E6E76", "Серый" };

        public static void Init(Application app, string mode)
        {
            using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("FoxideHelper.Styles.xaml"))
                app.Resources.MergedDictionaries.Add((ResourceDictionary)XamlReader.Load(s));
            try { AppIcon = Img(Logo.Render(64)); } catch { }
            Apply(mode);
            SystemEvents.UserPreferenceChanged += (s, e) =>
            {
                if (e.Category != UserPreferenceCategory.General && e.Category != UserPreferenceCategory.Color && e.Category != UserPreferenceCategory.VisualStyle) return;
                try { app.Dispatcher.BeginInvoke(new Action(() => Apply(Mode))); } catch { }
            };
        }

        public static bool SystemDark()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                {
                    var v = k == null ? null : k.GetValue("AppsUseLightTheme");
                    if (v is int) return (int)v == 0;
                }
            }
            catch { }
            return true;
        }

        static Color C(uint argb) { return Color.FromArgb((byte)(argb >> 24), (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb); }
        public static Color Mix(Color a, Color b, double t)
        {
            return Color.FromArgb((byte)(a.A + (b.A - a.A) * t), (byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));
        }

        /// <summary>Акцентный цвет Windows (Параметры, Персонализация, Цвета); если его нет — синий.</summary>
        public static Color SystemAccent()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\DWM"))
                {
                    var v = k == null ? null : k.GetValue("AccentColor");
                    if (v is int) { uint c = unchecked((uint)(int)v); return Color.FromRgb((byte)c, (byte)(c >> 8), (byte)(c >> 16)); }   // ABGR
                }
            }
            catch { }
            return C(0xFF0071E3);
        }

        public static Color Accent(string v)
        {
            uint c;
            if (v != null && v.Length == 7 && v[0] == '#' && uint.TryParse(v.Substring(1), System.Globalization.NumberStyles.HexNumber, null, out c)) return C(0xFF000000 | c);
            return SystemAccent();
        }

        static double Lum(Color c)
        {
            Func<byte, double> f = b => { double x = b / 255.0; return x <= 0.03928 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4); };
            return 0.2126 * f(c.R) + 0.7152 * f(c.G) + 0.0722 * f(c.B);
        }
        static double Contrast(Color a, Color b) { double x = Lum(a), y = Lum(b); return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05); }
        /// <summary>Сдвигать цвет к чёрному или белому, пока текст не станет читаемым на фоне (4,5 : 1).</summary>
        static Color Readable(Color c, Color on, Color to) { var r = c; for (double t = 0.04; Contrast(r, on) < 4.5 && t <= 1; t += 0.04) r = Mix(c, to, t); return r; }

        public static void Apply(string mode)
        {
            Mode = mode ?? "system";
            Dark = Mode == "dark" || (Mode != "light" && SystemDark());
            var res = Application.Current.Resources;
            Action<string, Color> S = (key, c) => { var b = new SolidColorBrush(c); b.Freeze(); res[key] = b; };
            Action<string, uint> H = (key, argb) => S(key, C(argb));
            var card = C(Dark ? 0xFF242426 : 0xFFFFFFFF);
            Action<string, uint, double> T = (key, c, k) => S(key, Mix(card, C(c), k));      // оттенок состояния поверх карточки
            S("B.Card", card);
            if (Dark)
            {
                BackColor = C(0xFF161618);
                H("B.Back", 0xFF161618); H("B.Side", 0xFF1C1C1E); H("B.Inset", 0xFF1C1C1E);
                H("B.Fill", 0x47787880); H("B.Fill2", 0x66787880); H("B.Hov", 0xFF2E2E31); H("B.Sep", 0x17FFFFFF);
                H("B.Text", 0xFFF5F5F7); H("B.Text2", 0xFFA1A1A8); H("B.TextDis", 0x66F5F5F7);
                H("B.Red", 0xFFD9342B); H("B.RedHover", 0xFFE5483F);
                H("B.Ok", 0xFF30D158); H("B.Warn", 0xFFFFB340); H("B.Bad", 0xFFFF6961);
                H("B.SwOff", 0xFF4B4B50); H("B.Seg", 0xFF69696F); H("B.Menu", 0xFF2C2C2F); H("B.MenuStroke", 0x26FFFFFF); H("B.ScrollThumb", 0x66FFFFFF);
                T("B.OkBg", 0xFF30D158, 0.14); T("B.WarnBg", 0xFFFFB340, 0.14); T("B.BadBg", 0xFFFF6961, 0.16);
            }
            else
            {
                BackColor = C(0xFFF2F2F7);
                H("B.Back", 0xFFF2F2F7); H("B.Side", 0xFFEBEBF0); H("B.Inset", 0xFFF5F5F8);
                H("B.Fill", 0x24787880); H("B.Fill2", 0x3D787880); H("B.Hov", 0xFFF2F2F6); H("B.Sep", 0x243C3C43);
                H("B.Text", 0xFF1D1D1F); H("B.Text2", 0xFF66666C); H("B.TextDis", 0x661D1D1F);
                H("B.Red", 0xFFD92D25); H("B.RedHover", 0xFFE2453D);
                H("B.Ok", 0xFF1F7D36); H("B.Warn", 0xFF9A5200); H("B.Bad", 0xFFC9201A);
                H("B.SwOff", 0xFFD8D8DD); H("B.Seg", 0xFFFFFFFF); H("B.Menu", 0xFFFAFAFC); H("B.MenuStroke", 0x24000000); H("B.ScrollThumb", 0x59000000);
                T("B.OkBg", 0xFF34C759, 0.14); T("B.WarnBg", 0xFFFF9500, 0.16); T("B.BadBg", 0xFFFF3B30, 0.12);
            }
            // белый текст на кнопках и сам цвет на карточке остаются читаемыми при любом акценте
            var acc = Accent(AccentMode); var btn = Readable(acc, Colors.White, Colors.Black);
            var txt = Readable(Dark ? Mix(acc, Colors.White, 0.25) : acc, Dark ? card : BackColor, Dark ? Colors.White : Colors.Black);
            S("B.Acc", txt); S("B.Btn", btn); S("B.BtnHover", Mix(btn, Colors.White, 0.10)); S("B.BtnPress", Mix(btn, Colors.Black, 0.13));
            S("B.Sel", Color.FromArgb(Dark ? (byte)0x66 : (byte)0x55, txt.R, txt.G, txt.B)); S("B.InfoBg", Mix(card, txt, Dark ? 0.16 : 0.12));
            Theme.Build();
            foreach (Window w in Application.Current.Windows) { SetupDwm(w); Theme.Refresh(w); }
        }

        public static Brush Br(string key) { return Application.Current == null ? null : Application.Current.Resources[key] as Brush; }
        public static Style St(string key) { return (Style)Application.Current.FindResource(key); }

        // ------------------------------------------------ DWM: тёмная рамка, скруглённые углы ------------------------------------------------
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int val, int size);
        [DllImport("user32.dll")] static extern int GetSystemMetrics(int i);

        public static void Attr(IntPtr h, int attr, int val) { try { DwmSetWindowAttribute(h, attr, ref val, 4); } catch { } }

        public static void SetupDwm(Window w)
        {
            var h = new WindowInteropHelper(w).Handle;
            if (h == IntPtr.Zero) return;
            Attr(h, 20, Dark ? 1 : 0);                          // DWMWA_USE_IMMERSIVE_DARK_MODE
            Attr(h, 33, 2);                                     // DWMWA_WINDOW_CORNER_PREFERENCE: скруглить (Windows 11)
            var src = HwndSource.FromHwnd(h);
            if (src != null && src.CompositionTarget != null) src.CompositionTarget.BackgroundColor = BackColor;
        }

        /// <summary>Насколько развёрнутое окно без системного заголовка выходит за край экрана.</summary>
        public static double MaxInset(Visual v)
        {
            var s = PresentationSource.FromVisual(v);
            double k = s != null && s.CompositionTarget != null ? s.CompositionTarget.TransformFromDevice.M11 : 1;
            return (GetSystemMetrics(32) + GetSystemMetrics(92)) * k;       // SM_CXSIZEFRAME + SM_CXPADDEDBORDER
        }

        public static BitmapSource Img(System.Drawing.Bitmap b)
        {
            using (var ms = new MemoryStream())
            {
                b.Save(ms, System.Drawing.Imaging.ImageFormat.Png);
                ms.Position = 0;
                var bi = new BitmapImage();
                bi.BeginInit(); bi.CacheOption = BitmapCacheOption.OnLoad; bi.StreamSource = ms; bi.EndInit();
                bi.Freeze();
                return bi;
            }
        }
    }

    /// <summary>Окно без системного заголовка: содержимое начинается от верхнего края, кнопки окна рисует программа.
    /// Показ без белой вспышки: окно «скрыто» в DWM, пока WPF не нарисует первый кадр.</summary>
    public class FluentWindow : Window
    {
        IntPtr hwnd; bool cloaked;
        readonly Grid frame = new Grid();
        protected StackPanel Caption;

        public FluentWindow()
        {
            SetResourceReference(ForegroundProperty, "B.Text");
            FontFamily = Fluent.Ui; FontSize = 14;
            UseLayoutRounding = true;
            SetResourceReference(BackgroundProperty, "B.Back");
            if (Fluent.AppIcon != null) Icon = Fluent.AppIcon;
            SourceInitialized += (s, e) =>
            {
                hwnd = new WindowInteropHelper(this).Handle;
                Fluent.Attr(hwnd, 13, 1); cloaked = true;           // DWMWA_CLOAK
                Fluent.SetupDwm(this);
            };
            ContentRendered += (s, e) => Uncloak();
            Loaded += (s, e) => Dispatcher.BeginInvoke(new Action(Uncloak), System.Windows.Threading.DispatcherPriority.ContextIdle);
        }

        /// <summary>Своя шапка высотой capH; кнопки «свернуть, развернуть, закрыть» справа сверху (sizable = false — только «закрыть»).</summary>
        public void Chrome(UIElement body, double capH, bool sizable = true)
        {
            WindowChrome.SetWindowChrome(this, new WindowChrome { CaptionHeight = capH, ResizeBorderThickness = new Thickness(sizable ? 6 : 0), GlassFrameThickness = new Thickness(0, 0, 0, 1), CornerRadius = new CornerRadius(0), UseAeroCaptionButtons = false });
            Caption = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top };
            Button mx = null;
            if (sizable)
            {
                mx = CapBtn("M1.5 1.5H10.5V10.5H1.5Z", L.T("Развернуть"), () => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized, "CapBtn");
                Caption.Children.Add(CapBtn("M1 6H11", L.T("Свернуть"), () => WindowState = WindowState.Minimized, "CapBtn"));
                Caption.Children.Add(mx);
            }
            Caption.Children.Add(CapBtn("M1.5 1.5L10.5 10.5M10.5 1.5L1.5 10.5", L.T("Закрыть"), Close, "CapClose"));
            frame.Children.Clear(); frame.Children.Add(body); frame.Children.Add(Caption);
            Content = frame;
            if (mx != null) StateChanged += (s, e) =>
            {
                bool m = WindowState == WindowState.Maximized;
                frame.Margin = new Thickness(m ? Fluent.MaxInset(this) : 0);
                ((System.Windows.Shapes.Path)mx.Content).Data = Geometry.Parse(m ? "M1.5 3.5H8.5V10.5H1.5Z M3.5 3.5V1.5H10.5V8.5H8.5" : "M1.5 1.5H10.5V10.5H1.5Z");
                mx.ToolTip = m ? L.T("Восстановить размер") : L.T("Развернуть");
            };
        }

        static Button CapBtn(string data, string tip, Action click, string style)
        {
            var p = new System.Windows.Shapes.Path { Data = Geometry.Parse(data), Width = 12, Height = 12, StrokeThickness = 1 };
            var b = new Button { Style = Fluent.St(style), Content = p, ToolTip = tip, Focusable = false };
            p.SetBinding(System.Windows.Shapes.Shape.StrokeProperty, new System.Windows.Data.Binding("Foreground") { Source = b });
            System.Windows.Automation.AutomationProperties.SetName(b, tip);
            WindowChrome.SetIsHitTestVisibleInChrome(b, true);
            b.Click += (s, e) => click();
            return b;
        }

        void Uncloak() { if (!cloaked) return; cloaked = false; Fluent.Attr(hwnd, 13, 0); }
        public IntPtr Hwnd { get { return hwnd; } }
    }
}
