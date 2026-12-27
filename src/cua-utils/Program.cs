using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace AntigravityCuaUtils
{
    internal static class Native
    {
        public const uint CF_UNICODETEXT = 13;
        public const uint GMEM_MOVEABLE = 0x0002;
        public const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;

        public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [StructLayout(LayoutKind.Sequential)]
        public struct RECT
        {
            public int Left, Top, Right, Bottom;
        }

        [DllImport("shcore.dll")]
        public static extern int SetProcessDpiAwareness(int awareness);

        [DllImport("user32.dll")]
        public static extern bool SetProcessDPIAware();

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool OpenClipboard(IntPtr hWndNewOwner);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool CloseClipboard();

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool EmptyClipboard();

        [DllImport("user32.dll", SetLastError = true)]
        public static extern IntPtr GetClipboardData(uint uFormat);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern IntPtr SetClipboardData(uint uFormat, IntPtr hMem);

        [DllImport("user32.dll")]
        public static extern bool IsClipboardFormatAvailable(uint format);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern uint RegisterClipboardFormat(string lpszFormat);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern IntPtr GlobalAlloc(uint uFlags, UIntPtr dwBytes);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern IntPtr GlobalLock(IntPtr hMem);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool GlobalUnlock(IntPtr hMem);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern UIntPtr GlobalSize(IntPtr hMem);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern IntPtr GlobalFree(IntPtr hMem);

        [DllImport("user32.dll")]
        public static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

        [DllImport("user32.dll")]
        public static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern int GetWindowTextLength(IntPtr hWnd);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

        [DllImport("user32.dll")]
        public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern IntPtr OpenProcess(uint dwDesiredAccess, bool bInheritHandle, uint dwProcessId);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern bool QueryFullProcessImageName(IntPtr hProcess, uint dwFlags, StringBuilder lpExeName, ref uint lpdwSize);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool CloseHandle(IntPtr hObject);
    }

    internal static class Program
    {
        private static readonly string TempDir = Path.GetTempPath();
        private static readonly string DefaultClipPath = Path.Combine(TempDir, "agy_cua_clipboard_backup.json");
        private static readonly string WorkspaceHintPath = Path.Combine(TempDir, "agy_cua_workspace.txt");
        private static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = 32 * 1024 * 1024 };
        private static readonly UTF8Encoding Utf8NoBom = new UTF8Encoding(false);

        private static void EnableDpi()
        {
            try { Native.SetProcessDpiAwareness(2); }
            catch
            {
                try { Native.SetProcessDpiAwareness(1); }
                catch
                {
                    try { Native.SetProcessDPIAware(); } catch { }
                }
            }
        }

        private static List<string> GetAbortFlagPaths()
        {
            var list = new List<string>
            {
                Path.Combine(TempDir, "agy_cua_abort.flag"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".dsh", "cua-mcp", "workspace", ".cua_abort.flag"),
            };
            try
            {
                if (File.Exists(WorkspaceHintPath))
                {
                    string ws = File.ReadAllText(WorkspaceHintPath, Utf8NoBom).Trim();
                    if (!string.IsNullOrEmpty(ws))
                    {
                        string p = Path.Combine(ws, ".cua_abort.flag");
                        if (!list.Contains(p)) list.Add(p);
                    }
                }
            }
            catch { }
            return list;
        }

        private static byte[] ReadClipboardRaw(uint fmt)
        {
            if (!Native.IsClipboardFormatAvailable(fmt)) return null;
            IntPtr handle = Native.GetClipboardData(fmt);
            if (handle == IntPtr.Zero) return null;
            ulong size = Native.GlobalSize(handle).ToUInt64();
            if (size == 0 || size > 64UL * 1024 * 1024) return null;
            IntPtr ptr = Native.GlobalLock(handle);
            if (ptr == IntPtr.Zero) return null;
            try
            {
                byte[] buf = new byte[(int)size];
                Marshal.Copy(ptr, buf, 0, buf.Length);
                return buf;
            }
            finally
            {
                Native.GlobalUnlock(handle);
            }
        }

        private static bool WriteClipboardRaw(uint fmt, byte[] data)
        {
            IntPtr hmem = Native.GlobalAlloc(Native.GMEM_MOVEABLE, (UIntPtr)data.Length);
            if (hmem == IntPtr.Zero) return false;
            IntPtr ptr = Native.GlobalLock(hmem);
            if (ptr == IntPtr.Zero) { Native.GlobalFree(hmem); return false; }
            try { Marshal.Copy(data, 0, ptr, data.Length); }
            finally { Native.GlobalUnlock(hmem); }
            if (Native.SetClipboardData(fmt, hmem) == IntPtr.Zero) { Native.GlobalFree(hmem); return false; }
            return true;
        }

        private static Dictionary<string, object> CmdClipboardBackup(string path)
        {
            uint cfHtml = Native.RegisterClipboardFormat("HTML Format");
            if (!Native.OpenClipboard(IntPtr.Zero)) return new Dictionary<string, object> { ["ok"] = false, ["error"] = "OpenClipboard failed" };
            try
            {
                var entries = new List<Dictionary<string, object>>();
                var formats = new List<string>();
                foreach (var pair in new[] { Tuple.Create("unicode", Native.CF_UNICODETEXT), Tuple.Create("html", cfHtml) })
                {
                    byte[] raw = ReadClipboardRaw(pair.Item2);
                    if (raw != null)
                    {
                        entries.Add(new Dictionary<string, object>
                        {
                            ["name"] = pair.Item1,
                            ["data_b64"] = Convert.ToBase64String(raw),
                            ["bytes"] = raw.Length,
                        });
                        formats.Add(pair.Item1);
                    }
                }
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                File.WriteAllText(path, Json.Serialize(new Dictionary<string, object> { ["entries"] = entries }), Utf8NoBom);
                return new Dictionary<string, object> { ["ok"] = true, ["path"] = path, ["formats"] = formats };
            }
            finally { Native.CloseClipboard(); }
        }

        private static Dictionary<string, object> CmdClipboardRestore(string path)
        {
            if (!File.Exists(path)) return new Dictionary<string, object> { ["ok"] = false, ["error"] = "Backup file not found: " + path };
            var payload = Json.Deserialize<Dictionary<string, object>>(File.ReadAllText(path, Utf8NoBom));
            var entries = payload != null && payload.ContainsKey("entries") ? payload["entries"] as System.Collections.ArrayList : null;
            uint cfHtml = Native.RegisterClipboardFormat("HTML Format");
            if (!Native.OpenClipboard(IntPtr.Zero)) return new Dictionary<string, object> { ["ok"] = false, ["error"] = "OpenClipboard failed" };
            try
            {
                Native.EmptyClipboard();
                var restored = new List<string>();
                if (entries != null)
                {
                    foreach (object item in entries)
                    {
                        var entry = item as Dictionary<string, object>;
                        if (entry == null) continue;
                        string name = Convert.ToString(entry["name"]);
                        uint fmt = name == "unicode" ? Native.CF_UNICODETEXT : (name == "html" ? cfHtml : 0u);
                        if (fmt != 0)
                        {
                            byte[] raw = Convert.FromBase64String(Convert.ToString(entry["data_b64"]));
                            if (WriteClipboardRaw(fmt, raw)) restored.Add(name);
                        }
                    }
                }
                return new Dictionary<string, object> { ["ok"] = true, ["restored"] = restored };
            }
            finally { Native.CloseClipboard(); }
        }

        private static Dictionary<string, object> CmdClipboardGet()
        {
            if (!Native.OpenClipboard(IntPtr.Zero)) return new Dictionary<string, object> { ["ok"] = false, ["error"] = "OpenClipboard failed" };
            try
            {
                byte[] raw = ReadClipboardRaw(Native.CF_UNICODETEXT);
                if (raw == null) return new Dictionary<string, object> { ["ok"] = true, ["text"] = null };
                string text = Encoding.Unicode.GetString(raw);
                int nul = text.IndexOf('\0');
                if (nul >= 0) text = text.Substring(0, nul);
                return new Dictionary<string, object> { ["ok"] = true, ["text"] = text, ["length"] = text.Length };
            }
            finally { Native.CloseClipboard(); }
        }

        private static Bitmap OverlayGrid(Bitmap src, int step, int major)
        {
            var bmp = new Bitmap(src.Width, src.Height, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.DrawImage(src, 0, 0, src.Width, src.Height);
                g.SmoothingMode = SmoothingMode.None;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

                using (var minorPen = new Pen(Color.FromArgb(90, 56, 189, 248), 1f))
                using (var majorPen = new Pen(Color.FromArgb(160, 255, 64, 64), 1f))
                using (var bgBrush = new SolidBrush(Color.FromArgb(215, 11, 18, 32)))
                using (var labelBrush = new SolidBrush(Color.FromArgb(255, 255, 255, 120)))
                using (var tagBrush = new SolidBrush(Color.FromArgb(255, 134, 239, 172)))
                using (var font = new Font("Consolas", 10f, FontStyle.Bold))
                {
                    Action<int, int, string, Brush> drawLabel = (px, py, text, brush) =>
                    {
                        SizeF sz = g.MeasureString(text, font);
                        int tw = (int)Math.Ceiling(sz.Width);
                        int th = (int)Math.Ceiling(sz.Height);
                        int bx = Math.Max(0, Math.Min(bmp.Width - tw - 4, px));
                        int by = Math.Max(0, Math.Min(bmp.Height - th - 2, py));
                        g.FillRectangle(bgBrush, bx, by, tw + 4, th + 2);
                        g.DrawString(text, font, brush, bx + 2, by + 1);
                    };

                    for (int x = 0; x < bmp.Width; x += step)
                    {
                        bool isMajor = (x % major == 0);
                        g.DrawLine(isMajor ? majorPen : minorPen, x, 0, x, bmp.Height);
                        if (isMajor && x > 0)
                        {
                            string lbl = x.ToString();
                            drawLabel(x + 2, 2, lbl, labelBrush);
                            drawLabel(x + 2, bmp.Height - 20, lbl, labelBrush);
                        }
                    }

                    for (int y = 0; y < bmp.Height; y += step)
                    {
                        bool isMajor = (y % major == 0);
                        g.DrawLine(isMajor ? majorPen : minorPen, 0, y, bmp.Width, y);
                        if (isMajor && y > 0)
                        {
                            string lbl = y.ToString();
                            drawLabel(2, y + 2, lbl, labelBrush);
                            drawLabel(bmp.Width - 52, y + 2, lbl, labelBrush);
                        }
                    }

                    drawLabel(2, 2, bmp.Width + "x" + bmp.Height + " grid=" + step + "/" + major + "px", tagBrush);
                }
            }
            return bmp;
        }

        private static Dictionary<string, object> CmdGridImage(string input, string output, int step, int major)
        {
            byte[] bytes = File.ReadAllBytes(input);
            using (var ms = new MemoryStream(bytes))
            using (var src = new Bitmap(ms))
            using (var gridded = OverlayGrid(src, step, major))
            {
                string dir = Path.GetDirectoryName(output);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                gridded.Save(output, ImageFormat.Png);
                return new Dictionary<string, object>
                {
                    ["ok"] = true,
                    ["input"] = input,
                    ["output"] = output,
                    ["width"] = gridded.Width,
                    ["height"] = gridded.Height,
                };
            }
        }

        private static Dictionary<string, object> CmdScreenCapture(string output, bool grid, int step, int major, string region)
        {
            EnableDpi();
            Rectangle bounds = SystemInformation.VirtualScreen;
            if (!string.IsNullOrEmpty(region))
            {
                string[] parts = region.Split(',');
                if (parts.Length != 4) throw new ArgumentException("--region must be x,y,w,h");
                bounds = new Rectangle(int.Parse(parts[0]), int.Parse(parts[1]), int.Parse(parts[2]), int.Parse(parts[3]));
            }
            using (var raw = new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format32bppArgb))
            {
                using (var g = Graphics.FromImage(raw))
                {
                    g.CopyFromScreen(bounds.X, bounds.Y, 0, 0, bounds.Size, CopyPixelOperation.SourceCopy);
                }
                using (var finalBmp = grid ? OverlayGrid(raw, step, major) : new Bitmap(raw))
                {
                    string dir = Path.GetDirectoryName(output);
                    if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                    finalBmp.Save(output, ImageFormat.Png);
                    return new Dictionary<string, object>
                    {
                        ["ok"] = true,
                        ["output"] = output,
                        ["width"] = finalBmp.Width,
                        ["height"] = finalBmp.Height,
                        ["bounds"] = new Dictionary<string, object> { ["x"] = bounds.X, ["y"] = bounds.Y, ["width"] = bounds.Width, ["height"] = bounds.Height },
                        ["grid"] = grid,
                    };
                }
            }
        }

        private static string GetProcessName(uint pid)
        {
            IntPtr h = Native.OpenProcess(Native.PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
            if (h == IntPtr.Zero) return "";
            try
            {
                var sb = new StringBuilder(512);
                uint size = (uint)sb.Capacity;
                if (Native.QueryFullProcessImageName(h, 0, sb, ref size))
                {
                    return Path.GetFileName(sb.ToString());
                }
                return "";
            }
            finally { Native.CloseHandle(h); }
        }

        private static Dictionary<string, object> CmdListWindows(string filter, bool includePopups)
        {
            EnableDpi();
            var list = new List<Dictionary<string, object>>();
            string needle = string.IsNullOrEmpty(filter) ? null : filter.ToLowerInvariant();
            Native.EnumWindows((hwnd, lparam) =>
            {
                if (!Native.IsWindowVisible(hwnd)) return true;
                if (!Native.GetWindowRect(hwnd, out var rect)) return true;
                int w = rect.Right - rect.Left;
                int h = rect.Bottom - rect.Top;
                if (w <= 1 || h <= 1) return true;

                int tlen = Native.GetWindowTextLength(hwnd);
                var tsb = new StringBuilder(tlen + 1);
                Native.GetWindowText(hwnd, tsb, tsb.Capacity);
                string title = tsb.ToString();

                var csb = new StringBuilder(256);
                Native.GetClassName(hwnd, csb, csb.Capacity);
                string cls = csb.ToString();

                if (!includePopups && string.IsNullOrEmpty(title)) return true;

                Native.GetWindowThreadProcessId(hwnd, out uint pid);
                string proc = GetProcessName(pid);

                if (needle != null &&
                    !title.ToLowerInvariant().Contains(needle) &&
                    !proc.ToLowerInvariant().Contains(needle) &&
                    !cls.ToLowerInvariant().Contains(needle))
                {
                    return true;
                }

                list.Add(new Dictionary<string, object>
                {
                    ["hwnd"] = hwnd.ToInt64(),
                    ["pid"] = (long)pid,
                    ["process"] = proc,
                    ["class"] = cls,
                    ["title"] = title,
                    ["bounds"] = new Dictionary<string, object> { ["x"] = rect.Left, ["y"] = rect.Top, ["width"] = w, ["height"] = h },
                });
                return true;
            }, IntPtr.Zero);

            return new Dictionary<string, object> { ["ok"] = true, ["count"] = list.Count, ["windows"] = list };
        }

        private static string GetArg(string[] args, string flag, string fallback = null)
        {
            for (int i = 1; i < args.Length - 1; i++)
            {
                if (string.Equals(args[i], flag, StringComparison.OrdinalIgnoreCase)) return args[i + 1];
            }
            return fallback;
        }

        private static bool HasFlag(string[] args, string flag)
        {
            for (int i = 1; i < args.Length; i++)
            {
                if (string.Equals(args[i], flag, StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        private static void WriteJson(Dictionary<string, object> obj)
        {
            using (var stdout = Console.OpenStandardOutput())
            {
                byte[] bytes = Utf8NoBom.GetBytes(Json.Serialize(obj) + Environment.NewLine);
                stdout.Write(bytes, 0, bytes.Length);
                stdout.Flush();
            }
        }

        [STAThread]
        private static int Main(string[] args)
        {
            if (args.Length == 0)
            {
                WriteJson(new Dictionary<string, object>
                {
                    ["ok"] = false,
                    ["usage"] = "cua-utils.exe <clipboard-backup|clipboard-restore|clipboard-get|grid-image|screen-capture|list-windows|abort-status|abort-clear> [options]",
                });
                return 1;
            }

            try
            {
                string cmd = args[0].ToLowerInvariant();
                Dictionary<string, object> res;
                switch (cmd)
                {
                    case "clipboard-backup":
                        res = CmdClipboardBackup(GetArg(args, "--file", DefaultClipPath));
                        break;
                    case "clipboard-restore":
                        res = CmdClipboardRestore(GetArg(args, "--file", DefaultClipPath));
                        break;
                    case "clipboard-get":
                        res = CmdClipboardGet();
                        break;
                    case "grid-image":
                        res = CmdGridImage(
                            GetArg(args, "--input") ?? throw new ArgumentException("--input required"),
                            GetArg(args, "--output") ?? throw new ArgumentException("--output required"),
                            int.Parse(GetArg(args, "--step", "100")),
                            int.Parse(GetArg(args, "--major", "200")));
                        break;
                    case "screen-capture":
                        res = CmdScreenCapture(
                            GetArg(args, "--output") ?? throw new ArgumentException("--output required"),
                            HasFlag(args, "--grid"),
                            int.Parse(GetArg(args, "--step", "100")),
                            int.Parse(GetArg(args, "--major", "200")),
                            GetArg(args, "--region", null));
                        break;
                    case "list-windows":
                        res = CmdListWindows(GetArg(args, "--filter", null), HasFlag(args, "--include-popups"));
                        break;
                    case "abort-status":
                    {
                        var active = new List<string>();
                        foreach (string p in GetAbortFlagPaths()) if (File.Exists(p)) active.Add(p);
                        res = new Dictionary<string, object> { ["ok"] = true, ["aborted"] = active.Count > 0, ["flags"] = active };
                        break;
                    }
                    case "abort-clear":
                    {
                        var cleared = new List<string>();
                        foreach (string p in GetAbortFlagPaths())
                        {
                            if (File.Exists(p)) { File.Delete(p); cleared.Add(p); }
                        }
                        res = new Dictionary<string, object> { ["ok"] = true, ["cleared"] = cleared };
                        break;
                    }
                    default:
                        res = new Dictionary<string, object> { ["ok"] = false, ["error"] = "Unknown command: " + cmd };
                        break;
                }
                WriteJson(res);
                return res.ContainsKey("ok") && Convert.ToBoolean(res["ok"]) ? 0 : 1;
            }
            catch (Exception ex)
            {
                WriteJson(new Dictionary<string, object> { ["ok"] = false, ["error"] = ex.Message });
                return 1;
            }
        }
    }
}
