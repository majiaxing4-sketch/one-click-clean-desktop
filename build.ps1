$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $csc)) { throw '找不到 .NET Framework 4.x 的 csc.exe' }
$exe = Join-Path $root '一键回到开机桌面.exe'
$cscArgs = @(
  '/nologo', '/target:winexe', '/platform:x64', '/optimize+', '/codepage:65001', '/utf8output',
  ('/win32manifest:' + (Join-Path $root 'app.manifest')),
  ('/win32icon:' + (Join-Path $root 'app.ico')),
  ('/out:' + $exe),
  '/reference:System.dll', '/reference:System.Core.dll', '/reference:System.Drawing.dll', '/reference:System.Windows.Forms.dll',
  (Join-Path $root 'AssemblyInfo.cs'), (Join-Path $root 'Core.cs'), (Join-Path $root 'Cleaner.cs'), (Join-Path $root 'Cli.cs'), (Join-Path $root 'Program.cs')
)
& $csc @cscArgs
if ($LASTEXITCODE -ne 0) { throw ('编译失败，csc 退出码 ' + $LASTEXITCODE) }
Get-Item -LiteralPath $exe | Select-Object FullName, Length, LastWriteTime | Format-List
