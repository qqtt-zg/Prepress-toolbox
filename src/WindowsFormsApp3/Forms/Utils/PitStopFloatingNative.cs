using System;
using System.Runtime.InteropServices;

namespace WindowsFormsApp3.Forms.Utils
{
    internal static class PitStopFloatingNative
    {
        internal const int NoActivate = 0x08000000;
        internal const int ToolWindow = 0x00000080;
        internal const int MouseActivate = 0x0021;
        internal const int MouseDoNotActivate = 3;

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        internal static extern int GetWindowText(IntPtr handle, System.Text.StringBuilder title, int size);

        [DllImport("user32.dll")]
        internal static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool EnableWindow(IntPtr handle, bool enable);
    }
}
