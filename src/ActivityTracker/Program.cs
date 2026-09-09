using System;
using System.Windows.Forms;

namespace ActivityTracker
{
    internal static class Program
    {
        [STAThread]
        static void Main()
        {
            // Standard WinForms setup
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            // Run the tray application context
            Application.Run(new TrayApplicationContext());
        }
    }
}
