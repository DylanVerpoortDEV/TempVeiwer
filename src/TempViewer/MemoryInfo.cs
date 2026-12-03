using System.Runtime.InteropServices;

namespace TempViewer
{
    /// <summary>Physical RAM usage via GlobalMemoryStatusEx (no WMI, no allocations per call).</summary>
    internal static class MemoryInfo
    {
        private const double GB = 1024.0 * 1024.0 * 1024.0;
        private static MEMORYSTATUSEX _status = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX)) };

        public static double TotalGb => Refresh() ? _status.ullTotalPhys / GB : 0;

        /// <summary>Used physical memory in GB, or null if the call failed.</summary>
        public static float? UsedGb() =>
            Refresh() ? (float)((_status.ullTotalPhys - _status.ullAvailPhys) / GB) : (float?)null;

        private static bool Refresh() => GlobalMemoryStatusEx(ref _status);

        [StructLayout(LayoutKind.Sequential)]
        private struct MEMORYSTATUSEX
        {
            public uint dwLength;
            public uint dwMemoryLoad;
            public ulong ullTotalPhys;
            public ulong ullAvailPhys;
            public ulong ullTotalPageFile;
            public ulong ullAvailPageFile;
            public ulong ullTotalVirtual;
            public ulong ullAvailVirtual;
            public ulong ullAvailExtendedVirtual;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);
    }
}
