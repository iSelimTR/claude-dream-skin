# 首次安装用：安装 → 卸载 → 检查残留 → 重新安装 → 验证。已安装过则跳过卸载，避免删掉自定义主题。
$source = Split-Path -Parent $PSScriptRoot
$out = Join-Path $source 'test-results'
New-Item -ItemType Directory -Force -Path $out | Out-Null
$report = Join-Path $out 'report.txt'
'开始 ' + (Get-Date -Format 'yyyy-MM-dd HH:mm:ss') | Set-Content -LiteralPath $report -Encoding UTF8
. (Join-Path $PSScriptRoot 'common.ps1')
[Console]::OutputEncoding = [Text.Encoding]::UTF8
$ErrorActionPreference = 'Continue'
function Step($title, $file, $arguments) {
  "`r`n=== $title" | Add-Content -LiteralPath $report -Encoding UTF8; Write-Host "=== $title"
  $lines = & powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File (Join-Path $PSScriptRoot $file) @arguments 2>&1
  $code = $LASTEXITCODE
  $lines | ForEach-Object { "$_" } | Tee-Object -Variable text | Write-Host
  $text | Add-Content -LiteralPath $report -Encoding UTF8
  "退出码 $code" | Add-Content -LiteralPath $report -Encoding UTF8
  return
}
if (-not (Test-Path -LiteralPath $Exe) -and -not (Test-Path -LiteralPath (Join-Path $InstallDir 'config.json'))) {
  Step '试安装' 'install.ps1' @()
  Start-Sleep -Seconds 4
  Step '卸载' 'uninstall.ps1' @('-Yes')
  $left = @(); if (Test-Path -LiteralPath $InstallDir) { $left += '安装目录' }; if (Get-RunValue) { $left += '自启动项' }; if (Test-Path -LiteralPath $Shortcut) { $left += '快捷方式' }; if ((Get-SkinProcess).Count) { $left += '进程' }
  "卸载残留: $(if ($left) { $left -join '、' } else { '无' })" | Add-Content -LiteralPath $report -Encoding UTF8
}
Step '正式安装' 'install.ps1' @()
Step '验证' 'verify.ps1' @()
'完成 ' + (Get-Date -Format 'yyyy-MM-dd HH:mm:ss') | Add-Content -LiteralPath $report -Encoding UTF8
