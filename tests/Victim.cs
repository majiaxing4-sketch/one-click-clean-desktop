using System;
using System.Drawing;
using System.Windows.Forms;

// 只用于自动化测试的替身窗口：窗口放在屏幕外，仍算“可见顶层窗口”。
internal static class Victim
{
    [STAThread]
    private static int Main(string[] args)
    {
        string mode = args.Length > 0 ? args[0] : "graceful";
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        var f = new Form();
        f.Text = "OneClickClean 测试替身 " + mode + " pid=" + System.Diagnostics.Process.GetCurrentProcess().Id;
        f.Width = 420;
        f.Height = 160;
        f.StartPosition = FormStartPosition.Manual;
        f.Location = new Point(-20000, -20000);
        f.ShowInTaskbar = false;
        f.FormClosing += delegate(object s, FormClosingEventArgs e)
        {
            // 从外面发 WM_CLOSE 时，WinForms 给的 CloseReason 是 TaskManagerClosing。
            // 这里的 stubborn 替身模拟“弹出保存提示、不响应关闭”的应用。
            if (mode == "stubborn") e.Cancel = true;
        };
        Application.Run(f);
        return 0;
    }
}
