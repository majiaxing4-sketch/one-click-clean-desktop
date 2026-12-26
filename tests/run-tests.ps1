$ErrorActionPreference = 'Stop'
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$root = Split-Path -Parent $here
$bin = Join-Path $here 'bin'
New-Item -ItemType Directory -Force -Path $bin | Out-Null
$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$victim = Join-Path $bin 'Victim.exe'
& $csc /nologo /target:winexe /platform:x64 /optimize+ /codepage:65001 /utf8output ('/out:' + $victim) ('/reference:System.dll') ('/reference:System.Drawing.dll') ('/reference:System.Windows.Forms.dll') (Join-Path $here 'Victim.cs')
if ($LASTEXITCODE -ne 0) { throw 'Victim build failed' }
$test = Join-Path $bin 'KillTest.exe'
& $csc /nologo /target:exe /platform:x64 /optimize+ /codepage:65001 /utf8output ('/out:' + $test) ('/reference:System.dll') ('/reference:System.Core.dll') (Join-Path $here 'KillTest.cs') (Join-Path $root 'Core.cs') (Join-Path $root 'Cleaner.cs')
if ($LASTEXITCODE -ne 0) { throw 'KillTest build failed' }
$out = Join-Path $here 'killtest-result.txt'
$p = Start-Process -FilePath $test -ArgumentList ('"' + $victim + '"'), ('"' + $out + '"') -Wait -PassThru -NoNewWindow
Write-Output ('KillTest exit=' + $p.ExitCode)
if (Test-Path -LiteralPath $out) { Get-Content -LiteralPath $out -Encoding UTF8 }
exit $p.ExitCode
