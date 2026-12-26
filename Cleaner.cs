using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;

namespace OneClickClean
{
    internal sealed class CleanResult
    {
        public int InitialCount;
        public long InitialBytes;
        public int ProtectedCount;
        public int ClosedCount;
        public int FailedCount;
        public List<ProcInfo> Remaining = new List<ProcInfo>();
        public bool RequestedExplorerRestart;
        public bool ExplorerRestarted;
        public string LogPath = "";
        public string Error = "";
        public bool AlreadyClean;
    }

    internal sealed class FileLog : IDisposable
    {
        private StreamWriter _writer;

        public string FilePath { get; private set; }

        public FileLog(string path)
        {
            FilePath = path;
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            _writer = new StreamWriter(path, false, new UTF8Encoding(true));
            _writer.AutoFlush = true;
        }

        public void Line(string text)
        {
            if (_writer == null) return;
            try { _writer.WriteLine(DateTime.Now.ToString("HH:mm:ss.fff") + "  " + text); } catch { }
        }

        public void Raw(string text)
        {
            if (_writer == null) return;
            try { _writer.WriteLine(text); } catch { }
        }

        public void Dispose()
        {
            if (_writer != null)
            {
                try { _writer.Dispose(); } catch { }
                _writer = null;
            }
        }
    }

    internal static class Cleaner
    {
        private static void Log(FileLog log, string line)
        {
            if (log != null) log.Line(line);
        }

        public static CleanResult Run(bool restartExplorer, Action<string> progress)
        {
            return Run(restartExplorer, progress, null);
        }

        // onlyPids 只给自动化测试用：没有它时，扫描到的全部目标都会被处理。
        internal static CleanResult Run(bool restartExplorer, Action<string> progress, HashSet<int> onlyPids)
        {
            var res = new CleanResult();
            res.RequestedExplorerRestart = restartExplorer;
            DateTime stamp = DateTime.Now;
            res.LogPath = Path.Combine(AppPaths.LogDir, "clean-" + stamp.ToString("yyyyMMdd-HHmmss") + ".log");

            FileLog log = null;
            try
            {
                log = new FileLog(res.LogPath);
                log.Raw("=== 一键回到开机桌面 · " + stamp.ToString("yyyy-MM-dd HH:mm:ss") + " ===");
            }
            catch
            {
                log = null;
                res.LogPath = "";
            }

            try
            {
                Process me = Process.GetCurrentProcess();
                int sid = me.SessionId;
                int self = me.Id;
                HashSet<string> keep = KeepList.Load();
                ScanResult first = Limit(Scanner.Scan(sid, self, keep), onlyPids);

                res.InitialCount = first.Targets.Count;
                res.InitialBytes = first.TargetBytes;
                res.ProtectedCount = first.Protected.Count;

                if (log != null)
                {
                    log.Raw("用户: " + Environment.UserName + " | 会话: " + sid + " | 管理员: " + Program.IsAdministrator());
                    log.Line("扫描: 可关闭 " + res.InitialCount + " 个，约 " + Scanner.FormatBytes(res.InitialBytes) + "；保留 " + res.ProtectedCount + " 个；其他会话 " + first.OtherSessions + " 个。");
                    foreach (ProcInfo t in first.Targets)
                        log.Line(string.Format("TARGET pid={0} name={1} mem={2} path={3} title={4}", t.Pid, t.Name, Scanner.FormatBytes(t.WorkingSet), t.Path, t.Title));
                }

                if (first.Targets.Count == 0)
                {
                    res.AlreadyClean = true;
                    res.ClosedCount = 0;
                    res.FailedCount = 0;
                    Log(log, "没有可关闭的进程。");
                    return res;
                }

                progress("正在请程序正常退出，最多等 5 秒…");
                List<ProcInfo> initial = first.Targets;
                int postedTotal = 0;
                foreach (ProcInfo t in initial)
                {
                    int posted = WindowEnumerator.PostCloseToVisibleWindows(t.Pid);
                    postedTotal += posted;
                    if (log != null && posted > 0)
                        log.Line("已发送关闭消息 pid=" + t.Pid + " name=" + t.Name + " windows=" + posted);
                }
                Log(log, "已向有窗口的程序发送关闭消息，共 " + postedTotal + " 个窗口。");

                DateTime deadline = DateTime.UtcNow.AddSeconds(5);
                while (DateTime.UtcNow < deadline)
                {
                    if (CountAlive(initial) == 0) break;
                    Thread.Sleep(180);
                }

                int aliveAfterGrace = CountAlive(initial);
                int graceful = initial.Count - aliveAfterGrace;
                Log(log, "正常退出 " + graceful + " 个；还剩 " + aliveAfterGrace + " 个。");

                for (int round = 0; round < 3; round++)
                {
                    ScanResult again = Limit(Scanner.Scan(sid, self, keep), onlyPids);
                    if (again.Targets.Count == 0) break;
                    progress(string.Format("正在关闭剩下的 {0} 个进程…", again.Targets.Count));
                    foreach (ProcInfo t in again.Targets)
                    {
                        string err = TryKill(t);
                        if (log != null)
                            log.Line("强制结束 pid=" + t.Pid + " name=" + t.Name + (err == null ? " 成功" : " 失败: " + err));
                    }
                    Thread.Sleep(380);
                }

                ScanResult after = Limit(Scanner.Scan(sid, self, keep), onlyPids);
                res.Remaining = after.Targets;
                res.FailedCount = after.Targets.Count;
                res.ClosedCount = initial.Count - CountAlive(initial);
                Log(log, "合计关闭 " + res.ClosedCount + " / " + initial.Count + " 个；最后仍可关闭 " + after.Targets.Count + " 个。");
                if (log != null)
                {
                    foreach (ProcInfo t in after.Targets)
                        log.Line("FAILED pid=" + t.Pid + " name=" + t.Name + " path=" + t.Path);
                }

                if (restartExplorer)
                {
                    progress("正在重启桌面（资源管理器）…");
                    res.ExplorerRestarted = RestartExplorer(sid, log);
                    Log(log, "资源管理器重启: " + (res.ExplorerRestarted ? "成功" : "失败"));
                }

                progress("完成");
                res.Error = "";
                return res;
            }
            catch (Exception ex)
            {
                res.Error = ex.ToString();
                Log(log, "ERROR " + ex);
                return res;
            }
            finally
            {
                if (log != null) log.Dispose();
            }
        }

        private static ScanResult Limit(ScanResult s, HashSet<int> onlyPids)
        {
            if (onlyPids == null) return s;
            var f = new ScanResult();
            f.Protected = s.Protected;
            f.OtherSessions = s.OtherSessions;
            foreach (ProcInfo t in s.Targets)
            {
                if (onlyPids.Contains(t.Pid))
                {
                    f.Targets.Add(t);
                    f.TargetBytes += t.WorkingSet;
                }
            }
            return f;
        }

        private static bool IsAliveSame(ProcInfo t)
        {
            try
            {
                using (Process p = Process.GetProcessById(t.Pid))
                {
                    if (p.HasExited) return false;
                    if (t.StartTime != DateTime.MinValue)
                    {
                        try
                        {
                            if (Math.Abs((p.StartTime - t.StartTime).TotalSeconds) > 1.0) return false;
                        }
                        catch { }
                    }
                    return true;
                }
            }
            catch (ArgumentException) { return false; }
            catch (InvalidOperationException) { return false; }
            catch { return true; }
        }

        private static int CountAlive(List<ProcInfo> list)
        {
            int n = 0;
            foreach (ProcInfo t in list) if (IsAliveSame(t)) n++;
            return n;
        }

        /// <summary>返回 null 表示 Kill 已受理，否则是错误说明。</summary>
        private static string TryKill(ProcInfo t)
        {
            try
            {
                using (Process p = Process.GetProcessById(t.Pid))
                {
                    if (t.StartTime != DateTime.MinValue)
                    {
                        try
                        {
                            if (Math.Abs((p.StartTime - t.StartTime).TotalSeconds) > 1.0) return "PID 已被别的进程复用，已跳过";
                        }
                        catch { }
                    }
                    p.Kill();
                    return null;
                }
            }
            catch (ArgumentException) { return null; }
            catch (InvalidOperationException) { return null; }
            catch (Win32Exception ex) { return "Win32Exception " + ex.NativeErrorCode + ": " + ex.Message; }
            catch (Exception ex) { return ex.GetType().Name + ": " + ex.Message; }
        }

        private static bool WaitForExplorer(int sid, int milliseconds)
        {
            DateTime deadline = DateTime.UtcNow.AddMilliseconds(milliseconds);
            while (DateTime.UtcNow < deadline)
            {
                try
                {
                    foreach (Process p in Process.GetProcessesByName("explorer"))
                    {
                        try { if (p.SessionId == sid && !p.HasExited) return true; }
                        catch { }
                        p.Dispose();
                    }
                }
                catch { }
                Thread.Sleep(200);
            }
            return false;
        }

        private static bool RestartExplorer(int sid, FileLog log)
        {
            var old = new List<Process>();
            try
            {
                foreach (Process p in Process.GetProcessesByName("explorer"))
                {
                    try { if (p.SessionId == sid) old.Add(p); else p.Dispose(); }
                    catch { }
                }
            }
            catch { }

            foreach (Process p in old)
            {
                try
                {
                    p.Kill();
                    Log(log, "已结束 explorer pid=" + p.Id);
                }
                catch (Exception ex)
                {
                    Log(log, "结束 explorer 失败: " + ex.Message);
                }
            }

            Thread.Sleep(500);
            if (WaitForExplorer(sid, 6000)) return true; // Windows 通常会自动拉起新的 explorer

            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"),
                    UseShellExecute = true
                });
            }
            catch (Exception ex)
            {
                Log(log, "启动 explorer 失败: " + ex.Message);
                return false;
            }
            return WaitForExplorer(sid, 5000);
        }
    }
}