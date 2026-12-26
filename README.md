# 一键回到开机桌面（OneClickClean）

Windows 10/11 x64 小工具：一键关闭当前登录会话里能安全关闭的用户程序、后台进程和可见的 Windows 自带工具窗口，然后刷新桌面，像刚开机一样干净。

[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](LICENSE)

**下载：** [Releases](https://github.com/majiaxing4-sketch/one-click-clean-desktop/releases/latest)　·　**许可证：** [MIT](LICENSE)

English: OneClickClean safely closes the user-closable programs in your Windows sign-in session with one click, then optionally restarts Explorer to refresh the taskbar. It never reboots or signs you out. Windows core processes, drivers, input methods, security components and your keep-list are left alone. MIT licensed.

![待机界面](界面预览-待机.png)

## 先说清楚：它「像」刚开机，不是重启

- 真正回到开机那一刻只能重启：内核、驱动、Windows 服务、启动项、系统运行时间、缓存都不会因为关进程而改变。
- 不能真的结束「所有」进程：csrss、winlogon、smss 这类进程被 Windows 标成关键进程，杀掉的结果是蓝屏或立刻重启；系统服务还在另一个会话（Session 0）里。
- 这个工具关闭：当前登录会话（Session 1）里的用户程序、后台程序，以及有可见窗口的 Windows 自带小工具。
- 它保留：Windows 核心进程、系统服务、驱动/硬件工具、输入法、安全组件、它自己和「保留名单」里的程序。
- 它不会注销、不会重启电脑。唯一带「重启」的是可以取消的勾选项「同时重启桌面（资源管理器）」：结束并重新打开 explorer.exe（负责画桌面和任务栏），任务栏会消失一两秒再回来；取消勾选就完全不碰。
- 它不改：启动项、服务、注册表、电源计划、文件。

## 下载与使用

1. 打开 [Releases](https://github.com/majiaxing4-sketch/one-click-clean-desktop/releases/latest)，在最新版的 Assets 里下载 OneClickClean-v1.0.0-win-x64.zip，解压到任意一个文件夹。
2. 双击里面的「一键回到开机桌面.exe」（图标是蓝底白色电源）。Windows 会弹出「用户账户控制」蓝框，问「你要允许此应用对你的设备进行更改吗？」，点「是」。弹框显示「未知发布者」是正常的：这是没有购买代码签名的开源程序。
3. 出现主窗口，白色卡片上会写「N 个进程可以关闭」。点中间蓝色大按钮「一键关闭，回到干净桌面」。
4. 弹出标题为「确认清理」的框，默认停在「否」，请点「是」。没保存的东西会丢，先想一下。
5. 等 5～10 秒左右。任务栏和桌面图标会闪一下（资源管理器在重新打开），然后回来。
6. 看到大字「清理完成，桌面已刷新」就完成了。如果写「还有 N 个进程没能关掉」，点右下角「打开日志」看是哪几个。
7. 想下次直接点：右键「一键回到开机桌面.exe」→ 显示更多选项（Windows 11 才有这一层）→ 发送到 → 桌面快捷方式。

卸载：删掉解压出来的文件夹。想恢复干净可再删 %LOCALAPPDATA%\OneClickClean 里的日志。程序不装服务、不装驱动、不写注册表。

## 会做什么

- 扫描当前登录会话里的进程，排除系统核心、驱动工具、输入法、安全组件和保留名单。
- 对有可见窗口的目标，发关闭消息（和点窗口右上角的 × 一样）。然后最多等 5 秒。
- 5 秒后还没退出的，强制结束。再重新扫描，最多补 3 轮，处理漏网的或又被拉起来的。
- 默认同时重启资源管理器（explorer），刷掉任务栏托盘的残影。不想这样可以在窗口里取消勾选，但托盘可能会留着假图标。
- 把每一步写进日志：%LOCALAPPDATA%\OneClickClean\logs\clean-年月日-时分秒.log

## 不碰什么

- 名字在系统核心名单里的（csrss、winlogon、dwm、svchost、explorer、RuntimeBroker、StartMenuExperienceHost、SearchHost、TextInputHost、ctfmon…）。
- 内核 IsProcessCritical 接口说「杀了会出事」的进程；打不开查询句柄的，也按保留处理。
- 路径在 C:\Windows 或 C:\Program Files\WindowsApps 下、且没有「有标题的可见窗口」的进程。所以 Windows 后台组件不会被当成应用误杀；反过来，记事本、画图、设置这种你明显在用的窗口会被关。
- 名字或路径像硬件/驱动工具的：NVIDIA、Lenovo（LegionZone 等）、Realtek、Nahimic、Synaptics、Logitech、Razer 等。
- 输入法：WeType、ChsIME、搜狗、QQ 拼音、讯飞、百度等。
- 安全组件：Windows Defender 相关名字、火绒、360、金山等路径。
- 保留名单.txt 里写的进程名（不区分大小写，带不带 .exe 都行）。只按名字精确匹配，不支持通配符；它不能解除系统核心的保护。
- 工具自己、系统空闲进程，以及其它登录会话/系统会话里的进程。

## 保留名单怎么用

1. 点主窗口左下角的「编辑保留名单」，会用记事本（或默认文本编辑器）打开和 exe 同目录的 保留名单.txt。
2. 另起一行写进程名。比如不想关微信，就写一行 Weixin；想保留正在聊的 DeepSeek Harness，就写一行 DeepSeek Harness。以 # 开头的行不算。
3. 按 Ctrl+S 保存，关掉编辑器。下一次点清理按钮时生效。
4. 不知道进程叫什么：按 Ctrl+Shift+Esc 打开任务管理器 → 点左边「详细信息」→ 看「名称」列，把 .exe 去掉就是进程名。

## 实测记录与已知边界

- 静态分类自检 27 项全过（--selftest）。
- 隔离的替身窗口测试 24 项全过，脚本是 tests\run-tests.ps1。先在屏幕外启动假窗口，再让引擎只处理它们：
  - 正常窗口 0.4 秒左右收到关闭消息后退出；
  - 故意拒绝关闭的窗口，5.7 秒左右被强制结束；
  - 只放行一个 PID 时，另一个替身原样活着；资源管理器没有被测试碰到；
  - 日志能对上 PID 和「正常退出」「强制结束」。
- 保留名单实测：临时把 Victim 写进名单，扫描预览里它变成「保留名单」，不在关闭列表里。
- 界面截图由程序自己绘制（--ui-preview / --ui-list-preview 预览模式）检查，只供排版示意，进程数字随机器而变。
- 扫描预览不会杀任何东西（--plan）。非管理员预览看不到十几个高权限进程的路径，会保守地写「无法读取路径（已跳过）」；提权运行后才会按真实规则处理。
- 没有在作者正在使用的桌面上点下最后的「确认清理」——那会把正在编辑的 Word 和当前聊天一起结束。所以 UAC 弹窗之后的真实一键流程没有在真实桌面完整走一遍；关闭引擎、强杀路径、分类规则、日志都已按上面的替身窗口实测。
- 没在 Windows 10 或其它语言版本上逐一实测；基于 .NET Framework 4.x 的 WinForms，没有额外运行时依赖。

## 源码结构

- Core.cs：进程分类和保护规则（没有删除文件、改注册表、改服务的代码）
- Cleaner.cs：先发关闭消息 → 等 5 秒 → 强制结束 → 重扫 3 轮 → 重启资源管理器 → 写日志
- Program.cs：主窗口、确认框、名单窗口
- Cli.cs：--plan / --selftest / --ui-preview 入口
- AssemblyInfo.cs、app.manifest、app.ico、app-icon.png：版本信息、DPI 清单、图标
- build.ps1：用 Windows 自带的 csc.exe 编译；make-icon.ps1：生成图标
- tests\Victim.cs、tests\KillTest.cs、tests\run-tests.ps1：替身窗口和隔离测试
- 界面预览-待机.png、界面预览-完成.png、界面预览-名单.png：界面截图
- 保留名单.txt：默认保留名单（只有注释）

## 从源码构建

在资源管理器里打开仓库文件夹 → 点地址栏 → 输入 powershell → 按回车 → 输入：

    powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1

编译完会在同目录生成 一键回到开机桌面.exe（Windows 11 自带 .NET Framework 4.x 的 csc.exe；需要 64 位 Windows）。

跑测试：

    powershell -NoProfile -ExecutionPolicy Bypass -File .\tests\run-tests.ps1

测试会短暂启动几个屏幕外的替身窗口（正常退出的、故意拒绝关闭的，以及不列入清理范围的），看到 RESULT PASS 即为通过；结束会清掉它们。静态自检和扫描预览要自己指定输出文件，例如：

    Start-Process -FilePath .\一键回到开机桌面.exe -ArgumentList '--selftest', '.\selftest.txt' -Wait

## 许可证

[MIT](LICENSE)。欢迎 Issue 和 PR。
