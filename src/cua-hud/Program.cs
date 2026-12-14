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

        private static bool IsCuaCall(Dictionary<string, object> toolCall, out string desc, out string server, out string tool)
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
                var toolCall = AsDict(data.ContainsKey("toolCall") ? data["toolCall"] : null);
                bool isCua = IsCuaCall(toolCall, out string desc, out string server, out string tool);
                double now = UnixNow();

                if (ev == "PreToolUse")
                {
                    if (isCua)
                    {
                        WriteState(new Dictionary<string, object>
                        {
                            ["active"] = true,
                            ["forceClose"] = false,
                            ["description"] = string.IsNullOrEmpty(desc) ? "正在操控桌面应用" : desc,
                            ["updatedAt"] = now,
                            ["expiresAt"] = now + 180.0,
                        });
                        LaunchOverlay();
                    }
                    WriteStdout("{\"decision\":\"allow\"}");
                    return 0;
                }

                if (ev == "PostToolUse")
                {
                    if (isCua && File.Exists(StatePath))
                    {
                        WriteState(new Dictionary<string, object>
                        {
                            ["active"] = false,
                            ["forceClose"] = false,
                            ["description"] = "本步桌面操作已完成",
                            ["updatedAt"] = now,
                            ["expiresAt"] = now + 3.0,
                        });
                    }
                    WriteStdout("{}");
                    return 0;
                }

                if (ev == "Stop")
                {
                    if (File.Exists(StatePath))
                    {
                        WriteState(new Dictionary<string, object>
                        {
                            ["active"] = false,
                            ["forceClose"] = true,
                            ["updatedAt"] = now,
                            ["expiresAt"] = now,
                        });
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
