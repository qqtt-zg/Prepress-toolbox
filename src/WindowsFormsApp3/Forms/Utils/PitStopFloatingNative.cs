using System;
using System.Runtime.InteropServices;

namespace WindowsFormsApp3.Forms.Utils
{
    internal static class PitStopFloatingNative
    {
        internal const int TopMost = 0x00000008;
        internal const int NoActivate = 0x08000000;
        internal const int ToolWindow = 0x00000080;
        internal const int MouseActivate = 0x0021;
        internal const int MouseDoNotActivate = 3;
        internal const int GwlExStyle = -20;
        internal const uint SwpNoSize = 0x0001;
        internal const uint SwpNoMove = 0x0002;
        internal const uint SwpNoActivate = 0x0010;
        internal static readonly IntPtr HwndTopMost = new IntPtr(-1);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        internal static extern int GetWindowText(IntPtr handle, System.Text.StringBuilder title, int size);

        [DllImport("user32.dll")]
        internal static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool EnableWindow(IntPtr handle, bool enable);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool IsWindowEnabled(IntPtr handle);

        [DllImport("user32.dll")]
        internal static extern int GetWindowLong(IntPtr handle, int index);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool SetWindowPos(IntPtr handle, IntPtr insertAfter, int x, int y, int cx, int cy, uint flags);
    }
}
