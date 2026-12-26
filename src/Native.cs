using System;
using System.Runtime.InteropServices;

namespace FotografGoruntuleyici
{
    internal static class Native
    {
        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)]
        public static extern int StrCmpLogicalW(string a, string b);

        /// <summary>Rounded (Windows 11) or square popup/window corners through DWM; ignored on Windows 10.</summary>
        public static void RoundCorners(IntPtr hwnd, bool round)
        {
            try
            {
                int v = round ? 2 : 1;   // DWMWCP_ROUND / DWMWCP_DONOTROUND
                DwmSetWindowAttribute(hwnd, 33, ref v, 4);
            }
            catch { }
        }

        /// <summary>Dark title bar (Windows 10 1809+).</summary>
        public static void DarkTitleBar(IntPtr hwnd)
        {
            try
            {
                int v = 1;
                if (DwmSetWindowAttribute(hwnd, 20, ref v, 4) != 0)
                    DwmSetWindowAttribute(hwnd, 19, ref v, 4);
            }
            catch { }
        }

        // ---- move to Recycle Bin (SHFileOperation; the struct is packed on 32-bit only)
        const uint FO_DELETE = 3;
        const ushort FOF_ALLOWUNDO = 0x40, FOF_NOCONFIRMATION = 0x10;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode, Pack = 1)]
        struct FileOp32
        {
            public IntPtr hwnd; public uint wFunc;
            [MarshalAs(UnmanagedType.LPWStr)] public string pFrom;
            [MarshalAs(UnmanagedType.LPWStr)] public string pTo;
            public ushort fFlags; public int fAborted; public IntPtr hMappings;
            [MarshalAs(UnmanagedType.LPWStr)] public string title;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct FileOp64
        {
            public IntPtr hwnd; public uint wFunc;
            [MarshalAs(UnmanagedType.LPWStr)] public string pFrom;
            [MarshalAs(UnmanagedType.LPWStr)] public string pTo;
            public ushort fFlags; public int fAborted; public IntPtr hMappings;
            [MarshalAs(UnmanagedType.LPWStr)] public string title;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, EntryPoint = "SHFileOperationW")]
        static extern int SHFileOperation32(ref FileOp32 op);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, EntryPoint = "SHFileOperationW")]
        static extern int SHFileOperation64(ref FileOp64 op);

        /// <summary>Returns true when the file was moved to the Recycle Bin.</summary>
        public static bool Recycle(IntPtr owner, string path)
        {
            string from = path + "\0";   // the marshaller adds the second terminator
            int r;
            if (IntPtr.Size == 4)
            {
                FileOp32 op = new FileOp32();
                op.hwnd = owner; op.wFunc = FO_DELETE; op.pFrom = from; op.fFlags = FOF_ALLOWUNDO | FOF_NOCONFIRMATION;
                r = SHFileOperation32(ref op);
                return r == 0 && op.fAborted == 0;
            }
            else
            {
                FileOp64 op = new FileOp64();
                op.hwnd = owner; op.wFunc = FO_DELETE; op.pFrom = from; op.fFlags = FOF_ALLOWUNDO | FOF_NOCONFIRMATION;
                r = SHFileOperation64(ref op);
                return r == 0 && op.fAborted == 0;
            }
        }
    }
}
