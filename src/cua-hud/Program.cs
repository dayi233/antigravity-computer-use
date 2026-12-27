using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Management;
using System.Runtime.InteropServices;
using System.Text;
using System.Web.Script.Serialization;

namespace AntigravityCuaHud
{
    internal static class Native
    {
        public const uint DETACHED_PROCESS = 0x00000008;
        public const uint CREATE_NEW_PROCESS_GROUP = 0x00000200;
        public const uint CREATE_BREAKAWAY_FROM_JOB = 0x01000000;
        public const uint CREATE_NO_WINDOW = 0x08000000;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct STARTUPINFO
        {
            public int cb;
            public string lpReserved;
            public string lpDesktop;
            public string lpTitle;
            public int dwX;
            public int dwY;
            public int dwXSize;
            public int dwYSize;
            public int dwXCountChars;
            public int dwYCountChars;
            public int dwFillAttribute;
            public int dwFlags;
            public short wShowWindow;
            public short cbReserved2;
            public IntPtr lpReserved2;
            public IntPtr hStdInput;
            public IntPtr hStdOutput;
            public IntPtr hStdError;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct PROCESS_INFORMATION
        {
            public IntPtr hProcess;
            public IntPtr hThread;
            public int dwProcessId;
            public int dwThreadId;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern bool CreateProcess(
            string lpApplicationName,
            StringBuilder lpCommandLine,
            IntPtr lpProcessAttributes,
            IntPtr lpThreadAttributes,
            bool bInheritHandles,
            uint dwCreationFlags,
            IntPtr lpEnvironment,
            string lpCurrentDirectory,
            ref STARTUPINFO lpStartupInfo,
            out PROCESS_INFORMATION lpProcessInformation);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool CloseHandle(IntPtr hObject);
    }

    internal static class Program
    {
        private const long MaxLogBytes = 256 * 1024;
        private static readonly string TempDir = Path.GetTempPath();
        private static readonly string StatePath = Path.Combine(TempDir, "agy_cua_hud.json");
        private static readonly string PidPath = Path.Combine(TempDir, "agy_cua_hud.pid");
        private static readonly string LogPath = Path.Combine(TempDir, "agy_cua_hud.log");
        private static readonly string WorkspaceHintPath = Path.Combine(TempDir, "agy_cua_workspace.txt");
        private static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = 4 * 1024 * 1024 };
        private static readonly UTF8Encoding Utf8NoBom = new UTF8Encoding(false);

        private static readonly string[] ObservePrefixes =
        {
            "[观察]", "[只读]", "观察", "查看", "检查", "读取", "截屏", "截图", "枚举", "列出", "扫描", "探测",
            "[observe]", "[read]", "observe ", "inspect ", "read ", "list ", "check ",
        };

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
                        string wsFlag = Path.Combine(ws, ".cua_abort.flag");
                        if (!list.Contains(wsFlag)) list.Add(wsFlag);
                    }
                }
            }
            catch { }
            return list;
        }

        private static void ClearAbortFlags()
        {
            foreach (string path in GetAbortFlagPaths())
            {
                try { if (File.Exists(path)) File.Delete(path); } catch { }
            }
        }

        private static double? RecentAbortAgeSeconds()
        {
            DateTime now = DateTime.UtcNow;
            double? newest = null;
            foreach (string path in GetAbortFlagPaths())
            {
                try
                {
                    if (!File.Exists(path)) continue;
                    double age = (now - File.GetLastWriteTimeUtc(path)).TotalSeconds;
                    if (newest == null || age < newest.Value) newest = age;
                }
                catch { }
            }
            return newest;
        }

        private static void Log(string msg)
        {
            try
            {
                if (File.Exists(LogPath) && new FileInfo(LogPath).Length > MaxLogBytes)
                {
                    string text = File.ReadAllText(LogPath, Utf8NoBom);
                    int keep = Math.Min(32768, text.Length);
                    File.WriteAllText(LogPath, text.Substring(text.Length - keep), Utf8NoBom);
                }
                File.AppendAllText(LogPath, DateTime.Now.ToString("HH:mm:ss") + " [hook] " + msg + Environment.NewLine, Utf8NoBom);
            }
            catch { }
        }

        private static double UnixNow()
        {
            return (DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;
        }

        private static void WriteState(Dictionary<string, object> payload)
        {
            string tmp = Path.Combine(TempDir, "agy_cua_hud." + Process.GetCurrentProcess().Id + ".tmp");
            File.WriteAllText(tmp, Json.Serialize(payload), Utf8NoBom);
            if (File.Exists(StatePath))
            {
                try { File.Replace(tmp, StatePath, null); return; } catch { }
                try { File.Delete(StatePath); } catch { }
            }
            File.Move(tmp, StatePath);
        }

        private static Dictionary<string, object> AsDict(object obj)
        {
            if (obj is Dictionary<string, object> d) return d;
            if (obj is string s && !string.IsNullOrWhiteSpace(s))
            {
                try { return Json.Deserialize<Dictionary<string, object>>(s); } catch { }
            }
            return new Dictionary<string, object>();
        }

        private static string GetStr(Dictionary<string, object> d, params string[] keys)
        {
            if (d == null) return "";
            foreach (string k in keys)
            {
                if (d.TryGetValue(k, out object v) && v != null)
                {
                    string s = Convert.ToString(v);
                    if (!string.IsNullOrEmpty(s)) return s;
                }
            }
            return "";
        }

        private static double GetTimeoutSec(Dictionary<string, object> nested, Dictionary<string, object> args)
        {
            object raw = null;
            if (nested != null && nested.TryGetValue("timeoutMs", out object nv)) raw = nv;
            else if (args != null && args.TryGetValue("timeoutMs", out object av)) raw = av;
            if (raw != null && double.TryParse(Convert.ToString(raw), out double ms) && ms > 0)
            {
                return Math.Max(30.0, Math.Min(630.0, ms / 1000.0 + 30.0));
            }
            return 210.0;
        }

        private static string ClassifyMode(string desc, string toolLow)
        {
            if (toolLow == "cua_reset") return "observe";
            string trimmed = (desc ?? "").Trim().ToLowerInvariant();
            foreach (string pref in ObservePrefixes)
            {
                if (trimmed.StartsWith(pref.ToLowerInvariant(), StringComparison.Ordinal)) return "observe";
            }
            return "act";
        }

        private static bool IsCuaCall(Dictionary<string, object> toolCall, out string desc, out string server, out string tool, out double timeoutSec)
        {
            string name = GetStr(toolCall, "name");
            var args = AsDict(toolCall.ContainsKey("args") ? toolCall["args"] : null);
            server = GetStr(args, "ServerName", "serverName", "server_name");
            tool = GetStr(args, "ToolName", "toolName", "tool_name");
            var nested = AsDict(args.ContainsKey("Arguments") ? args["Arguments"] : (args.ContainsKey("arguments") ? args["arguments"] : null));

            string serverLow = server.ToLowerInvariant();
            string nameLow = name.ToLowerInvariant();
            string toolLow = tool.ToLowerInvariant();

            bool isCua =
                (serverLow.Contains("cua") && (toolLow == "cua_run_code" || toolLow == "cua_reset")) ||
                nameLow.Contains("cua_run_code") || nameLow.Contains("cua_reset") ||
                toolLow.Contains("cua_run_code") || toolLow.Contains("cua_reset");

            desc = GetStr(nested, "description");
            if (string.IsNullOrEmpty(desc)) desc = GetStr(args, "description");
            desc = desc.Trim();
            timeoutSec = GetTimeoutSec(nested, args);
            return isCua;
        }

        private static bool OverlayRunning()
        {
            try
            {
                if (!File.Exists(PidPath)) return false;
                if (!int.TryParse(File.ReadAllText(PidPath, Utf8NoBom).Trim(), out int pid) || pid <= 0) return false;
                using (var p = Process.GetProcessById(pid))
                {
                    return !p.HasExited;
                }
            }
            catch
            {
                return false;
            }
        }

        private static bool SpawnDetached(string exe, uint flags)
        {
            var si = new Native.STARTUPINFO { cb = Marshal.SizeOf(typeof(Native.STARTUPINFO)) };
            var cmd = new StringBuilder("\"" + exe + "\"");
            bool ok = Native.CreateProcess(null, cmd, IntPtr.Zero, IntPtr.Zero, false, flags, IntPtr.Zero, null, ref si, out var pi);
            if (ok)
            {
                Native.CloseHandle(pi.hThread);
                Native.CloseHandle(pi.hProcess);
                Log("spawned overlay pid=" + pi.dwProcessId);
                return true;
            }
            return false;
        }

        private static bool SpawnViaWmi(string exe)
        {
            try
            {
                using (var mc = new ManagementClass("Win32_Process"))
                using (var inParams = mc.GetMethodParameters("Create"))
                {
                    inParams["CommandLine"] = "\"" + exe + "\"";
                    using (var outParams = mc.InvokeMethod("Create", inParams, null))
                    {
                        uint rv = Convert.ToUInt32(outParams["ReturnValue"]);
                        Log("wmi launch rv=" + rv);
                        return rv == 0;
                    }
                }
            }
            catch (Exception ex)
            {
                Log("wmi error: " + ex.Message);
                return false;
            }
        }

        private static void LaunchOverlay()
        {
            if (OverlayRunning()) return;
            string dir = Path.GetDirectoryName(Process.GetCurrentProcess().MainModule.FileName) ?? AppDomain.CurrentDomain.BaseDirectory;
            string overlayExe = Path.Combine(dir, "cua-hud-overlay.exe");
            if (!File.Exists(overlayExe))
            {
                Log("overlay exe missing: " + overlayExe);
                return;
            }
            uint baseFlags = Native.DETACHED_PROCESS | Native.CREATE_NEW_PROCESS_GROUP | Native.CREATE_NO_WINDOW;
            if (SpawnDetached(overlayExe, baseFlags | Native.CREATE_BREAKAWAY_FROM_JOB)) return;
            if (SpawnViaWmi(overlayExe)) return;
            SpawnDetached(overlayExe, baseFlags);
        }

        private static void WriteStdout(string text)
        {
            using (var stdout = Console.OpenStandardOutput())
            {
                byte[] bytes = Utf8NoBom.GetBytes(text);
                stdout.Write(bytes, 0, bytes.Length);
                stdout.Flush();
            }
        }

        private static int Main(string[] args)
        {
            string ev = "";
            try
            {
                string raw;
                using (var stdin = Console.OpenStandardInput())
                using (var reader = new StreamReader(stdin, Encoding.UTF8))
                {
                    raw = reader.ReadToEnd();
                }

                var data = AsDict(raw);
                ev = GetStr(data, "hookEventName");

                // Ultra-fast no-op for Stop when no HUD is active
                if (ev == "Stop")
                {
                    bool hadHud = File.Exists(StatePath) || File.Exists(PidPath);
                    ClearAbortFlags();
                    if (hadHud)
                    {
                        double nowStop = UnixNow();
                        WriteState(new Dictionary<string, object>
                        {
                            ["active"] = false,
                            ["forceClose"] = true,
                            ["aborted"] = false,
                            ["mode"] = "done",
                            ["updatedAt"] = nowStop,
                            ["expiresAt"] = nowStop,
                        });
                        Log("event=Stop closed active HUD");
                    }
                    WriteStdout("{}");
                    return 0;
                }

                var toolCall = AsDict(data.ContainsKey("toolCall") ? data["toolCall"] : null);
                bool isCua = IsCuaCall(toolCall, out string desc, out string server, out string tool, out double timeoutSec);
                if (!isCua)
                {
                    WriteStdout(ev == "PreToolUse" ? "{\"decision\":\"allow\"}" : "{}");
                    return 0;
                }

                double now = UnixNow();
                string toolLow = tool.ToLowerInvariant();

                if (ev == "PreToolUse")
                {
                    double? abortAge = RecentAbortAgeSeconds();
                    if (abortAge.HasValue && abortAge.Value < 15.0 && toolLow != "cua_reset")
                    {
                        Log("event=PreToolUse BLOCKED by recent user emergency stop (age=" + abortAge.Value.ToString("F1") + "s)");
                        var deny = new Dictionary<string, object>
                        {
                            ["decision"] = "deny",
                            ["reason"] = "用户刚刚通过 HUD 急停收回了桌面控制权，请立即停止后续桌面操作并向用户确认下一步。",
                        };
                        WriteStdout(Json.Serialize(deny));
                        return 0;
                    }
                    if (abortAge.HasValue) ClearAbortFlags();

                    string mode = ClassifyMode(desc, toolLow);
                    Log("event=PreToolUse tool=" + tool + " mode=" + mode + " timeout=" + timeoutSec.ToString("F0") + "s desc=" + desc);
                    WriteState(new Dictionary<string, object>
                    {
                        ["active"] = true,
                        ["forceClose"] = false,
                        ["aborted"] = false,
                        ["mode"] = mode,
                        ["description"] = string.IsNullOrEmpty(desc) ? (toolLow == "cua_reset" ? "重置桌面会话" : "正在操控桌面应用") : desc,
                        ["updatedAt"] = now,
                        ["expiresAt"] = now + timeoutSec,
                    });
                    LaunchOverlay();
                    WriteStdout("{\"decision\":\"allow\"}");
                    return 0;
                }

                if (ev == "PostToolUse")
                {
                    Log("event=PostToolUse tool=" + tool);
                    if (File.Exists(StatePath))
                    {
                        Dictionary<string, object> prev = null;
                        try { prev = Json.Deserialize<Dictionary<string, object>>(File.ReadAllText(StatePath, Utf8NoBom)); } catch { }
                        bool wasAborted = prev != null && prev.ContainsKey("aborted") && Convert.ToBoolean(prev["aborted"]);
                        if (!wasAborted)
                        {
                            string prevMode = GetStr(prev, "mode");
                            if (string.IsNullOrEmpty(prevMode)) prevMode = "act";
                            WriteState(new Dictionary<string, object>
                            {
                                ["active"] = false,
                                ["forceClose"] = false,
                                ["aborted"] = false,
                                ["mode"] = prevMode,
                                ["description"] = "本步已完成 · 即将继续或释放控制",
                                ["updatedAt"] = now,
                                ["expiresAt"] = now + 10.0,
                            });
                        }
                    }
                    WriteStdout("{}");
                    return 0;
                }

                WriteStdout("{}");
                return 0;
            }
            catch (Exception ex)
            {
                Log("fatal: " + ex);
                WriteStdout(ev == "PreToolUse" ? "{\"decision\":\"allow\"}" : "{}");
                return 0;
            }
        }
    }
}
