param([switch]$NoAutostart, [switch]$NoLaunch)
. (Join-Path $PSScriptRoot 'common.ps1')
$source = Split-Path -Parent $PSScriptRoot
New-Item -ItemType Directory -Force -Path (Join-Path $InstallDir 'logs') | Out-Null
$log = Join-Path $InstallDir 'logs\install.log'
Start-Transcript -Path $log -Force | Out-Null
$ok = $false
try {
  # 1. 动态识别 Claude，不写死版本和路径
  $pkg = Get-AppxPackage -Name 'Claude' -ErrorAction SilentlyContinue | Sort-Object { [version]$_.Version } -Descending | Select-Object -First 1
  if ($pkg) { Write-Host "Claude: $($pkg.PackageFamilyName) $($pkg.Version)" }
  else { Write-Warning '没有找到商店版 Claude；仍会安装，等 Claude 窗口出现后生效。' }

  # 2. 用 Windows 自带的编译器从源码生成程序，先放到临时目录
  $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
  if (-not (Test-Path -LiteralPath $csc)) { throw "找不到 .NET Framework 编译器: $csc" }
  $build = Join-Path $InstallDir 'build'
  New-Item -ItemType Directory -Force -Path $build | Out-Null
  $out = Join-Path $build 'ClaudeDreamSkin.exe'
  if (Test-Path -LiteralPath $out) { Remove-Item -LiteralPath $out -Force }
  $files = @(Get-ChildItem -LiteralPath (Join-Path $source 'src') -Filter '*.cs' | ForEach-Object { $_.FullName })
  & $csc /nologo /target:winexe /platform:x64 /optimize+ /codepage:65001 "/out:$out" `
    "/win32manifest:$(Join-Path $source 'src\app.manifest')" "/win32icon:$(Join-Path $source 'src\app.ico')" `
    /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Web.Extensions.dll $files
  if ($LASTEXITCODE -ne 0 -or -not (Test-Path -LiteralPath $out)) { throw '编译失败，现有安装未改动。' }

  # 3. 备份旧配置与自启动项
  $backup = Join-Path $InstallDir ('backup\' + (Get-Date -Format 'yyyyMMdd-HHmmss'))
  New-Item -ItemType Directory -Force -Path $backup | Out-Null
  $previousRun = Get-RunValue
  $firstInstall = -not (Test-Path -LiteralPath $Exe)
  foreach ($f in 'config.json', 'app\ClaudeDreamSkin.exe') {
    $p = Join-Path $InstallDir $f
    if (Test-Path -LiteralPath $p) { Copy-Item -LiteralPath $p -Destination $backup }
  }
  @{ runValueBefore = $previousRun; claude = $(if ($pkg) { "$($pkg.PackageFullName)" } else { '' }) } | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $backup 'before.json') -Encoding UTF8

  # 4. 替换程序；自带主题会更新，自定义主题和参数保留
  Stop-Skin
  New-Item -ItemType Directory -Force -Path (Join-Path $InstallDir 'app') | Out-Null
  Copy-Item -LiteralPath $out -Destination $Exe -Force
  Remove-Item -LiteralPath $build -Recurse -Force
  foreach ($t in Get-ChildItem -LiteralPath (Join-Path $source 'themes') -Directory) {
    $dst = Join-Path $InstallDir "themes\$($t.Name)"
    New-Item -ItemType Directory -Force -Path $dst | Out-Null
    Copy-Item -Path (Join-Path $t.FullName '*') -Destination $dst -Force
  }
  $scripts = Join-Path $InstallDir 'scripts'
  New-Item -ItemType Directory -Force -Path $scripts | Out-Null
  Copy-Item -Path (Join-Path $source 'scripts\*') -Destination $scripts -Force
  foreach ($f in 'uninstall.cmd', 'restore.cmd', 'README.md') { Copy-Item -LiteralPath (Join-Path $source $f) -Destination $InstallDir -Force }

  # 5. 自启动与开始菜单；升级时尊重用户关闭过的自启动
  if (-not $NoAutostart -and ($firstInstall -or $previousRun)) { Start-Process -FilePath $Exe -ArgumentList '--autostart-on' -Wait }
  $sh = New-Object -ComObject WScript.Shell
  $lnk = $sh.CreateShortcut($Shortcut); $lnk.TargetPath = $Exe; $lnk.Arguments = '--settings'; $lnk.WorkingDirectory = (Split-Path $Exe); $lnk.Save()
  Write-Host "自启动: $(if (Get-RunValue) { Get-RunValue } else { '未启用' })"

  # 6. 启动皮肤（不会关闭或重启 Claude）
  if (-not $NoLaunch) { Start-Process -FilePath $Exe -ArgumentList '--settings' }
  Write-Host "安装完成: $InstallDir"
  $ok = $true
}
catch { Write-Host "安装失败: $($_.Exception.Message)" -ForegroundColor Red; Write-Host $_.ScriptStackTrace }
finally { Stop-Transcript | Out-Null }
if (-not $ok) { exit 1 }
