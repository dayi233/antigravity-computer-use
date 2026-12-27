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

        public const int VK_CONTROL = 0x11;
        public const int VK_MENU = 0x12; // Alt
        public const int VK_SHIFT = 0x10;
        public const int VK_ESCAPE = 0x1B;
        public const int VK_PAUSE = 0x13;

        [DllImport("shcore.dll")]
        public static extern int SetProcessDpiAwareness(int awareness);

        [DllImport("user32.dll")]
        public static extern bool SetProcessDPIAware();

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool SetWindowDisplayAffinity(IntPtr hWnd, uint dwAffinity);

        [DllImport("user32.dll")]
        public static extern short GetAsyncKeyState(int vKey);
    }

    internal static class Program
    {
        private static readonly string TempDir = Path.GetTempPath();
        private static readonly string StatePath = Path.Combine(TempDir, "agy_cua_hud.json");
        private static readonly string PidPath = Path.Combine(TempDir, "agy_cua_hud.pid");
        private static readonly string LogPath = Path.Combine(TempDir, "agy_cua_hud.log");
        private static readonly string WorkspaceHintPath = Path.Combine(TempDir, "agy_cua_workspace.txt");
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
            try { Native.SetProcessDpiAwareness(2); } // Per-Monitor DPI Aware
            catch
            {
                try { Native.SetProcessDpiAwareness(1); }
                catch
                {
                    try { Native.SetProcessDPIAware(); } catch { }
                }
            }
        }

        private static void WriteState(Dictionary<string, object> payload)
        {
            try
            {
                string tmp = Path.Combine(TempDir, "agy_cua_hud.ov." + Process.GetCurrentProcess().Id + ".tmp");
                File.WriteAllText(tmp, Json.Serialize(payload), Utf8NoBom);
                if (File.Exists(StatePath))
                {
                    try { File.Replace(tmp, StatePath, null); return; } catch { }
                    try { File.Delete(StatePath); } catch { }
                }
                File.Move(tmp, StatePath);
            }
            catch (Exception ex)
            {
                Log("write_state err: " + ex.Message);
            }
        }

        private static void TriggerEmergencyStop(string source)
        {
            double now = UnixNow();
            string reason = "用户通过 " + source + " 触发急停 (" + DateTime.Now.ToString("HH:mm:ss") + ")";
            var targets = new List<string>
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
                        string wsFlag = Path.Combine(ws, ".cua_abort.flag");
                        if (!targets.Contains(wsFlag)) targets.Add(wsFlag);
                    }
                }
            }
            catch { }

            foreach (string flag in targets)
            {
                try
                {
                    string parent = Path.GetDirectoryName(flag);
                    if (!string.IsNullOrEmpty(parent) && !Directory.Exists(parent)) Directory.CreateDirectory(parent);
                    File.WriteAllText(flag, reason, Utf8NoBom);
                }
                catch { }
            }

            WriteState(new Dictionary<string, object>
            {
                ["active"] = false,
                ["forceClose"] = false,
                ["aborted"] = true,
                ["mode"] = "aborted",
                ["description"] = "已触发急停 · 桌面控制权已立即归还给您",
                ["updatedAt"] = now,
                ["expiresAt"] = now + 2.2,
            });
            Log("EMERGENCY STOP triggered via " + source);
        }

        private static bool HotkeyTriggered()
        {
            try
            {
                if ((Native.GetAsyncKeyState(Native.VK_PAUSE) & 0x8000) != 0) return true;
                if ((Native.GetAsyncKeyState(Native.VK_CONTROL) & 0x8000) != 0 &&
                    (Native.GetAsyncKeyState(Native.VK_MENU) & 0x8000) != 0 &&
                    (Native.GetAsyncKeyState(Native.VK_SHIFT) & 0x8000) != 0 &&
                    (Native.GetAsyncKeyState(Native.VK_ESCAPE) & 0x8000) != 0)
                {
                    return true;
                }
            }
            catch { }
            return false;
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
                Opacity = 0.85;
                BackColor = ColorTranslator.FromHtml("#2563EB");
                Bounds = bounds;
            }

            protected override void OnHandleCreated(EventArgs e)
            {
                base.OnHandleCreated(e);
                Native.SetWindowDisplayAffinity(Handle, Native.WDA_EXCLUDEFROMCAPTURE);
            }
        }

        /// <summary>Independent non-activating clickable Stop pill beside the main HUD banner.</summary>
        private sealed class StopPillForm : Form
        {
            private readonly Label _btn;
            protected override bool ShowWithoutActivation => true;

            protected override CreateParams CreateParams
            {
                get
                {
                    var cp = base.CreateParams;
                    // Intentionally OMIT WS_EX_TRANSPARENT so user clicks hit the Stop button directly.
                    cp.ExStyle |= Native.WS_EX_LAYERED | Native.WS_EX_TOPMOST | Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE;
                    return cp;
                }
            }

            public StopPillForm(Action onStop)
            {
                FormBorderStyle = FormBorderStyle.None;
                StartPosition = FormStartPosition.Manual;
                ShowInTaskbar = false;
                TopMost = true;
                Opacity = 0.95;
                BackColor = ColorTranslator.FromHtml("#EF4444");
                Padding = new Padding(2);
                AutoSize = true;
                AutoSizeMode = AutoSizeMode.GrowAndShrink;

                _btn = new Label
                {
                    Text = " ■ 停止 ",
                    ForeColor = Color.White,
                    BackColor = ColorTranslator.FromHtml("#B91C1C"),
                    Font = new Font("Microsoft YaHei UI", 10f, FontStyle.Bold),
                    AutoSize = true,
                    Padding = new Padding(8, 12, 8, 12),
                    Cursor = Cursors.Hand,
                };
                _btn.Click += (s, e) => onStop();
                _btn.MouseEnter += (s, e) => _btn.BackColor = ColorTranslator.FromHtml("#DC2626");
                _btn.MouseLeave += (s, e) => _btn.BackColor = ColorTranslator.FromHtml("#B91C1C");
                Controls.Add(_btn);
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
            private readonly StopPillForm _stopPill;
            private readonly List<EdgeStripForm> _edges = new List<EdgeStripForm>();
            private readonly System.Windows.Forms.Timer _timer;
            private readonly Color[] _actColors =
            {
                ColorTranslator.FromHtml("#2563EB"),
                ColorTranslator.FromHtml("#3B82F6"),
                ColorTranslator.FromHtml("#38BDF8"),
                ColorTranslator.FromHtml("#60A5FA"),
                ColorTranslator.FromHtml("#38BDF8"),
                ColorTranslator.FromHtml("#3B82F6"),
            };
            private readonly Color[] _obsColors =
            {
                ColorTranslator.FromHtml("#0D9488"),
                ColorTranslator.FromHtml("#14B8A6"),
                ColorTranslator.FromHtml("#2DD4BF"),
                ColorTranslator.FromHtml("#14B8A6"),
            };
            private readonly Color _doneColor = ColorTranslator.FromHtml("#22C55E");
            private readonly Color _abortColor = ColorTranslator.FromHtml("#EF4444");
            private readonly Rectangle _primaryBounds;
            private int _pulseIdx;
            private bool _abortedLocal;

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
                _primaryBounds = Screen.PrimaryScreen.Bounds;
                FormBorderStyle = FormBorderStyle.None;
                StartPosition = FormStartPosition.Manual;
                ShowInTaskbar = false;
                TopMost = true;
                Opacity = 0.95;
                BackColor = ColorTranslator.FromHtml("#38BDF8");
                Padding = new Padding(3);
                AutoSize = true;
                AutoSizeMode = AutoSizeMode.GrowAndShrink;

                _inner = new Panel
                {
                    BackColor = ColorTranslator.FromHtml("#0B1220"),
                    Padding = new Padding(18, 10, 18, 10),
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
                    Text = "Antigravity 正在操控桌面 · 请暂勿操作键鼠",
                    ForeColor = Color.White,
                    BackColor = Color.Transparent,
                    Font = new Font("Microsoft YaHei UI", 11f, FontStyle.Bold),
                    AutoSize = true,
                    Margin = Padding.Empty,
                };

                _desc = new Label
                {
                    Text = "正在准备桌面操作…（按 Pause 或点击右侧「停止」随时急停）",
                    ForeColor = ColorTranslator.FromHtml("#BAE6FD"),
                    BackColor = Color.Transparent,
                    Font = new Font("Microsoft YaHei UI", 9f, FontStyle.Regular),
                    AutoSize = true,
                    Margin = new Padding(0, 3, 0, 0),
                };

                layout.Controls.Add(_dot, 0, 0);
                layout.Controls.Add(_title, 1, 0);
                layout.Controls.Add(_desc, 1, 1);
                _inner.Controls.Add(layout);
                Controls.Add(_inner);

                _stopPill = new StopPillForm(() =>
                {
                    if (!_abortedLocal)
                    {
                        _abortedLocal = true;
                        TriggerEmergencyStop("HUD停止按钮");
                    }
                });

                // 4 edge glow strips for EVERY connected display
                foreach (var screen in Screen.AllScreens)
                {
                    Rectangle b = screen.Bounds;
                    int sx = b.X, sy = b.Y, sw = b.Width, sh = b.Height;
                    _edges.Add(new EdgeStripForm(new Rectangle(sx, sy, sw, EdgeThickness)));
                    _edges.Add(new EdgeStripForm(new Rectangle(sx, sy + Math.Max(0, sh - EdgeThickness), sw, EdgeThickness)));
                    _edges.Add(new EdgeStripForm(new Rectangle(sx, sy, EdgeThickness, sh)));
                    _edges.Add(new EdgeStripForm(new Rectangle(sx + Math.Max(0, sw - EdgeThickness), sy, EdgeThickness, sh)));
                }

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
                _stopPill.Show();
                Recenter();
                _timer.Start();
            }

            private void Recenter()
            {
                int totalW = Width + 8 + _stopPill.Width;
                int x = _primaryBounds.X + Math.Max(0, (_primaryBounds.Width - totalW) / 2);
                int y = _primaryBounds.Y + 18;
                Location = new Point(x, y);
                int btnY = y + Math.Max(0, (Height - _stopPill.Height) / 2);
                _stopPill.Location = new Point(x + Width + 8, btnY);
                Native.SetWindowPos(Handle, Native.HWND_TOPMOST, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE | Native.SWP_SHOWWINDOW);
                Native.SetWindowPos(_stopPill.Handle, Native.HWND_TOPMOST, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE | Native.SWP_SHOWWINDOW);
            }

            private void OnTick(object sender, EventArgs e)
            {
                if (!_abortedLocal && HotkeyTriggered())
                {
                    _abortedLocal = true;
                    TriggerEmergencyStop("急停热键");
                }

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
                bool isAborted = _abortedLocal || (st.ContainsKey("aborted") && Convert.ToBoolean(st["aborted"]));
                string mode = GetStr(st, "mode");
                if (string.IsNullOrEmpty(mode)) mode = "act";
                string desc = GetStr(st, "description").Trim();
                if (desc.Length > 64) desc = desc.Substring(0, 63) + "…";

                if (isAborted)
                {
                    BackColor = _abortColor;
                    foreach (var edge in _edges) { edge.BackColor = _abortColor; edge.Opacity = 0.92; }
                    _title.Text = "已急停 · 桌面控制权已收回";
                    _title.ForeColor = ColorTranslator.FromHtml("#FCA5A5");
                    _desc.Text = string.IsNullOrEmpty(desc) ? "后续桌面操作已拦截" : desc;
                    _desc.ForeColor = ColorTranslator.FromHtml("#FECACA");
                    _dot.ForeColor = _abortColor;
                }
                else if (active && mode == "observe")
                {
                    _pulseIdx = (_pulseIdx + 1) % _obsColors.Length;
                    Color c = _obsColors[_pulseIdx];
                    BackColor = c;
                    foreach (var edge in _edges) { edge.BackColor = c; edge.Opacity = 0.50; }
                    _title.Text = "Antigravity 正在只读观察桌面 · 您可正常操作";
                    _title.ForeColor = ColorTranslator.FromHtml("#CCFBF1");
                    _desc.Text = string.IsNullOrEmpty(desc) ? "正在读取界面信息…" : desc;
                    _desc.ForeColor = ColorTranslator.FromHtml("#99F6E4");
                    _dot.ForeColor = c;
                }
                else if (active)
                {
                    _pulseIdx = (_pulseIdx + 1) % _actColors.Length;
                    Color c = _actColors[_pulseIdx];
                    BackColor = c;
                    foreach (var edge in _edges) { edge.BackColor = c; edge.Opacity = 0.85; }
                    _title.Text = "Antigravity 正在操控桌面 · 请暂勿操作键鼠";
                    _title.ForeColor = Color.White;
                    _desc.Text = string.IsNullOrEmpty(desc) ? "正在操控桌面应用…" : desc;
                    _desc.ForeColor = ColorTranslator.FromHtml("#BAE6FD");
                    _dot.ForeColor = c;
                }
                else
                {
                    BackColor = _doneColor;
                    foreach (var edge in _edges) { edge.BackColor = _doneColor; edge.Opacity = 0.45; }
                    _title.Text = "Antigravity 本步已完成";
                    _title.ForeColor = ColorTranslator.FromHtml("#86EFAC");
                    _desc.Text = string.IsNullOrEmpty(desc) ? "即将继续或释放桌面控制" : desc;
                    _desc.ForeColor = ColorTranslator.FromHtml("#BBF7D0");
                    _dot.ForeColor = ColorTranslator.FromHtml("#4ADE80");
                }

                Recenter();
            }

            protected override void OnFormClosed(FormClosedEventArgs e)
            {
                _timer.Stop();
                try { _stopPill.Close(); _stopPill.Dispose(); } catch { }
                foreach (var edge in _edges)
                {
                    try { edge.Close(); edge.Dispose(); } catch { }
                }
                base.OnFormClosed(e);
            }
        }
    }
}
