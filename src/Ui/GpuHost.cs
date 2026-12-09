using System;
using System.Windows;
using WC = System.Windows.Controls;

namespace FoxideDisk
{
    /// <summary>
    /// The OpenGL stress picture (a WinForms window with its own GL context) inside the WPF page.
    /// In the screenshot demo a still Mandelbrot frame is shown instead, because RenderTargetBitmap cannot capture a child window.
    /// </summary>
    public class GpuStressHost : WC.Border, Ui.IFx
    {
        public readonly GpuStressView View;
        System.Windows.Forms.Integration.WindowsFormsHost host;

        public GpuStressHost(int height = 240)
        {
            Height = height;
            CornerRadius = new CornerRadius(4);
            ClipToBounds = true;
            View = new GpuStressView { Dock = System.Windows.Forms.DockStyle.Fill };
            if (Demo.On)
            {
                SizeChanged += (s, e) =>
                {
                    if (ActualWidth < 2) return;
                    var bmp = Demo.GpuFrame((int)ActualWidth * 2, (int)ActualHeight * 2);
                    Child = new WC.Image { Source = Fluent.Img(bmp), Stretch = System.Windows.Media.Stretch.Fill };
                };
                return;
            }
            host = new System.Windows.Forms.Integration.WindowsFormsHost { Child = View };
            Child = host;
        }

        public string Error { get { return View.Error; } }
        public string Renderer { get { return View.Renderer; } }
        public double Fps { get { return View.Fps; } }
        public int Passes { get { return View.Passes; } }
        public double Work { get { return View.Work; } }
        public bool Running { get { return View.Running; } }
        public void StartRender() { View.StartRender(); }
        public void StopRender() { View.StopRender(); }
        public bool Visible { get { return Visibility == Visibility.Visible; } set { Visibility = value ? Visibility.Visible : Visibility.Collapsed; } }

        public bool IsDisposed { get; private set; }
        public void Dispose()
        {
            if (IsDisposed) return;
            IsDisposed = true;
            try { View.StopRender(); } catch { }
            try { if (host != null) host.Dispose(); else View.Dispose(); } catch { }
        }
    }
}
