using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32.SafeHandles;

namespace ToolRow
{
    [StructLayout(LayoutKind.Sequential)]
    internal struct BITMAPINFOHEADER
    {
        public int biSize; public int biWidth; public int biHeight; public short biPlanes; public short biBitCount;
        public int biCompression; public int biSizeImage; public int biXPelsPerMeter; public int biYPelsPerMeter;
        public int biClrUsed; public int biClrImportant;
    }

    internal static class Native
    {
        public const int WM_ACTIVATE = 0x0006;
        public const int WM_WINDOWPOSCHANGED = 0x0047;
        public const int WM_HOTKEY = 0x0312;
        public const int WM_NCLBUTTONDOWN = 0x00A1;
        public const int WM_EXITSIZEMOVE = 0x0232;
        public const int HTCAPTION = 2;
        public const int EM_SETCUEBANNER = 0x1501;

        public const int WS_EX_TOPMOST = 0x00000008;
        public const int WS_EX_TRANSPARENT = 0x00000020;
        public const int WS_EX_TOOLWINDOW = 0x00000080;
        public const int WS_EX_NOACTIVATE = 0x08000000;
        public const int CS_DROPSHADOW = 0x00020000;

        public const int MOD_ALT = 1, MOD_CONTROL = 2, MOD_SHIFT = 4, MOD_WIN = 8, MOD_NOREPEAT = 0x4000;

        public static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        public static readonly IntPtr HWND_BOTTOM = new IntPtr(1);
        public const int SWP_NOSIZE = 0x1, SWP_NOMOVE = 0x2, SWP_NOACTIVATE = 0x10, SWP_SHOWWINDOW = 0x40;

        [StructLayout(LayoutKind.Sequential)]
        public struct RECT
        {
            public int Left, Top, Right, Bottom;
            public RECT(Rectangle r) { Left = r.Left; Top = r.Top; Right = r.Right; Bottom = r.Bottom; }
            public Rectangle ToRectangle() { return Rectangle.FromLTRB(Left, Top, Right, Bottom); }
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct APPBARDATA
        {
            public int cbSize;
            public IntPtr hWnd;
            public int uCallbackMessage;
            public int uEdge;
            public RECT rc;
            public IntPtr lParam;
        }

        public const int ABM_NEW = 0, ABM_REMOVE = 1, ABM_QUERYPOS = 2, ABM_SETPOS = 3, ABM_ACTIVATE = 6, ABM_WINDOWPOSCHANGED = 9;
        public const int ABE_LEFT = 0, ABE_TOP = 1, ABE_RIGHT = 2, ABE_BOTTOM = 3;
        public const int ABN_POSCHANGED = 1, ABN_FULLSCREENAPP = 2;

        // ---- finding a file again by its ID after it or its folder was renamed or moved
        [StructLayout(LayoutKind.Sequential)]
        public struct BY_HANDLE_FILE_INFORMATION
        {
            public uint Attributes, CreatedLow, CreatedHigh, AccessedLow, AccessedHigh, WrittenLow, WrittenHigh;
            public uint VolumeSerial, SizeHigh, SizeLow, Links, IndexHigh, IndexLow;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct FILE_ID_DESCRIPTOR { public int Size; public int Type; public long FileId; public long Unused; }   // the id union is 16 bytes

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern SafeFileHandle CreateFile(string name, int access, int share, IntPtr security, int disposition, int flags, IntPtr template);
        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool GetFileInformationByHandle(SafeFileHandle h, out BY_HANDLE_FILE_INFORMATION info);
        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern SafeFileHandle OpenFileById(SafeFileHandle hint, ref FILE_ID_DESCRIPTOR id, int access, int share, IntPtr security, int flags);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern int GetFinalPathNameByHandle(SafeFileHandle h, StringBuilder path, int size, int flags);

        const int FILE_READ_ATTRIBUTES = 0x80, SHARE_ALL = 7, OPEN_EXISTING = 3, FILE_FLAG_BACKUP_SEMANTICS = 0x02000000;

        /// <summary>
        /// The NTFS file ID of a file, 0 if unknown. The file is open only for this call: a handle kept open would stop
        /// anyone from renaming the folder it is in.
        /// </summary>
        public static long FileId(string path)
        {
            try
            {
                using (var h = CreateFile(path, FILE_READ_ATTRIBUTES, SHARE_ALL, IntPtr.Zero, OPEN_EXISTING, 0, IntPtr.Zero))
                {
                    BY_HANDLE_FILE_INFORMATION i;
                    if (h.IsInvalid || !GetFileInformationByHandle(h, out i)) return 0;
                    return ((long)i.IndexHigh << 32) | i.IndexLow;
                }
            }
            catch { return 0; }
        }

        /// <summary>The current path of the file with this ID on the volume of <paramref name="volumeRoot"/>, null if it is gone.</summary>
        public static string PathOfFileId(string volumeRoot, long id)
        {
            try
            {
                using (var hint = CreateFile(volumeRoot, 0, SHARE_ALL, IntPtr.Zero, OPEN_EXISTING, FILE_FLAG_BACKUP_SEMANTICS, IntPtr.Zero))
                {
                    if (hint.IsInvalid) return null;
                    var d = new FILE_ID_DESCRIPTOR { Size = Marshal.SizeOf(typeof(FILE_ID_DESCRIPTOR)), FileId = id };
                    using (var h = OpenFileById(hint, ref d, FILE_READ_ATTRIBUTES, SHARE_ALL, IntPtr.Zero, 0))
                    {
                        if (h.IsInvalid) return null;
                        var sb = new StringBuilder(1024);
                        int n = GetFinalPathNameByHandle(h, sb, sb.Capacity, 0);
                        if (n <= 0 || n >= sb.Capacity) return null;
                        string p = sb.ToString();
                        if (p.StartsWith(@"\\?\UNC\")) return @"\\" + p.Substring(8);
                        return p.StartsWith(@"\\?\") ? p.Substring(4) : p;
                    }
                }
            }
            catch { return null; }
        }

        [DllImport("shell32.dll")] public static extern UIntPtr SHAppBarMessage(int msg, ref APPBARDATA data);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int RegisterWindowMessage(string msg);
        [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr hWnd, int id, int mods, int vk);
        [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr hWnd, int id);
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
        [DllImport("user32.dll")] public static extern bool AllowSetForegroundWindow(int pid);
        [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, int flags);
        [DllImport("user32.dll")] public static extern bool ReleaseCapture();
        [DllImport("user32.dll")] public static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wp, IntPtr lp);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "SendMessageW")] public static extern IntPtr SendMessageStr(IntPtr hWnd, int msg, IntPtr wp, string lp);
        [DllImport("user32.dll")] public static extern bool DestroyIcon(IntPtr h);
        [DllImport("user32.dll")] public static extern int GetSystemMetrics(int i);
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int val, int size);
        [DllImport("gdi32.dll")]
        static extern int SetDIBitsToDevice(IntPtr hdc, int xDest, int yDest, int w, int h, int xSrc, int ySrc, int startScan, int lines, IntPtr bits, ref BITMAPINFOHEADER bmi, int colorUse);

        /// <summary>Copies a 32bpp premultiplied bitmap (including alpha) to a device context.</summary>
        public static void BlitArgb(IntPtr hdc, Bitmap bmp)
        {
            var rect = new Rectangle(0, 0, bmp.Width, bmp.Height);
            BitmapData d = bmp.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
            try
            {
                var h = new BITMAPINFOHEADER();
                h.biSize = Marshal.SizeOf(typeof(BITMAPINFOHEADER));
                h.biWidth = bmp.Width; h.biHeight = -bmp.Height; h.biPlanes = 1; h.biBitCount = 32;
                SetDIBitsToDevice(hdc, 0, 0, bmp.Width, bmp.Height, 0, 0, 0, bmp.Height, d.Scan0, ref h, 0);
            }
            finally { bmp.UnlockBits(d); }
        }

        [StructLayout(LayoutKind.Sequential)]
        struct ACCENTPOLICY { public int AccentState; public int AccentFlags; public int GradientColor; public int AnimationId; }
        [StructLayout(LayoutKind.Sequential)]
        struct WINCOMPATTRDATA { public int Attribute; public IntPtr Data; public int SizeOfData; }
        [DllImport("user32.dll")] static extern int SetWindowCompositionAttribute(IntPtr hwnd, ref WINCOMPATTRDATA data);

        /// <summary>state 0 = off, 3 = blur, 4 = acrylic. Color is AABBGGRR.</summary>
        public static void SetAccent(IntPtr hwnd, int state, uint abgr)
        {
            try
            {
                var ap = new ACCENTPOLICY { AccentState = state, AccentFlags = state == 0 ? 0 : 2, GradientColor = unchecked((int)abgr) };
                int size = Marshal.SizeOf(typeof(ACCENTPOLICY));
                IntPtr p = Marshal.AllocHGlobal(size);
                try
                {
                    Marshal.StructureToPtr(ap, p, false);
                    var data = new WINCOMPATTRDATA { Attribute = 19, Data = p, SizeOfData = size };
                    SetWindowCompositionAttribute(hwnd, ref data);
                }
                finally { Marshal.FreeHGlobal(p); }
            }
            catch { }
        }

        /// <summary>Windows 11 corner preference: 1 = square, 2 = round, 3 = small round. Ignored on Windows 10.</summary>
        public static void SetCorners(IntPtr hwnd, int pref)
        {
            try { DwmSetWindowAttribute(hwnd, 33, ref pref, 4); } catch { }
        }
    }

    [ComImport, Guid("46EB5926-582E-4017-9FDF-E8998DAA0950"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IImageList
    {
        [PreserveSig] int Add(IntPtr hbmImage, IntPtr hbmMask, out int pi);
        [PreserveSig] int ReplaceIcon(int i, IntPtr hicon, out int pi);
        [PreserveSig] int SetOverlayImage(int iImage, int iOverlay);
        [PreserveSig] int Replace(int i, IntPtr hbmImage, IntPtr hbmMask);
        [PreserveSig] int AddMasked(IntPtr hbmImage, int crMask, out int pi);
        [PreserveSig] int Draw(IntPtr pimldp);
        [PreserveSig] int Remove(int i);
        [PreserveSig] int GetIcon(int i, int flags, out IntPtr picon);
    }

    [ComImport, Guid("00021401-0000-0000-C000-000000000046")]
    internal class CShellLink { }

    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("000214F9-0000-0000-C000-000000000046")]
    internal interface IShellLinkW
    {
        void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszFile, int cch, IntPtr pfd, int fFlags);
        void GetIDList(out IntPtr ppidl);
        void SetIDList(IntPtr pidl);
        void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszName, int cch);
        void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string pszName);
        void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszDir, int cch);
        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string pszDir);
        void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszArgs, int cch);
        void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string pszArgs);
        void GetHotkey(out short pwHotkey);
        void SetHotkey(short wHotkey);
        void GetShowCmd(out int piShowCmd);
        void SetShowCmd(int iShowCmd);
        void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszIconPath, int cch, out int piIcon);
        void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string pszIconPath, int iIcon);
        void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string pszPathRel, int dwReserved);
        void Resolve(IntPtr hwnd, int fFlags);
        void SetPath([MarshalAs(UnmanagedType.LPWStr)] string pszFile);
    }

    public class LinkInfo { public string Target, Args, WorkDir; }

    /// <summary>Shell helpers: icons, display names, shortcuts, file operations.</summary>
    internal static class Shell
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct SHFILEINFO
        {
            public IntPtr hIcon; public int iIcon; public uint dwAttributes;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string szDisplayName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string szTypeName;
        }
        const uint SHGFI_DISPLAYNAME = 0x200, SHGFI_SYSICONINDEX = 0x4000, SHGFI_USEFILEATTRIBUTES = 0x10, SHGFI_PIDL = 0x8;
        const uint FILE_ATTRIBUTE_DIRECTORY = 0x10, FILE_ATTRIBUTE_NORMAL = 0x80;
        const int SHIL_LARGE = 0, SHIL_SMALL = 1, SHIL_EXTRALARGE = 2, SHIL_JUMBO = 4;

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr SHGetFileInfo(string path, uint attr, ref SHFILEINFO sfi, uint cb, uint flags);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode, EntryPoint = "SHGetFileInfoW")]
        static extern IntPtr SHGetFileInfoPidl(IntPtr pidl, uint attr, ref SHFILEINFO sfi, uint cb, uint flags);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        static extern int SHParseDisplayName(string name, IntPtr pbc, out IntPtr pidl, uint sfgaoIn, out uint sfgaoOut);
        [DllImport("ole32.dll")] static extern void CoTaskMemFree(IntPtr p);
        [DllImport("shell32.dll", EntryPoint = "#727")]
        static extern int SHGetImageList(int iImageList, ref Guid riid, out IImageList ppv);

        [StructLayout(LayoutKind.Sequential)] struct ICONINFO { public bool fIcon; public int xHotspot; public int yHotspot; public IntPtr hbmMask; public IntPtr hbmColor; }
        [StructLayout(LayoutKind.Sequential)] struct BITMAP { public int bmType; public int bmWidth; public int bmHeight; public int bmWidthBytes; public short bmPlanes; public short bmBitsPixel; public IntPtr bmBits; }
        [DllImport("user32.dll")] static extern bool GetIconInfo(IntPtr hIcon, out ICONINFO info);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr h);
        [DllImport("gdi32.dll")] static extern int GetObject(IntPtr h, int size, ref BITMAP bm);
        [DllImport("gdi32.dll")] static extern int GetDIBits(IntPtr hdc, IntPtr hbm, int start, int lines, byte[] bits, ref BITMAPINFOHEADER bmi, int usage);
        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);

        // image lists are only touched from the icon worker thread
        static readonly Dictionary<int, IImageList> lists = new Dictionary<int, IImageList>();
        static readonly Regex RxScheme = new Regex(@"^[a-zA-Z][a-zA-Z0-9+.\-]+:", RegexOptions.Compiled);

        public static bool IsUrl(string p)
        {
            return !string.IsNullOrEmpty(p) && RxScheme.IsMatch(p) && !p.StartsWith("shell:", StringComparison.OrdinalIgnoreCase);
        }

        public static bool IsShellPath(string p)
        {
            return !string.IsNullOrEmpty(p) && (p.StartsWith("shell:", StringComparison.OrdinalIgnoreCase) || p.StartsWith("::"));
        }

        static IImageList GetList(int which)
        {
            IImageList il;
            if (lists.TryGetValue(which, out il)) return il;
            Guid iid = new Guid("46EB5926-582E-4017-9FDF-E8998DAA0950");
            try { if (SHGetImageList(which, ref iid, out il) != 0) il = null; } catch { il = null; }
            lists[which] = il;
            return il;
        }

        static int SysIconIndex(string path)
        {
            var sfi = new SHFILEINFO();
            uint cb = (uint)Marshal.SizeOf(typeof(SHFILEINFO));
            if (IsUrl(path))
            {
                SHGetFileInfo(".html", FILE_ATTRIBUTE_NORMAL, ref sfi, cb, SHGFI_SYSICONINDEX | SHGFI_USEFILEATTRIBUTES);
                return sfi.iIcon;
            }
            if (IsShellPath(path))
            {
                IntPtr pidl; uint o;
                if (SHParseDisplayName(path, IntPtr.Zero, out pidl, 0, out o) == 0 && pidl != IntPtr.Zero)
                {
                    try { if (SHGetFileInfoPidl(pidl, 0, ref sfi, cb, SHGFI_SYSICONINDEX | SHGFI_PIDL) != IntPtr.Zero) return sfi.iIcon; }
                    finally { CoTaskMemFree(pidl); }
                }
                return -1;
            }
            if (SHGetFileInfo(path, 0, ref sfi, cb, SHGFI_SYSICONINDEX) != IntPtr.Zero) return sfi.iIcon;
            string ext = "";
            try { ext = Path.GetExtension(path); } catch { }
            bool dir = string.IsNullOrEmpty(ext) || path.EndsWith("\\");
            if (SHGetFileInfo(dir ? "folder" : ext, dir ? FILE_ATTRIBUTE_DIRECTORY : FILE_ATTRIBUTE_NORMAL, ref sfi, cb, SHGFI_SYSICONINDEX | SHGFI_USEFILEATTRIBUTES) != IntPtr.Zero)
                return sfi.iIcon;
            return -1;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct SHSTOCKICONINFO
        {
            public int cbSize; public IntPtr hIcon; public int iSysImageIndex; public int iIcon;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string szPath;
        }
        [DllImport("shell32.dll")] static extern int SHGetStockIconInfo(int siid, uint flags, ref SHSTOCKICONINFO info);

        /// <summary>Loads the shell icon of a path (file, .lnk, folder, URL or shell:AppsFolder item) at exactly px x px.
        /// "stock:31" is one of Windows' own icons (SHSTOCKICONID; 31/32: Recycle Bin empty/full).</summary>
        public static Bitmap LoadIcon(string path, int px)
        {
            int idx = -1, siid;
            if (path.StartsWith("stock:", StringComparison.Ordinal) && int.TryParse(path.Substring(6), out siid))
            {
                var si = new SHSTOCKICONINFO { cbSize = Marshal.SizeOf(typeof(SHSTOCKICONINFO)) };
                if (SHGetStockIconInfo(siid, 0x4000 /* SHGSI_SYSICONINDEX */, ref si) == 0) idx = si.iSysImageIndex;
            }
            else idx = SysIconIndex(path);
            if (idx < 0) return null;
            int small = Native.GetSystemMetrics(49), large = Native.GetSystemMetrics(11);
            int which = px <= small ? SHIL_SMALL : px <= large ? SHIL_LARGE : px <= 48 ? SHIL_EXTRALARGE : SHIL_JUMBO;
            Bitmap raw = FromList(which, idx);
            if (which == SHIL_JUMBO && raw != null && ContentExtent(raw) <= 64) { raw.Dispose(); raw = FromList(SHIL_EXTRALARGE, idx); }
            if (raw == null && which != SHIL_LARGE) raw = FromList(SHIL_LARGE, idx);
            if (raw == null) return null;
            return Resize(raw, px);
        }

        static Bitmap FromList(int which, int idx)
        {
            IImageList il = GetList(which);
            if (il == null) return null;
            IntPtr h;
            if (il.GetIcon(idx, 1 /* ILD_TRANSPARENT */, out h) != 0 || h == IntPtr.Zero) return null;
            try { return IconToBitmap(h); }
            finally { Native.DestroyIcon(h); }
        }

        static Bitmap IconToBitmap(IntPtr hIcon)
        {
            ICONINFO ii;
            if (GetIconInfo(hIcon, out ii))
            {
                try
                {
                    if (ii.hbmColor != IntPtr.Zero)
                    {
                        var bm = new BITMAP();
                        GetObject(ii.hbmColor, Marshal.SizeOf(typeof(BITMAP)), ref bm);
                        int w = bm.bmWidth, h = bm.bmHeight;
                        if (bm.bmBitsPixel == 32 && w > 0 && h > 0)
                        {
                            var bi = new BITMAPINFOHEADER { biSize = 40, biWidth = w, biHeight = -h, biPlanes = 1, biBitCount = 32 };
                            byte[] buf = new byte[w * h * 4];
                            IntPtr dc = GetDC(IntPtr.Zero);
                            try { GetDIBits(dc, ii.hbmColor, 0, h, buf, ref bi, 0); }
                            finally { ReleaseDC(IntPtr.Zero, dc); }
                            bool hasAlpha = false;
                            for (int i = 3; i < buf.Length; i += 4) if (buf[i] != 0) { hasAlpha = true; break; }
                            if (hasAlpha)
                            {
                                var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
                                var d = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
                                for (int y = 0; y < h; y++) Marshal.Copy(buf, y * w * 4, d.Scan0 + y * d.Stride, w * 4);
                                bmp.UnlockBits(d);
                                return bmp;
                            }
                        }
                    }
                }
                finally
                {
                    if (ii.hbmColor != IntPtr.Zero) DeleteObject(ii.hbmColor);
                    if (ii.hbmMask != IntPtr.Zero) DeleteObject(ii.hbmMask);
                }
            }
            using (var ic = Icon.FromHandle(hIcon)) return ic.ToBitmap();
        }

        static Bitmap Resize(Bitmap src, int px)
        {
            var dst = new Bitmap(px, px, PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(dst))
            using (var ia = new ImageAttributes())
            {
                bool same = src.Width == px && src.Height == px;
                g.InterpolationMode = same ? InterpolationMode.NearestNeighbor : InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = same ? PixelOffsetMode.Half : PixelOffsetMode.HighQuality;
                g.CompositingQuality = CompositingQuality.HighQuality;
                ia.SetWrapMode(WrapMode.TileFlipXY);
                g.DrawImage(src, new Rectangle(0, 0, px, px), 0, 0, src.Width, src.Height, GraphicsUnit.Pixel, ia);
            }
            src.Dispose();
            return dst;
        }

        static int ContentExtent(Bitmap b)
        {
            var d = b.LockBits(new Rectangle(0, 0, b.Width, b.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            int max = 0;
            try
            {
                byte[] row = new byte[b.Width * 4];
                for (int y = 0; y < b.Height; y++)
                {
                    Marshal.Copy(d.Scan0 + y * d.Stride, row, 0, row.Length);
                    for (int x = 0; x < b.Width; x++)
                        if (row[x * 4 + 3] > 16) { if (x + 1 > max) max = x + 1; if (y + 1 > max) max = y + 1; }
                }
            }
            finally { b.UnlockBits(d); }
            return max;
        }

        public static string DisplayName(string path)
        {
            try
            {
                var sfi = new SHFILEINFO();
                if (SHGetFileInfo(path, 0, ref sfi, (uint)Marshal.SizeOf(typeof(SHFILEINFO)), SHGFI_DISPLAYNAME) != IntPtr.Zero && !string.IsNullOrEmpty(sfi.szDisplayName))
                    return sfi.szDisplayName;
            }
            catch { }
            return null;
        }

        public static LinkInfo ReadLink(string lnk)
        {
            object o = null;
            try
            {
                o = new CShellLink();
                ((IPersistFile)o).Load(lnk, 0);
                var link = (IShellLinkW)o;
                var li = new LinkInfo();
                var sb = new StringBuilder(2048);
                try { link.GetPath(sb, sb.Capacity, IntPtr.Zero, 0); li.Target = sb.ToString(); } catch { }
                sb.Length = 0;
                try { link.GetArguments(sb, sb.Capacity); li.Args = sb.ToString(); } catch { }
                sb.Length = 0;
                try { link.GetWorkingDirectory(sb, sb.Capacity); li.WorkDir = sb.ToString(); } catch { }
                return li;
            }
            catch { return null; }
            finally { if (o != null) Marshal.ReleaseComObject(o); }
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        static extern bool SHObjectProperties(IntPtr hwnd, int type, string name, string page);

        public static void ShowProperties(string path)
        {
            try { SHObjectProperties(IntPtr.Zero, 2, path, null); } catch { }
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct SHFILEOPSTRUCT
        {
            public IntPtr hwnd; public int wFunc; public string pFrom; public string pTo; public short fFlags;
            [MarshalAs(UnmanagedType.Bool)] public bool fAnyOperationsAborted; public IntPtr hNameMappings; public string lpszProgressTitle;
        }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHFileOperation(ref SHFILEOPSTRUCT op);

        /// <summary>Copies files with the normal Windows progress / conflict dialogs (undoable).</summary>
        public static void CopyFiles(string[] files, string destDir)
        {
            var op = new SHFILEOPSTRUCT { wFunc = 2, pFrom = string.Join("\0", files) + "\0", pTo = destDir + "\0", fFlags = 0x40 };
            SHFileOperation(ref op);
        }

        /// <summary>
        /// Moves files into the Recycle Bin, like dragging them onto it in Explorer: no question, but a warning
        /// when a file cannot go there and would be deleted for good (too big, on a network drive).
        /// </summary>
        public static void RecycleFiles(string[] files)
        {
            const short FO_DELETE = 3, FOF_NOCONFIRMATION = 0x10, FOF_ALLOWUNDO = 0x40, FOF_WANTNUKEWARNING = 0x4000;
            var op = new SHFILEOPSTRUCT { wFunc = FO_DELETE, pFrom = string.Join("\0", files) + "\0", fFlags = FOF_ALLOWUNDO | FOF_NOCONFIRMATION | FOF_WANTNUKEWARNING };
            SHFileOperation(ref op);
        }

        [StructLayout(LayoutKind.Sequential)] struct SHQUERYRBINFO { public int cbSize; public long i64Size; public long i64NumItems; }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHQueryRecycleBin(string root, ref SHQUERYRBINFO info);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHEmptyRecycleBin(IntPtr hwnd, string root, uint flags);

        /// <summary>Items and bytes in the Recycle Bins of all drives. Looks at every drive, so not on the UI thread.</summary>
        public static bool QueryRecycleBin(out long items, out long bytes)
        {
            var q = new SHQUERYRBINFO { cbSize = Marshal.SizeOf(typeof(SHQUERYRBINFO)) };
            bool ok = SHQueryRecycleBin(null, ref q) == 0;
            items = q.i64NumItems; bytes = q.i64Size;
            return ok;
        }

        /// <summary>Empties the Recycle Bin; Windows asks first, as on the desktop.</summary>
        public static void EmptyRecycleBin(IntPtr owner)
        {
            SHEmptyRecycleBin(owner, null, 0);
        }

        /// <summary>Shows the desktop, or brings the windows back, like Win+D.</summary>
        public static void ToggleDesktop()
        {
            Type t = Type.GetTypeFromProgID("Shell.Application");
            object shell = Activator.CreateInstance(t);
            try { t.InvokeMember("ToggleDesktop", System.Reflection.BindingFlags.InvokeMethod, null, shell, null); }
            finally { Marshal.ReleaseComObject(shell); }
        }
    }

    /// <summary>
    /// Reads the folder toolbars of the Windows 10 taskbar (e.g. "Tools") with their buttons in the
    /// order the taskbar shows them, through the accessibility interface (MSAA) of the toolbar window.
    /// Returns nothing on Windows 11 or when no toolbar is shown.
    /// </summary>
    internal static class TaskbarToolbars
    {
        public class Bar
        {
            public string Title;
            public List<string> Names = new List<string>();
        }

        delegate bool EnumProc(IntPtr hwnd, IntPtr lParam);
        [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr parent, EnumProc proc, IntPtr lParam);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string cls, string title);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr hwnd, StringBuilder s, int n);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr hwnd, StringBuilder s, int n);
        [DllImport("user32.dll")] static extern IntPtr GetParent(IntPtr hwnd);
        [DllImport("oleacc.dll")]
        static extern int AccessibleObjectFromWindow(IntPtr hwnd, uint objectId, ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out object acc);

        const uint OBJID_CLIENT = 0xFFFFFFFC;
        static Guid IID_IAccessible = new Guid("618736E0-3C3D-11CF-810C-00AA00389B71");

        static string ClassOf(IntPtr h) { var s = new StringBuilder(128); GetClassName(h, s, s.Capacity); return s.ToString(); }
        static string TextOf(IntPtr h) { var s = new StringBuilder(256); GetWindowText(h, s, s.Capacity); return s.ToString(); }

        static bool InNotificationArea(IntPtr h, IntPtr tray)
        {
            for (IntPtr p = GetParent(h); p != IntPtr.Zero && p != tray; p = GetParent(p))
                if (ClassOf(p) == "TrayNotifyWnd") return true;
            return false;
        }

        public static List<Bar> Read()
        {
            var bars = new List<Bar>();
            try
            {
                IntPtr tray = FindWindow("Shell_TrayWnd", null);
                if (tray == IntPtr.Zero) return bars;
                var toolbars = new List<IntPtr>();
                EnumChildWindows(tray, (h, l) =>
                {
                    if (ClassOf(h) == "ToolbarWindow32" && !InNotificationArea(h, tray)) toolbars.Add(h);
                    return true;
                }, IntPtr.Zero);
                foreach (var h in toolbars)
                {
                    object o;
                    if (AccessibleObjectFromWindow(h, OBJID_CLIENT, ref IID_IAccessible, out o) != 0 || o == null) continue;
                    try
                    {
                        var acc = o as Accessibility.IAccessible;
                        if (acc == null) continue;
                        var bar = new Bar { Title = TextOf(h) };
                        int n = acc.accChildCount;
                        for (int i = 1; i <= n; i++)
                        {
                            string name = null;
                            try { name = acc.get_accName(i); } catch { }
                            if (!string.IsNullOrEmpty(name)) bar.Names.Add(name);
                        }
                        if (bar.Names.Count > 0) bars.Add(bar);
                    }
                    catch { }
                    finally { Marshal.ReleaseComObject(o); }
                }
            }
            catch { }
            return bars;
        }
    }
}
