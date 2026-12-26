$ErrorActionPreference = 'Stop'
Set-StrictMode -Version 2
$InstallDir = Join-Path $env:LOCALAPPDATA 'ClaudeDreamSkin'
$Exe        = Join-Path $InstallDir 'app\ClaudeDreamSkin.exe'
$RunKey     = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
$RunName    = 'ClaudeDreamSkin'
$Shortcut   = Join-Path ([Environment]::GetFolderPath('Programs')) 'Claude Dream Skin.lnk'

function Get-SkinProcess {
  # 前面的逗号保证空结果也以数组返回
  return ,@(Get-Process -Name 'ClaudeDreamSkin' -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $Exe })
}
# 正常通知皮肤程序退出并恢复 Claude 外观；从不结束 Claude 本身。
function Stop-Skin {
  if (Test-Path -LiteralPath $Exe) {
    Start-Process -FilePath $Exe -ArgumentList '--restore' -Wait
  }
  $deadline = (Get-Date).AddSeconds(10)
  while ((Get-SkinProcess).Count -gt 0 -and (Get-Date) -lt $deadline) { Start-Sleep -Milliseconds 200 }
  if ((Get-SkinProcess).Count -gt 0) { throw '皮肤程序没有在 10 秒内退出，请从托盘菜单退出后重试。' }
}
function Get-RunValue {
  $item = Get-ItemProperty -Path $RunKey -ErrorAction SilentlyContinue
  if ($item -and ($item.PSObject.Properties.Name -contains $RunName)) { return $item.$RunName }
  return $null
}
