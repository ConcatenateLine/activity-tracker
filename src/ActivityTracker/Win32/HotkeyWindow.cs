using System;
using System.Windows.Forms;

namespace ActivityTracker.Win32
{
    /// <summary>
    /// A hidden window used to capture global hotkey messages.
    /// </summary>
    public class HotkeyWindow : NativeWindow, IDisposable
    {
         private Action<int> _onHotkey;

        public HotkeyWindow(Action<int> onHotkey)
        {
            _onHotkey = onHotkey;
            CreateHandle(new CreateParams());
        }

      protected override void WndProc(ref Message m)
    {
        if (m.Msg == HotkeyManager.WM_HOTKEY)
        {
            int id = m.WParam.ToInt32();
            _onHotkey?.Invoke(id);
        }
        base.WndProc(ref m);
    }

    public void Dispose()
    {
        DestroyHandle();
    }
    }
}
