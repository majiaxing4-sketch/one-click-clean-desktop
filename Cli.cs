using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;

namespace OneClickClean
{
    internal static class Cli
    {
        private static string Clean(string s)
        {
            if (s == null) return "";
            return s.Replace("\t", " ").Replace("\r", " ").Replace("\n", " ");
        }

        private static string OneLine(string s)
        {
            return s.Replace("\r", "").Replace("\n", " / ");
        }

        public static int RunPlan(string[] args)
        {
            if (args.Length < 2) return 2;
            string outPath = args[1];
            Process me = Process.GetCurrentProcess();
            ScanResult scan = Scanner.Scan(me.SessionId, me.Id, KeepList.Load());

            var sb = new StringBuilder();
            sb.AppendLine("# OneClickClean preview - only a scan, nothing has been killed");
            sb.AppendLine("time\t" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            sb.AppendLine("admin\t" + (Program.IsAdministrator() ? "1" : "0"));
            sb.AppendLine("session\t" + me.SessionId);
            sb.AppendLine("pid_total\t" + (scan.Targets.Count + scan.Protected.Count + scan.OtherSessions));
            sb.AppendLine("targets\t" + scan.Targets.Count);
            sb.AppendLine("protected\t" + scan.Protected.Count);
            sb.AppendLine("other_sessions\t" + scan.OtherSessions);
            sb.AppendLine("target_mb\t" + (scan.TargetBytes / 1048576.0).ToString("0.0", CultureInfo.InvariantCulture));
            sb.AppendLine("keep_file\t" + AppPaths.KeepFile);
            sb.AppendLine();
            sb.AppendLine("## TARGETS");
            sb.AppendLine("pid\tname\tmb\thas_window\ttitle\tpath");
            foreach (ProcInfo t in scan.Targets)
            {
                sb.AppendLine(string.Join("\t", new string[]
                {
                    t.Pid.ToString(),
                    Clean(t.Name),
                    (t.WorkingSet / 1048576.0).ToString("0.0", CultureInfo.InvariantCulture),
                    t.HasWindow ? "1" : "0",
                    Clean(t.Title),
                    Clean(t.Path)
                }));
            }
            sb.AppendLine();
            sb.AppendLine("## PROTECTED");
            sb.AppendLine("pid\tname\tmb\treason\thas_window\ttitle\tpath");
            foreach (ProcInfo t in scan.Protected)
            {
                sb.AppendLine(string.Join("\t", new string[]
                {
                    t.Pid.ToString(),
                    Clean(t.Name),
                    (t.WorkingSet / 1048576.0).ToString("0.0", CultureInfo.InvariantCulture),
                    Clean(t.Reason),
                    t.HasWindow ? "1" : "0",
                    Clean(t.Title),
                    Clean(t.Path)
                }));
            }
            sb.AppendLine();
            sb.AppendLine("## PROTECTED_BY_REASON");
            var reasons = new SortedDictionary<string, int>(StringComparer.Ordinal);
            foreach (ProcInfo t in scan.Protected)
            {
                string r = t.Reason;
                int c;
                reasons.TryGetValue(r, out c);
                reasons[r] = c + 1;
            }
            foreach (KeyValuePair<string, int> kv in reasons)
                sb.AppendLine(kv.Value + "\t" + Clean(kv.Key));

            string dir = Path.GetDirectoryName(outPath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(outPath, sb.ToString(), new UTF8Encoding(true));
            return 0;
        }

        public static int RunSelfTest(string[] args)
        {
            string outPath = args.Length > 1 ? args[1] : Path.Combine(Path.GetTempPath(), "oneclickclean-selftest.txt");
            string win = @"C:\Windows";
            string apps = @"C:\Program Files\WindowsApps";
            var keep = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            keep.Add("weixin");

            var lines = new List<string>();
            int pass = 0, fail = 0;

            Action<string, string, string, bool, bool> test = delegate(string label, string name, string path, bool window, bool expectedTarget)
            {
                var p = new ProcInfo();
                p.Name = name;
                p.Path = path;
                p.HasWindow = window;
                p.Title = window ? "测试窗口 - " + name : "";
                string why = Scanner.StaticReason(p, label == "keep-weixin" ? keep : new HashSet<string>(StringComparer.OrdinalIgnoreCase), win, apps);
                bool actualTarget = why == null;
                bool ok = actualTarget == expectedTarget;
                if (ok) pass++; else fail++;
                lines.Add((ok ? "PASS" : "FAIL") + "\t" + label + "\t" + name + "\texpectedTarget=" + expectedTarget +
                          "\tactualTarget=" + actualTarget + "\treason=" + (why ?? "target"));
            };

            test("core-csrss", "csrss", @"C:\Windows\System32\csrss.exe", false, false);
            test("core-explorer-window", "explorer", @"C:\Windows\explorer.exe", true, false);
            test("core-svchost", "svchost", @"C:\Windows\System32\svchost.exe", false, false);
            test("win-broker", "RuntimeBroker", @"C:\Windows\System32\RuntimeBroker.exe", false, false);
            test("win-notepad-window", "notepad", @"C:\Windows\System32\notepad.exe", true, true);
            test("win-powershell-window", "powershell", @"C:\Windows\System32\WindowsPowerShell\v1.0\powershell.exe", true, true);
            test("win-powershell-hidden", "powershell", @"C:\Windows\System32\WindowsPowerShell\v1.0\powershell.exe", false, false);
            test("win-unknown-hidden", "unknownwinapp", @"C:\Windows\System32\unknownwinapp.exe", false, false);
            test("win-unknown-window", "unknownwinapp", @"C:\Windows\System32\unknownwinapp.exe", true, true);
            test("store-photos-window", "PhotosApp", @"C:\Program Files\WindowsApps\Microsoft.Windows.Photos_2024_x64__8wekyb3d8bbwe\PhotosApp.exe", true, true);
            test("store-widgets-hidden", "WidgetService", @"C:\Program Files\WindowsApps\Microsoft.WidgetsPlatformRuntime_1.6_x64__8wekyb3d8bbwe\WidgetService\WidgetService.exe", false, false);
            test("wechat", "Weixin", @"C:\Program Files\Tencent\Weixin\Weixin.exe", false, true);
            test("wechat-helper", "WeChatAppEx", @"C:\Users\demo\AppData\Roaming\Tencent\xwechat\xplugin\plugins\RadiumWMPF\WeChatAppEx.exe", false, true);
            test("harness", "DeepSeek Harness", @"C:\Users\demo\AppData\Local\Programs\DeepSeek Harness\DeepSeek Harness.exe", true, true);
            test("ime-wetype", "wetype_server", @"C:\Program Files\Tencent\WeType\3.0.4.12\wetype_server.exe", false, false);
            test("ime-wetype-renderer", "wetype_renderer", @"C:\Program Files\Tencent\WeType\3.0.4.12\wetype_renderer.exe", true, false);
            test("ime-wetype-update-no-path", "wetype_update", "", false, false);
            test("gpu-nvcontainer", "nvcontainer", @"C:\Program Files\NVIDIA Corporation\NvContainer\nvcontainer.exe", false, false);
            test("audio-nahimic-store", "Nahimic3", @"C:\Program Files\WindowsApps\A-Volute.Nahimic_1.10.15.0_x64__w2gh52qy24etm\Nahimic3.exe", false, false);
            test("edge", "msedge", @"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe", false, true);
            test("word", "WINWORD", @"C:\Program Files\Microsoft Office\root\Office16\WINWORD.EXE", false, true);
            test("empty-path", "someapp", "", true, false);
            test("keep-weixin", "Weixin", @"C:\Program Files\Tencent\Weixin\Weixin.exe", false, false);
            test("lenovo-legion", "LegionZone", @"C:\Program Files (x86)\Lenovo\LegionZone\3.0.1.12093\LegionZone.exe", false, false);
            test("lenovo-lztray-no-path", "LZTray", "", false, false);
            test("hardware-fnhotkey", "FnHotkeyUtility", @"C:\Windows\System32\DriverStore\FileRepository\lenovofnandfunctionkeys.inf_amd64_5e21bf389d23855a\FnHotkeyUtility.exe", false, false);
            test("other-app", "Code", @"C:\Users\demo\AppData\Local\Programs\Microsoft VS Code\Code.exe", true, true);

            lines.Add("");
            lines.Add("RESULT " + (fail == 0 ? "PASS" : "FAIL") + " pass=" + pass + " fail=" + fail);
            string dir = Path.GetDirectoryName(outPath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(outPath, string.Join("\r\n", lines.ToArray()) + "\r\n", new UTF8Encoding(true));
            return fail == 0 ? 0 : 1;
        }
    }
}