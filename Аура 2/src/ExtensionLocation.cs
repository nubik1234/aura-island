using System;
using System.IO;
using System.Runtime.InteropServices;

namespace Aura
{
    internal static class ExtensionLocation
    {
        [DllImport("shell32.dll", CharSet=CharSet.Unicode, ExactSpelling=true)]
        private static extern IntPtr ILCreateFromPathW(string path);
        [DllImport("shell32.dll", ExactSpelling=true)]
        private static extern int SHOpenFolderAndSelectItems(IntPtr item, uint count, IntPtr children, uint flags);

        internal static bool Select(string file)
        {
            if (!File.Exists(file)) return false;
            var item = ILCreateFromPathW(Path.GetFullPath(file));
            if (item == IntPtr.Zero) return false;
            try { return SHOpenFolderAndSelectItems(item, 0, IntPtr.Zero, 0) == 0; }
            finally { Marshal.FreeCoTaskMem(item); }
        }
    }
}
