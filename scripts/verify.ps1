# 真机验证：窗口行为测试（独立实例）+ 真实 Claude 上的状态检查。结果写入 test-results。
. (Join-Path $PSScriptRoot 'common.ps1')
$source = Split-Path -Parent $PSScriptRoot
$out = Join-Path $source 'test-results'
$run = Join-Path $out 'run'
New-Item -ItemType Directory -Force -Path (Join-Path $run 'app') | Out-Null
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$test = Join-Path $run 'WindowTest.exe'
& $csc /nologo /target:exe /platform:x64 /codepage:65001 "/out:$test" "/win32manifest:$(Join-Path $source 'src\app.manifest')" /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll (Join-Path $source 'tests\WindowTest.cs')
if ($LASTEXITCODE -ne 0) { throw '测试程序编译失败' }
Copy-Item -LiteralPath $Exe -Destination (Join-Path $run 'app\ClaudeDreamSkin.exe') -Force
Copy-Item -LiteralPath (Join-Path $source 'themes') -Destination $run -Recurse -Force
Write-Host '--- 窗口行为测试'
& $test (Join-Path $run 'app\ClaudeDreamSkin.exe') $out
$testCode = $LASTEXITCODE

Write-Host '--- 真实环境'
function Read-Status { Get-Content -LiteralPath (Join-Path $InstallDir 'status.json') -Raw -Encoding UTF8 }
if ((Get-SkinProcess).Count -eq 0) { Start-Process -FilePath $Exe }
Start-Sleep -Seconds 4
Write-Host "皮肤进程数（主程序+看门狗，应为 2）: $((Get-SkinProcess).Count)"
Write-Host "自启动项: $(Get-RunValue)"
Write-Host '应用中:'; Write-Host (Read-Status)
Start-Process -FilePath $Exe -ArgumentList '--pause' -Wait; Start-Sleep -Seconds 2
Write-Host '暂停后:'; Write-Host (Read-Status)
Start-Process -FilePath $Exe -ArgumentList '--resume' -Wait; Start-Sleep -Seconds 3
Write-Host '恢复后:'; Write-Host (Read-Status)
Start-Process -FilePath $Exe -ArgumentList '--autostart' -Wait
Write-Host "再次以自启动方式运行后的进程数（应仍为 2）: $((Get-SkinProcess).Count)"
Write-Host '运行日志:'; Get-Content -LiteralPath (Join-Path $InstallDir 'logs\skin.log') -Tail 15 -Encoding UTF8 | ForEach-Object { Write-Host $_ }
Remove-Item -LiteralPath $run -Recurse -Force -ErrorAction SilentlyContinue
exit $testCode
