using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace AntigravityCuaHudOverlay
{
    internal static class Native
    {
        public const int WS_EX_LAYERED = 0x00080000;
        public const int WS_EX_TRANSPARENT = 0x00000020;
        public const int WS_EX_TOPMOST = 0x00000008;
        public const int WS_EX_TOOLWINDOW = 0x00000080;
        public const int WS_EX_NOACTIVATE = 0x08000000;

        public const uint SWP_NOMOVE = 0x0002;
        public const uint SWP_NOSIZE = 0x0001;
        public const uint SWP_NOACTIVATE = 0x0010;
        public const uint SWP_SHOWWINDOW = 0x0040;
        public static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);

        public const uint WDA_EXCLUDEFROMCAPTURE = 0x11;

        [DllImport("shcore.dll")]
        public static extern int SetProcessDpiAwareness(int awareness);

        [DllImport("user32.dll")]
        public static extern bool SetProcessDPIAware();

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool SetWindowDisplayAffinity(IntPtr hWnd, uint dwAffinity);
    }

    internal static class Program
    {
        private static readonly string TempDir = Path.GetTempPath();
        private static readonly string StatePath = Path.Combine(TempDir, "agy_cua_hud.json");
        private static readonly string PidPath = Path.Combine(TempDir, "agy_cua_hud.pid");
        private static readonly string LogPath = Path.Combine(TempDir, "agy_cua_hud.log");
        private static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = 4 * 1024 * 1024 };
        private static readonly UTF8Encoding Utf8NoBom = new UTF8Encoding(false);

        private static void Log(string msg)
        {
            try
            {
                File.AppendAllText(LogPath, DateTime.Now.ToString("HH:mm:ss") + " [overlay] " + msg + Environment.NewLine, Utf8NoBom);
            }
            catch { }
        }

        private static double UnixNow()
        {
            return (DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;
        }

        private static string GetStr(Dictionary<string, object> d, string key)
        {
            if (d != null && d.TryGetValue(key, out object v) && v != null)
            {
                return Convert.ToString(v) ?? "";
            }
            return "";
        }

        private static void EnableDpiAwareness()
        {
            try { Native.SetProcessDpiAwareness(1); }
            catch
            {
                try { Native.SetProcessDPIAware(); } catch { }
            }
        }

        [STAThread]
        private static int Main()
        {
            bool createdNew;
            using (var mutex = new Mutex(true, "Local\\AntigravityCuaHudOverlay", out createdNew))
            {
                if (!createdNew) return 0;
                EnableDpiAwareness();
                int pid = Process.GetCurrentProcess().Id;
                try { File.WriteAllText(PidPath, pid.ToString(), Utf8NoBom); } catch { }

                try
                {
                    Application.EnableVisualStyles();
                    Application.SetCompatibleTextRenderingDefault(false);
                    Application.Run(new HudOverlayForm());
                }
                catch (Exception ex)
                {
                    Log("error: " + ex);
                }
                finally
                {
                    try
                    {
                        if (File.Exists(PidPath) && File.ReadAllText(PidPath, Utf8NoBom).Trim() == pid.ToString())
                        {
                            File.Delete(PidPath);
                        }
                    }
                    catch { }
                }
                return 0;
            }
        }

        private sealed class EdgeStripForm : Form
        {
            protected override bool ShowWithoutActivation => true;

            protected override CreateParams CreateParams
            {
                get
                {
                    var cp = base.CreateParams;
                    cp.ExStyle |= Native.WS_EX_LAYERED | Native.WS_EX_TRANSPARENT | Native.WS_EX_TOPMOST | Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE;
                    return cp;
                }
            }

            public EdgeStripForm(Rectangle bounds)
            {
                FormBorderStyle = FormBorderStyle.None;
                StartPosition = FormStartPosition.Manual;
                ShowInTaskbar = false;
                TopMost = true;
                Opacity = 0.88;
                BackColor = ColorTranslator.FromHtml("#2563EB");
                Bounds = bounds;
            }

            protected override void OnHandleCreated(EventArgs e)
            {
                base.OnHandleCreated(e);
                Native.SetWindowDisplayAffinity(Handle, Native.WDA_EXCLUDEFROMCAPTURE);
            }
        }

        private sealed class HudOverlayForm : Form
        {
            private const int EdgeThickness = 6;
            private readonly Panel _inner;
            private readonly Label _dot;
            private readonly Label _title;
            private readonly Label _desc;
            private readonly List<EdgeStripForm> _edges = new List<EdgeStripForm>();
            private readonly System.Windows.Forms.Timer _timer;
            private readonly Color[] _pulseColors =
            {
                ColorTranslator.FromHtml("#2563EB"),
                ColorTranslator.FromHtml("#3B82F6"),
                ColorTranslator.FromHtml("#38BDF8"),
                ColorTranslator.FromHtml("#60A5FA"),
                ColorTranslator.FromHtml("#38BDF8"),
                ColorTranslator.FromHtml("#3B82F6"),
            };
            private readonly Color _doneColor = ColorTranslator.FromHtml("#22C55E");
            private readonly Rectangle _screenBounds;
            private int _pulseIdx;

            protected override bool ShowWithoutActivation => true;

            protected override CreateParams CreateParams
            {
                get
                {
                    var cp = base.CreateParams;
                    cp.ExStyle |= Native.WS_EX_LAYERED | Native.WS_EX_TRANSPARENT | Native.WS_EX_TOPMOST | Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE;
                    return cp;
                }
            }

            public HudOverlayForm()
            {
                _screenBounds = Screen.PrimaryScreen.Bounds;
                FormBorderStyle = FormBorderStyle.None;
                StartPosition = FormStartPosition.Manual;
                ShowInTaskbar = false;
                TopMost = true;
                Opacity = 0.96;
                BackColor = ColorTranslator.FromHtml("#38BDF8");
                Padding = new Padding(3);
                AutoSize = true;
                AutoSizeMode = AutoSizeMode.GrowAndShrink;

                _inner = new Panel
                {
                    BackColor = ColorTranslator.FromHtml("#0B1220"),
                    Padding = new Padding(20, 10, 20, 10),
                    AutoSize = true,
                    AutoSizeMode = AutoSizeMode.GrowAndShrink,
                    Dock = DockStyle.Fill,
                };

                var layout = new TableLayoutPanel
                {
                    ColumnCount = 2,
                    RowCount = 2,
                    AutoSize = true,
                    AutoSizeMode = AutoSizeMode.GrowAndShrink,
                    BackColor = Color.Transparent,
                    Margin = Padding.Empty,
                    Padding = Padding.Empty,
                };

                _dot = new Label
                {
                    Text = "●",
                    ForeColor = ColorTranslator.FromHtml("#38BDF8"),
                    BackColor = Color.Transparent,
                    Font = new Font("Segoe UI", 13f, FontStyle.Bold),
                    AutoSize = true,
                    Margin = new Padding(0, 0, 8, 0),
                };

                _title = new Label
                {
                    Text = "Antigravity 正在使用 Computer Use · 请暂勿操作键鼠",
                    ForeColor = Color.White,
                    BackColor = Color.Transparent,
                    Font = new Font("Microsoft YaHei UI", 11.5f, FontStyle.Bold),
                    AutoSize = true,
                    Margin = Padding.Empty,
                };

                _desc = new Label
                {
                    Text = "正在准备桌面操作…",
                    ForeColor = ColorTranslator.FromHtml("#BAE6FD"),
                    BackColor = Color.Transparent,
                    Font = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Regular),
                    AutoSize = true,
                    Margin = new Padding(0, 3, 0, 0),
                };

                layout.Controls.Add(_dot, 0, 0);
                layout.Controls.Add(_title, 1, 0);
                layout.Controls.Add(_desc, 1, 1);
                _inner.Controls.Add(layout);
                Controls.Add(_inner);

                int sx = _screenBounds.X;
                int sy = _screenBounds.Y;
                int sw = _screenBounds.Width;
                int sh = _screenBounds.Height;
                _edges.Add(new EdgeStripForm(new Rectangle(sx, sy, sw, EdgeThickness)));
                _edges.Add(new EdgeStripForm(new Rectangle(sx, sy + Math.Max(0, sh - EdgeThickness), sw, EdgeThickness)));
                _edges.Add(new EdgeStripForm(new Rectangle(sx, sy, EdgeThickness, sh)));
                _edges.Add(new EdgeStripForm(new Rectangle(sx + Math.Max(0, sw - EdgeThickness), sy, EdgeThickness, sh)));

                _timer = new System.Windows.Forms.Timer { Interval = 160 };
                _timer.Tick += OnTick;
            }

            protected override void OnHandleCreated(EventArgs e)
            {
                base.OnHandleCreated(e);
                Native.SetWindowDisplayAffinity(Handle, Native.WDA_EXCLUDEFROMCAPTURE);
            }

            protected override void OnShown(EventArgs e)
            {
                base.OnShown(e);
                foreach (var edge in _edges)
                {
                    edge.Show();
                    Native.SetWindowPos(edge.Handle, Native.HWND_TOPMOST, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE | Native.SWP_SHOWWINDOW);
                }
                Recenter();
                _timer.Start();
            }

            private void Recenter()
            {
                int x = _screenBounds.X + Math.Max(0, (_screenBounds.Width - Width) / 2);
                int y = _screenBounds.Y + 20;
                Location = new Point(x, y);
                Native.SetWindowPos(Handle, Native.HWND_TOPMOST, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE | Native.SWP_SHOWWINDOW);
            }

            private void OnTick(object sender, EventArgs e)
            {
                Dictionary<string, object> st = null;
                try
                {
                    if (File.Exists(StatePath))
                    {
                        st = Json.Deserialize<Dictionary<string, object>>(File.ReadAllText(StatePath, Utf8NoBom));
                    }
                }
                catch { }

                double now = UnixNow();
                bool forceClose = st == null || (st.ContainsKey("forceClose") && Convert.ToBoolean(st["forceClose"]));
                double expiresAt = (st != null && st.ContainsKey("expiresAt")) ? Convert.ToDouble(st["expiresAt"]) : 0;

                if (forceClose || now >= expiresAt)
                {
                    _timer.Stop();
                    Close();
                    return;
                }

                bool active = st.ContainsKey("active") && Convert.ToBoolean(st["active"]);
                string desc = GetStr(st, "description").Trim();
                if (desc.Length > 64) desc = desc.Substring(0, 63) + "…";

                if (active)
                {
                    _pulseIdx = (_pulseIdx + 1) % _pulseColors.Length;
                    Color c = _pulseColors[_pulseIdx];
                    BackColor = c;
                    foreach (var edge in _edges) edge.BackColor = c;
                    _title.Text = "Antigravity 正在使用 Computer Use · 请暂勿操作键鼠";
                    _title.ForeColor = Color.White;
                    _desc.Text = string.IsNullOrEmpty(desc) ? "正在操控桌面应用…" : desc;
                    _desc.ForeColor = ColorTranslator.FromHtml("#BAE6FD");
                    _dot.ForeColor = c;
                }
                else
                {
                    BackColor = _doneColor;
                    foreach (var edge in _edges) edge.BackColor = _doneColor;
                    _title.Text = "Antigravity Computer Use 本步已完成";
                    _title.ForeColor = ColorTranslator.FromHtml("#86EFAC");
                    _desc.Text = string.IsNullOrEmpty(desc) ? "即将释放桌面控制" : desc;
                    _desc.ForeColor = ColorTranslator.FromHtml("#BBF7D0");
                    _dot.ForeColor = ColorTranslator.FromHtml("#4ADE80");
                }

                Recenter();
            }

            protected override void OnFormClosed(FormClosedEventArgs e)
            {
                _timer.Stop();
                foreach (var edge in _edges)
                {
                    try { edge.Close(); edge.Dispose(); } catch { }
                }
                base.OnFormClosed(e);
            }
        }
    }
}
