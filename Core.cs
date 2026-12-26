using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace OneClickClean
{
    internal static class AppPaths
    {
        public static string BaseDir
        {
            get { return AppDomain.CurrentDomain.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar); }
        }
        public static string KeepFile { get { return Path.Combine(BaseDir, "保留名单.txt"); } }
        public static string LogDir
        {
            get
            {
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OneClickClean", "logs");
            }
        }
    }

    internal static class KeepList
    {
        public static HashSet<string> Load()
        {
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                if (!File.Exists(AppPaths.KeepFile)) return set;
                foreach (string raw in File.ReadAllLines(AppPaths.KeepFile, Encoding.UTF8))
                {
                    string line = raw.Trim().TrimStart('\uFEFF').Trim();
                    if (line.Length == 0 || line.StartsWith("#") || line.StartsWith(";")) continue;
                    if (line.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) line = line.Substring(0, line.Length - 4);
                    if (line.Length > 0) set.Add(line);
                }
            }
            catch { }
            return set;
        }
    }

    internal sealed class ProcInfo
    {
        public int Pid;
        public string Name = "";
        public string Path = "";
        public string Title = "";
        public bool HasWindow;
        public int SessionId = -1;
        public long WorkingSet;
        public DateTime StartTime = DateTime.MinValue;
        public string Reason = "";
        public bool IsTarget;
    }

    internal sealed class ScanResult
    {
        public List<ProcInfo> Targets = new List<ProcInfo>();
        public List<ProcInfo> Protected = new List<ProcInfo>();
        public int OtherSessions;
        public long TargetBytes;
    }

    internal static class NativeMethods
    {
        internal delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [DllImport("user32.dll")]
        internal static extern bool EnumWindows(EnumWindowsProc callback, IntPtr lParam);
        [DllImport("user32.dll")]
        internal static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
        [DllImport("user32.dll")]
        internal static extern bool IsWindowVisible(IntPtr hWnd);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        internal static extern int GetWindowTextLength(IntPtr hWnd);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        internal static extern int GetWindowText(IntPtr hWnd, StringBuilder sb, int count);
        [DllImport("user32.dll", SetLastError = true)]
        internal static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);
        [DllImport("kernel32.dll", SetLastError = true)]
        internal static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
        [DllImport("kernel32.dll")]
        internal static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll", SetLastError = true)]
        internal static extern bool IsProcessCritical(IntPtr h, out bool critical);
    }

    internal static class WindowEnumerator
    {
        public static Dictionary<int, string> VisibleTopLevelTitles()
        {
            var map = new Dictionary<int, string>();
            NativeMethods.EnumWindows(delegate(IntPtr h, IntPtr l)
            {
                if (!NativeMethods.IsWindowVisible(h)) return true;
                uint pid;
                NativeMethods.GetWindowThreadProcessId(h, out pid);
                if (pid == 0) return true;
                string title = "";
                int len = NativeMethods.GetWindowTextLength(h);
                if (len > 0)
                {
                    var sb = new StringBuilder(len + 2);
                    NativeMethods.GetWindowText(h, sb, sb.Capacity);
                    title = sb.ToString();
                }
                string old;
                if (!map.TryGetValue((int)pid, out old) || old.Length == 0)
                    map[(int)pid] = title;
                return true;
            }, IntPtr.Zero);
            return map;
        }

        public static int PostCloseToVisibleWindows(int pid)
        {
            int posted = 0;
            NativeMethods.EnumWindows(delegate(IntPtr h, IntPtr l)
            {
                uint owner;
                NativeMethods.GetWindowThreadProcessId(h, out owner);
                if ((int)owner != pid) return true;
                if (!NativeMethods.IsWindowVisible(h)) return true;
                if (NativeMethods.PostMessage(h, 0x0010, IntPtr.Zero, IntPtr.Zero)) posted++;
                return true;
            }, IntPtr.Zero);
            return posted;
        }
    }

    internal static class Scanner
    {
        // 只按名字保护的系统核心。即使路径读不到，这些名字也绝不会被结束。
        private static readonly HashSet<string> CoreNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "system", "idle", "registry", "memory compression", "secure system",
            "smss", "csrss", "wininit", "winlogon", "services", "lsass", "lsaiso", "lsm",
            "svchost", "dwm", "fontdrvhost", "sihost", "taskhostw", "taskhost", "explorer",
            "shellhost", "shellexperiencehost", "startmenuexperiencehost", "searchhost",
            "searchapp", "searchindexer", "searchprotocolhost", "searchfilterhost",
            "textinputhost", "inputapp", "applicationframehost", "ctfmon", "conhost",
            "openconsole", "dllhost", "runtimebroker", "smartscreen", "useroobebroker",
            "lockapp", "logonui", "credentialuibroker", "consent", "securityhealthsystray",
            "securityhealthservice", "msmpeng", "nissrv", "audiodg", "unsecapp", "werfault",
            "spoolsv", "sppsvc"
        };

        // 硬件驱动托盘、电源/风扇工具、输入法、安全组件：这些不属于“用户打开的应用”。
        private static readonly HashSet<string> VendorNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "nvcontainer", "nvdisplay.container", "nvsphelper64", "nvtelemetry",
            "rtkauduservice64", "rtkngui64", "rtkaudioservice64", "rtkbtdeviceservice64",
            "nahimic3", "nahimicsvc64", "nahimicservice", "nahimic",
            "igfxem", "igfxtray", "igfxext", "igfxcuiservice", "igfxdevmonitor",
            "atiesrxx", "atieclxx", "amdrsserv", "amdrssrc",
            "syntpenh", "synTPHelper", "etdctrl", "etdtouch", "etdservice", "apcent",
            "fnhotkeyutility", "fnhotkeycapslknumlk", "ipf_helper",
            "xboxservice", "gameinputredistservice", "gameinputrawinputproxy", "gameinputservices",
            "defendersessionhelper",
            "legionzone", "gacontroller", "gahighlight", "smartenginehost", "smartenginehost64",
            "smartenginehostn64", "smartenginetray", "lztray", "lsf", "lzdubing",
            "coretelemetryplugin", "messagingplugin", "lenovointernetsoftwareframework",
            "lghub", "lghub_agent", "lghub_updater", "lghub_system_tray",
            "sogoucloud", "sgnsd", "sgtool", "sogouexe", "sogoupinyin",
            "qqpinyin", "qqpyconfig", "qqpyservice", "qqpytray",
            "wetype_update", "wetype_server", "wetype_renderer"
        };

        private static readonly string[] ProtectedNamePrefixes = new string[]
        {
            "wetype", "sogou", "qqpinyin", "qqpy", "iflyime", "iflytek",
            "baiduime", "baidupinyin", "defender", "chsime", "chtime"
        };

        private static readonly string[] ProtectedPathFragments = new string[]
        {
            "\\nvidia corporation\\", "\\nvidia\\",
            "\\lenovo\\legionzone\\", "\\lenovo\\udc\\", "\\lenovo\\vantage\\",
            "\\lenovo\\pcmanager\\", "\\lenovo\\utilities\\", "\\lenovo\\internetsoftwareframework\\",
            "\\lenovofnandfunctionkeys",
            "\\realtek\\", "\\realteksemiconductor\\",
            "\\nahimic\\", "\\a-volute\\", "\\dolby\\", "\\waves\\",
            "\\sogouinput\\", "\\qqpinyin\\", "\\iflyime\\", "\\iflytek\\", "\\tencent\\wetype\\", "\\wetype\\",
            "\\windows defender\\", "\\microsoft gameinput\\", "\\xboxservice\\",
            "\\logitech\\", "\\lghub\\", "\\razer\\", "\\steelseries\\", "\\corsair\\", "\\icue\\",
            "\\synaptics\\", "\\huorong\\", "\\360\\", "\\kingsoft\\"
        };

        private static string Normalize(string name)
        {
            if (name == null) return "";
            string n = name.Trim().ToLowerInvariant();
            if (n.EndsWith(".exe", StringComparison.Ordinal)) n = n.Substring(0, n.Length - 4);
            return n;
        }

        private static bool LooksProtectedByVendor(ProcInfo info)
        {
            string n = Normalize(info.Name);
            if (VendorNames.Contains(n)) return true;
            foreach (string prefix in ProtectedNamePrefixes)
                if (n.StartsWith(prefix, StringComparison.Ordinal)) return true;
            if (!string.IsNullOrEmpty(info.Path))
            {
                string wrapped = "\\" + info.Path.Replace('/', '\\').Trim('\\').ToLowerInvariant() + "\\";
                foreach (string fragment in ProtectedPathFragments)
                    if (wrapped.IndexOf(fragment, StringComparison.Ordinal) >= 0) return true;
            }
            return false;
        }

        /// <summary>纯静态判断，不访问系统；返回 null 表示可关闭，否则是保留原因。</summary>
        public static string StaticReason(ProcInfo info, HashSet<string> keep, string windowsDir, string windowsAppsDir)
        {
            string n = Normalize(info.Name);
            if (CoreNames.Contains(n)) return "Windows 核心组件";
            if (keep != null && keep.Contains(n)) return "保留名单";
            if (LooksProtectedByVendor(info)) return "驱动 / 输入法 / 安全组件";

            if (string.IsNullOrEmpty(info.Path)) return "无法读取路径（已跳过）";

            string p = info.Path.Replace('/', '\\').ToLowerInvariant();
            string win = windowsDir.TrimEnd('\\').ToLowerInvariant() + "\\";
            string apps = windowsAppsDir.TrimEnd('\\').ToLowerInvariant() + "\\";
            bool isWindowsOwned = p.StartsWith(win, StringComparison.Ordinal) || p.StartsWith(apps, StringComparison.Ordinal);

            if (isWindowsOwned)
            {
                // 系统自带的“壳”一律保留；但记事本、画图、设置这种有前台窗口的工具，用户明显在用，算可关。
                if (info.HasWindow && !string.IsNullOrEmpty(info.Title)) return null;
                return "Windows 系统组件";
            }
            return null;
        }

        private static bool IsKernelProtected(int pid)
        {
            IntPtr h = NativeMethods.OpenProcess(0x1000, false, pid); // PROCESS_QUERY_LIMITED_INFORMATION
            if (h == IntPtr.Zero) return true; // 打不开就当我们没资格结束它
            try
            {
                bool critical;
                if (!NativeMethods.IsProcessCritical(h, out critical)) return true;
                return critical;
            }
            finally
            {
                NativeMethods.CloseHandle(h);
            }
        }

        public static ScanResult Scan(int sessionId, int selfPid, HashSet<string> keep)
        {
            var result = new ScanResult();
            var windowMap = WindowEnumerator.VisibleTopLevelTitles();
            string windowsDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            string appsDir = Path.Combine(pf, "WindowsApps");

            Process[] all;
            try { all = Process.GetProcesses(); }
            catch { all = new Process[0]; }

            foreach (Process p in all)
            {
                var info = new ProcInfo();
                try
                {
                    info.Pid = p.Id;
                    info.Name = p.ProcessName;
                }
                catch { continue; }

                try { info.SessionId = p.SessionId; }
                catch { info.SessionId = -1; }

                if (info.SessionId != sessionId)
                {
                    if (info.SessionId >= 0) result.OtherSessions++;
                    continue;
                }

                if (info.Pid == selfPid || info.Pid == 0 || info.Pid == 4 || Normalize(info.Name) == "system" || Normalize(info.Name) == "idle")
                {
                    info.Reason = "系统 / 清理程序自身";
                    result.Protected.Add(info);
                    continue;
                }

                try { info.WorkingSet = p.WorkingSet64; } catch { }
                try { info.StartTime = p.StartTime; } catch { info.StartTime = DateTime.MinValue; }

                string title;
                if (windowMap.TryGetValue(info.Pid, out title))
                {
                    info.HasWindow = true;
                    info.Title = title ?? "";
                }
                try { info.Path = p.MainModule.FileName ?? ""; } catch { info.Path = ""; }

                string staticReason = StaticReason(info, keep, windowsDir, appsDir);
                if (staticReason != null)
                {
                    info.Reason = staticReason;
                    result.Protected.Add(info);
                    continue;
                }

                if (IsKernelProtected(info.Pid))
                {
                    info.Reason = "Windows 标记为关键进程";
                    result.Protected.Add(info);
                    continue;
                }

                info.IsTarget = true;
                result.Targets.Add(info);
                result.TargetBytes += info.WorkingSet;
            }

            result.Targets.Sort(delegate(ProcInfo a, ProcInfo b) { return b.WorkingSet.CompareTo(a.WorkingSet); });
            return result;
        }

        public static string FormatBytes(long bytes)
        {
            if (bytes >= 1073741824L) return string.Format("{0:0.0} GB", bytes / 1073741824.0);
            if (bytes >= 1048576L) return string.Format("{0:0} MB", bytes / 1048576.0);
            if (bytes >= 1024L) return string.Format("{0:0} KB", bytes / 1024.0);
            return bytes + " B";
        }
    }
}