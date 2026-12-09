using System;

namespace FoxideDisk
{
    /// <summary>WPF batches layout and rendering itself: a page rebuild is shown in one frame, so Freeze() is only a scope marker.</summary>
    public partial class MainForm
    {
        sealed class NoScope : IDisposable { public void Dispose() { } }
        static readonly NoScope noScope = new NoScope();
        IDisposable Freeze() { return noScope; }
    }
}
