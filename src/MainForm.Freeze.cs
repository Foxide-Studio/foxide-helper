using System;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace FoxideDisk
{
    /// <summary>
    /// Page rebuilds (section / tab switch) are done with window redraw switched off and shown in one pass afterwards:
    /// otherwise every child control (buttons, tiles) paints on its own message and buttons visibly appear late.
    /// </summary>
    public partial class MainForm
    {
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern bool RedrawWindow(IntPtr h, IntPtr rc, IntPtr rgn, uint flags);
        const int WM_SETREDRAW = 0x000B;
        const uint RDW_INVALIDATE = 0x1, RDW_ERASE = 0x4, RDW_ALLCHILDREN = 0x80, RDW_UPDATENOW = 0x100, RDW_FRAME = 0x400;
        int freezeDepth;
        bool frozen;

        sealed class FreezeScope : IDisposable
        {
            readonly MainForm f; bool done;
            public FreezeScope(MainForm form) { f = form; }
            public void Dispose() { if (done) return; done = true; f.Thaw(); }
        }

        /// <summary>using (Freeze()) { …rebuild… } — nested calls are fine; no-op while the window is hidden or minimized.</summary>
        IDisposable Freeze()
        {
            if (freezeDepth++ == 0 && IsHandleCreated && Visible && WindowState != FormWindowState.Minimized)
            {
                SendMessage(Handle, WM_SETREDRAW, IntPtr.Zero, IntPtr.Zero);
                frozen = true;
            }
            return new FreezeScope(this);
        }

        void Thaw()
        {
            if (--freezeDepth > 0) return;
            freezeDepth = 0;
            if (!frozen || !IsHandleCreated) return;
            frozen = false;
            SendMessage(Handle, WM_SETREDRAW, (IntPtr)1, IntPtr.Zero);
            RedrawWindow(Handle, IntPtr.Zero, IntPtr.Zero, RDW_INVALIDATE | RDW_ERASE | RDW_FRAME | RDW_ALLCHILDREN | RDW_UPDATENOW);
        }
    }
}

namespace FoxideDisk
{
    public partial class MainForm
    {
        [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr h, IntPtr dc, uint flags);

        /// <summary>Diagnostics (--shot … combo): opens the first drop-down on Settings and prints its pop-up list as the open animation sees it.</summary>
        public void ShotCombo(string path)
        {
            ThemedCombo cb = null;
            var q = new System.Collections.Generic.Queue<System.Windows.Forms.Control>(); q.Enqueue(this);
            while (q.Count > 0 && cb == null) { var c = q.Dequeue(); cb = c as ThemedCombo; foreach (System.Windows.Forms.Control k in c.Controls) q.Enqueue(k); }
            if (cb == null) return;
            cb.DroppedDown = true;
            System.Windows.Forms.Application.DoEvents();
            System.Threading.Thread.Sleep(400);
            System.Windows.Forms.Application.DoEvents();
            var h = cb.ListHandle;
            var sz = System.Windows.Forms.Control.FromHandle(h) == null ? GetSize(h) : System.Drawing.Size.Empty;
            using (var bmp = new System.Drawing.Bitmap(Math.Max(1, sz.Width), Math.Max(1, sz.Height)))
            {
                using (var g = System.Drawing.Graphics.FromImage(bmp)) { var dc = g.GetHdc(); PrintWindow(h, dc, 0); g.ReleaseHdc(dc); }
                bmp.Save(path, System.Drawing.Imaging.ImageFormat.Png);
            }
            cb.DroppedDown = false;
        }

        [StructLayout(LayoutKind.Sequential)] struct WRECT { public int l, t, r, b; }
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out WRECT r);
        static System.Drawing.Size GetSize(IntPtr h) { WRECT r; GetWindowRect(h, out r); return new System.Drawing.Size(r.r - r.l, r.b - r.t); }
    }
}
