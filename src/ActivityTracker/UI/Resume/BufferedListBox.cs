namespace ActivityTracker.UI.Resume
{
    internal sealed class BufferedListBox : System.Windows.Forms.ListBox
    {
        public BufferedListBox()
        {
            SetStyle(System.Windows.Forms.ControlStyles.OptimizedDoubleBuffer |
                     System.Windows.Forms.ControlStyles.AllPaintingInWmPaint, true);
            DoubleBuffered = true;
        }

        protected override void OnNotifyMessage(System.Windows.Forms.Message m)
        {
            // Filter WM_ERASEBKGND to reduce flicker on scroll/repaint.
            const int WM_ERASEBKGND = 0x0014;
            if (m.Msg != WM_ERASEBKGND)
                base.OnNotifyMessage(m);
        }
    }
}
