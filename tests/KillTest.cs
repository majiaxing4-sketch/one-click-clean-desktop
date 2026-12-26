using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;

namespace OneClickClean
{
    internal static class Program
    {
        public static bool IsAdministrator() { return false; }
    }

    internal static class KillTest
    {
        private static readonly StringBuilder Out = new StringBuilder();
        private static int _pass;
        private static int _fail;

        private static void Check(string name, bool condition, string detail)
        {
            if (condition) _pass++; else _fail++;
            Out.AppendLine((condition ? "PASS" : "FAIL") + "\t" + name + "\t" + detail);
        }

        private static Process StartVictim(string exe, string mode)
        {
            var psi = new ProcessStartInfo(exe, mode);
            psi.UseShellExecute = false;
            psi.CreateNoWindow = false;
            return Process.Start(psi);
        }

        private static bool WaitForWindow(Process p, int milliseconds)
        {
            DateTime deadline = DateTime.UtcNow.AddMilliseconds(milliseconds);
            while (DateTime.UtcNow < deadline)
            {
                try
                {
                    if (p.HasExited) return false;
                    if (WindowEnumerator.VisibleTopLevelTitles().ContainsKey(p.Id)) return true;
                }
                catch { }
                Thread.Sleep(80);
            }
            return false;
        }

        private static bool Exited(Process p)
        {
            try { p.Refresh(); return p.HasExited; } catch { return true; }
        }

        private static void SafeKill(Process p)
        {
            if (p == null) return;
            try { if (!p.HasExited) p.Kill(); } catch { }
            try { p.Dispose(); } catch { }
        }

        [STAThread]
        private static int Main(string[] args)
        {
            if (args.Length < 2) return 2;
            string victimExe = args[0];
            string outPath = args[1];
            Process a1 = null, b1 = null, c1 = null, c2 = null;
            try
            {
                Out.AppendLine("victim=" + victimExe);
                Out.AppendLine("elevated=" + Program.IsAdministrator());

                // A: 正常响应 WM_CLOSE 的窗口 -> 快速正常退出
                a1 = StartVictim(victimExe, "graceful");
                Check("A.window", WaitForWindow(a1, 8000), "pid=" + a1.Id);
                Stopwatch sw = Stopwatch.StartNew();
                CleanResult ra = Cleaner.Run(false, delegate(string m) { Out.AppendLine("  A progress: " + m); }, new HashSet<int> { a1.Id });
                sw.Stop();
                Out.AppendLine("  A elapsedMs=" + sw.ElapsedMilliseconds + " log=" + ra.LogPath);
                Check("A.initial1", ra.InitialCount == 1, "initial=" + ra.InitialCount);
                Check("A.closed1", ra.ClosedCount == 1, "closed=" + ra.ClosedCount);
                Check("A.failed0", ra.FailedCount == 0, "failed=" + ra.FailedCount);
                Check("A.exited", Exited(a1), "pid=" + a1.Id);
                Check("A.fast", sw.ElapsedMilliseconds < 4500, "elapsed=" + sw.ElapsedMilliseconds);
                string logA = File.Exists(ra.LogPath) ? File.ReadAllText(ra.LogPath) : "";
                Check("A.logTarget", logA.Contains("TARGET pid=" + a1.Id), "");
                Check("A.logGraceful", logA.Contains("正常退出 1 个"), "");
                Check("A.noForce", !logA.Contains("强制结束 pid=" + a1.Id), "");
                SafeKill(a1); a1 = null;

                // B: 拒绝关闭的窗口 -> 5 秒后强制结束
                b1 = StartVictim(victimExe, "stubborn");
                Check("B.window", WaitForWindow(b1, 8000), "pid=" + b1.Id);
                sw = Stopwatch.StartNew();
                CleanResult rb = Cleaner.Run(false, delegate(string m) { Out.AppendLine("  B progress: " + m); }, new HashSet<int> { b1.Id });
                sw.Stop();
                Out.AppendLine("  B elapsedMs=" + sw.ElapsedMilliseconds + " log=" + rb.LogPath);
                Check("B.initial1", rb.InitialCount == 1, "initial=" + rb.InitialCount);
                Check("B.closed1", rb.ClosedCount == 1, "closed=" + rb.ClosedCount);
                Check("B.failed0", rb.FailedCount == 0, "failed=" + rb.FailedCount);
                Check("B.exited", Exited(b1), "pid=" + b1.Id);
                Check("B.waited", sw.ElapsedMilliseconds >= 4500, "elapsed=" + sw.ElapsedMilliseconds);
                Check("B.notTooLong", sw.ElapsedMilliseconds < 20000, "elapsed=" + sw.ElapsedMilliseconds);
                string logB = File.Exists(rb.LogPath) ? File.ReadAllText(rb.LogPath) : "";
                Check("B.logForce", logB.Contains("强制结束 pid=" + b1.Id), "");
                Check("B.logStillAlive", logB.Contains("正常退出 0 个；还剩 1 个"), "");
                SafeKill(b1); b1 = null;

                // C: 只允许关 c1；另一个替身 c2 必须原样活着（证明测试过滤没有误伤）
                c1 = StartVictim(victimExe, "graceful");
                c2 = StartVictim(victimExe, "graceful");
                Check("C.window1", WaitForWindow(c1, 8000), "pid=" + c1.Id);
                Check("C.window2", WaitForWindow(c2, 8000), "pid=" + c2.Id);
                CleanResult rc = Cleaner.Run(false, delegate(string m) { Out.AppendLine("  C progress: " + m); }, new HashSet<int> { c1.Id });
                Check("C.closed1", rc.ClosedCount == 1, "closed=" + rc.ClosedCount);
                Check("C.oneExited", Exited(c1), "pid=" + c1.Id);
                Check("C.otherAlive", !Exited(c2), "pid=" + c2.Id);
                SafeKill(c1); c1 = null;
                SafeKill(c2); c2 = null;

                // D: 清理测试没有动资源管理器
                Process[] exps = Process.GetProcessesByName("explorer");
                Check("D.explorerAlive", exps.Length > 0, "count=" + exps.Length);
                foreach (Process e in exps) e.Dispose();
            }
            catch (Exception ex)
            {
                _fail++;
                Out.AppendLine("EXCEPTION\t" + ex);
            }
            finally
            {
                SafeKill(a1); SafeKill(b1); SafeKill(c1); SafeKill(c2);
            }

            Out.AppendLine();
            Out.AppendLine("RESULT " + (_fail == 0 ? "PASS" : "FAIL") + " pass=" + _pass + " fail=" + _fail);
            string dir = Path.GetDirectoryName(outPath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(outPath, Out.ToString(), new UTF8Encoding(true));
            return _fail == 0 ? 0 : 1;
        }
    }
}
