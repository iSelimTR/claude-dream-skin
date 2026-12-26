param([switch]$KeepThemes, [switch]$Yes)
. (Join-Path $PSScriptRoot 'common.ps1')
Write-Host "将恢复 Claude 默认外观，移除自启动和开始菜单快捷方式，并删除: $InstallDir"
if (-not $Yes) { $a = Read-Host '输入 Y 继续'; if ($a -notmatch '^[Yy]$') { Write-Host '已取消。'; exit 0 } }
# 防止环境变量异常时删错目录
if (-not $env:LOCALAPPDATA -or (Split-Path -Leaf $InstallDir) -ne 'ClaudeDreamSkin') { throw '安装目录校验失败，未删除任何内容。' }
Stop-Skin
if (Get-RunValue) { Remove-ItemProperty -Path $RunKey -Name $RunName }
if (Test-Path -LiteralPath $Shortcut) { Remove-Item -LiteralPath $Shortcut -Force }
Set-Location $env:TEMP
if (Test-Path -LiteralPath $InstallDir) {
  if ($KeepThemes) { Get-ChildItem -LiteralPath $InstallDir -Force | Where-Object { $_.Name -notin 'themes', 'config.json' } | Remove-Item -Recurse -Force }
  else { Remove-Item -LiteralPath $InstallDir -Recurse -Force }
}
Write-Host '卸载完成。Claude、Codex Dream Skin 和其他配置都没有改动。'
