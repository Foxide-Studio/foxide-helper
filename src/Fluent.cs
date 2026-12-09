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
using Microsoft.Win32;

namespace FoxideDisk
{
    /// <summary>Оформление в духе Windows 11: палитра Fluent, акцентный цвет и тема системы, Mica, тёмный заголовок окна.</summary>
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

        /// <summary>Mica — Windows 11 22H2 (сборка 22621) и новее.</summary>
        public static bool MicaOk { get { return !NoMica && Environment.OSVersion.Version.Major >= 10 && Environment.OSVersion.Version.Build >= 22621; } }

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
        static Color A(Color c, byte alpha) { return Color.FromArgb(alpha, c.R, c.G, c.B); }

        /// <summary>Акцентная палитра Windows: светлые 3..1, базовый, тёмные 1..3 (как SystemAccentColorLight3…Dark3).</summary>
        public static Color[] AccentPalette()
        {
            try
            {
                var b = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Explorer\Accent", "AccentPalette", null) as byte[];
                if (b != null && b.Length >= 28)
                {
                    var r = new Color[7];
                    for (int i = 0; i < 7; i++) r[i] = Color.FromRgb(b[i * 4], b[i * 4 + 1], b[i * 4 + 2]);
                    return r;
                }
            }
            catch { }
            var c = Color.FromRgb(0xF0, 0x7A, 0x2E);
            try
            {
                var v = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\DWM", "AccentColor", null);
                if (v is int) { uint u = (uint)(int)v; c = Color.FromRgb((byte)u, (byte)(u >> 8), (byte)(u >> 16)); }
            }
            catch { }
            var w = Colors.White; var k = Colors.Black;
            return new[] { Mix(c, w, 0.6), Mix(c, w, 0.4), Mix(c, w, 0.2), c, Mix(c, k, 0.2), Mix(c, k, 0.4), Mix(c, k, 0.6) };
        }

        public static void Apply(string mode)
        {
            Mode = mode ?? "system";
            Dark = Mode == "dark" || (Mode != "light" && SystemDark());
            var acc = AccentPalette();
            var res = Application.Current.Resources;
            Action<string, Color> S = (key, c) => { var b = new SolidColorBrush(c); b.Freeze(); res[key] = b; };
            Action<string, uint> H = (key, argb) => S(key, C(argb));
            if (Dark)
            {
                var fill = acc[1];                                  // SystemAccentColorLight2 — заливка акцентом в тёмной теме
                BackColor = C(0xFF202020);
                H("B.Back", 0xFF202020); H("B.Layer", 0x4C3A3A3A); H("B.LayerStroke", 0x1F000000);
                H("B.Card", 0x0DFFFFFF); H("B.CardStroke", 0x24000000); H("B.CardSolid", 0xFF2B2B2B);
                H("B.Ctl", 0x0FFFFFFF); H("B.CtlHover", 0x15FFFFFF); H("B.CtlPress", 0x08FFFFFF); H("B.CtlDis", 0x0BFFFFFF); H("B.CtlAlt", 0x19000000);
                H("B.CtlStroke", 0x14FFFFFF); H("B.Strong", 0x8BFFFFFF); H("B.InputFocus", 0xB31E1E1E);
                H("B.SubHover", 0x0FFFFFFF); H("B.SubPress", 0x0AFFFFFF);
                H("B.Text", 0xFFFFFFFF); H("B.Text2", 0xC5FFFFFF); H("B.Text3", 0x87FFFFFF); H("B.TextDis", 0x5DFFFFFF); H("B.TextDisOnAccent", 0x87FFFFFF);
                H("B.Flyout", 0xFF2C2C2C); H("B.FlyoutStroke", 0xFF3F3F3F); H("B.Divider", 0x15FFFFFF);
                H("B.Code", 0x33000000); H("B.CodeInline", 0x1AFFFFFF);
                H("B.ScrollThumb", 0x8BFFFFFF); H("B.ScrollTrack", 0x14FFFFFF);
                S("B.Accent", fill); S("B.AccentHover", A(fill, 0xE6)); S("B.AccentPress", A(fill, 0xCC)); H("B.AccentDis", 0x28FFFFFF);
                H("B.AccentText", 0xFF000000); H("B.AccentStroke", 0x14FFFFFF); S("B.AccentLink", acc[0]);
                S("B.UserBubble", A(acc[3], 0x40)); S("B.Sel", A(fill, 0x66));
                H("B.Ok", 0xFF6CCB5F); H("B.Warn", 0xFFFCE100); H("B.Bad", 0xFFFF99A4); H("B.Danger", 0xFFC42B1C); H("B.Thumb", 0xFF454545);
                S("B.InfoBg", Mix(C(0xFF2B2B2B), acc[3], 0.22)); H("B.OkBg", 0xFF393D1B); H("B.WarnBg", 0xFF433519); H("B.BadBg", 0xFF442726);
            }
            else
            {
                var fill = acc[4];                                  // SystemAccentColorDark1 — заливка акцентом в светлой теме
                BackColor = C(0xFFF3F3F3);
                H("B.Back", 0xFFF3F3F3); H("B.Layer", 0x80FFFFFF); H("B.LayerStroke", 0x0F000000);
                H("B.Card", 0xB3FFFFFF); H("B.CardStroke", 0x12000000); H("B.CardSolid", 0xFFFBFBFB);
                H("B.Ctl", 0xB3FFFFFF); H("B.CtlHover", 0x80F9F9F9); H("B.CtlPress", 0x4DF9F9F9); H("B.CtlDis", 0x4DF9F9F9); H("B.CtlAlt", 0x06000000);
                H("B.CtlStroke", 0x1C000000); H("B.Strong", 0x72000000); H("B.InputFocus", 0xFFFFFFFF);
                H("B.SubHover", 0x09000000); H("B.SubPress", 0x06000000);
                H("B.Text", 0xE4000000); H("B.Text2", 0x9E000000); H("B.Text3", 0x72000000); H("B.TextDis", 0x5C000000); H("B.TextDisOnAccent", 0xFFFFFFFF);
                H("B.Flyout", 0xFFF9F9F9); H("B.FlyoutStroke", 0xFFE0E0E0); H("B.Divider", 0x0F000000);
                H("B.Code", 0x08000000); H("B.CodeInline", 0x0C000000);
                H("B.ScrollThumb", 0x72000000); H("B.ScrollTrack", 0x0A000000);
                S("B.Accent", fill); S("B.AccentHover", A(fill, 0xE6)); S("B.AccentPress", A(fill, 0xCC)); H("B.AccentDis", 0x37000000);
                H("B.AccentText", 0xFFFFFFFF); H("B.AccentStroke", 0x24000000); S("B.AccentLink", acc[5]);
                S("B.UserBubble", A(acc[3], 0x26)); S("B.Sel", A(fill, 0x55));
                H("B.Ok", 0xFF0F7B0F); H("B.Warn", 0xFF9D5D00); H("B.Bad", 0xFFC42B1C); H("B.Danger", 0xFFC42B1C); H("B.Thumb", 0xFFFFFFFF);
                S("B.InfoBg", Mix(C(0xFFFFFFFF), acc[3], 0.14)); H("B.OkBg", 0xFFDFF6DD); H("B.WarnBg", 0xFFFFF4CE); H("B.BadBg", 0xFFFDE7E9);
            }
            Theme.Build();
            foreach (Window w in Application.Current.Windows) { SetupDwm(w); Theme.Refresh(w); }
        }

        public static Brush Br(string key) { return Application.Current == null ? null : Application.Current.Resources[key] as Brush; }
        public static Style St(string key) { return (Style)Application.Current.FindResource(key); }

        // ------------------------------------------------ DWM: тёмный заголовок, Mica, без белой вспышки ------------------------------------------------
        [StructLayout(LayoutKind.Sequential)] struct MARGINS { public int L, R, T, B; }
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int val, int size);
        [DllImport("dwmapi.dll")] static extern int DwmExtendFrameIntoClientArea(IntPtr h, ref MARGINS m);

        public static void Attr(IntPtr h, int attr, int val) { try { DwmSetWindowAttribute(h, attr, ref val, 4); } catch { } }

        public static void SetupDwm(Window w)
        {
            var h = new WindowInteropHelper(w).Handle;
            if (h == IntPtr.Zero) return;
            Attr(h, 20, Dark ? 1 : 0);                          // DWMWA_USE_IMMERSIVE_DARK_MODE
            var src = HwndSource.FromHwnd(h);
            var fw = w as FluentWindow;
            if (MicaOk)
            {
                w.Background = Brushes.Transparent;
                if (src != null && src.CompositionTarget != null) src.CompositionTarget.BackgroundColor = Colors.Transparent;
                var m = new MARGINS { L = -1, R = -1, T = -1, B = -1 };
                try { DwmExtendFrameIntoClientArea(h, ref m); } catch { }
                Attr(h, 38, fw != null ? fw.Backdrop : 2);      // DWMWA_SYSTEMBACKDROP_TYPE: 2 Mica, 3 Acrylic, 4 Tabbed
            }
            else
            {
                w.SetResourceReference(Window.BackgroundProperty, "B.Back");
                if (src != null && src.CompositionTarget != null) src.CompositionTarget.BackgroundColor = BackColor;
            }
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

    /// <summary>Окно в стиле Windows 11: фон Mica (или сплошной на старых системах), тёмный заголовок, показ без белой вспышки
    /// (окно «скрыто» в DWM, пока WPF не нарисует первый кадр).</summary>
    public class FluentWindow : Window
    {
        public int Backdrop = 2;
        IntPtr hwnd; bool cloaked;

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

        void Uncloak() { if (!cloaked) return; cloaked = false; Fluent.Attr(hwnd, 13, 0); }
        public IntPtr Hwnd { get { return hwnd; } }
    }
}
