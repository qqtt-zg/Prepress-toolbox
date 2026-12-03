using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace WindowsFormsApp3.Services
{
    internal static class PitStopPdfFileIdentity
    {
        public static (long Length, long WriteTime, ulong FileId, uint Volume) Read(string path)
        {
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                if (!GetFileInformationByHandle(stream.SafeFileHandle, out var info))
                {
                    var file = new FileInfo(path);
                    return (stream.Length, file.LastWriteTimeUtc.Ticks, 0, 0);
                }

                long length = ((long)info.FileSizeHigh << 32) | info.FileSizeLow;
                long written = ((long)(uint)info.Written.dwHighDateTime << 32) | (uint)info.Written.dwLowDateTime;
                ulong id = ((ulong)info.FileIndexHigh << 32) | info.FileIndexLow;
                return (length, System.DateTime.FromFileTimeUtc(written).Ticks, id, info.VolumeSerialNumber);
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct FileInformation
        {
            public uint Attributes;
            public System.Runtime.InteropServices.ComTypes.FILETIME Created;
            public System.Runtime.InteropServices.ComTypes.FILETIME Accessed;
            public System.Runtime.InteropServices.ComTypes.FILETIME Written;
            public uint VolumeSerialNumber;
            public uint FileSizeHigh;
            public uint FileSizeLow;
            public uint NumberOfLinks;
            public uint FileIndexHigh;
            public uint FileIndexLow;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetFileInformationByHandle(SafeFileHandle file, out FileInformation info);
    }
}
