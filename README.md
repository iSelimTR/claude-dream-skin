# Claude Dream Skin

给 Windows x64 版 Claude Desktop 用的背景皮肤。自带「菲比主教」和「爱弥斯」两套主题，也可以从托盘菜单导入自己的 JPG、PNG 或 BMP 图片。

适用于商店版 Claude。下载仓库后请先完整解压，保留 `src`、`scripts` 和 `themes` 文件夹。首次安装默认启用登录自启动，可以在设置窗口关闭。

## 原理

皮肤是一个独立的托盘程序。它在 Claude 窗口正后方放一个背景窗口，再用 Windows 公开的窗口透明度接口（`SetLayeredWindowAttributes`）让背景透出来。

不修改 Claude 程序文件，不注入代码，不打开调试端口，不读取窗口内容、Cookie 或令牌，不联网。

因此有几件事做不到：单独给输入框加圆角磨砂、改按钮和选中项的颜色、给悬停加过渡动画、自动识别侧边栏宽度。这些都需要进入 Claude 的页面内部。

建议把 Claude 的外观设为深色；浅色模式下画面会偏白。

## 使用

- 安装或更新：双击 `install.cmd`
- 安装并做真机测试：双击 `install-and-test.cmd`，约 2 分钟，会短暂弹出测试窗口；结果在 `test-results`
- 调整参数、换图：双击托盘的星形图标，或在开始菜单搜索「Claude Dream Skin」
- 暂停、切换主题、开机自启动：右键托盘图标
- 只恢复默认外观：`restore.cmd`
- 完整卸载：`uninstall.cmd` 确认后会删除安装目录中的自定义主题和配置。如需保留，请在仓库根目录运行 `powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File .\scripts\uninstall.ps1 -KeepThemes`。

## 自制主题

右键托盘图标，选择「更换背景图片…」即可导入本地图片。两张随附背景的版权归各自权利人所有，爱弥斯图片的来源见 [source.txt](themes/aemeath/source.txt)。

在 `%LOCALAPPDATA%\ClaudeDreamSkin\themes` 下新建文件夹，放入图片和 `theme.json`（参考 `phoebe`），重启皮肤程序即可。`focusX/focusY` 是人物在图片里的位置，`targetX/targetY` 是希望它出现在窗口里的位置，取值都是 0 到 1。

## 文件

| 位置 | 内容 |
|---|---|
| `app\ClaudeDreamSkin.exe` | 主程序，安装时在本机由 `src` 编译 |
| `config.json` | 当前主题和参数 |
| `status.json` | 运行状态，用于排查 |
| `logs\` | 安装和运行日志 |
| `backup\` | 每次安装前的旧配置和旧程序 |

安装会在注册表 `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` 写入一项 `ClaudeDreamSkin`，并添加一个开始菜单快捷方式；卸载时都会移除。

## 代码结构（供后续开发）

| 文件 | 职责 |
|---|---|
| `src\Native.cs` | Win32 接口声明、包标识识别 |
| `src\Engine.cs` | 查找并跟随 Claude 窗口、背景窗口层级、透明度的应用与还原 |
| `src\Renderer.cs` | 按窗口尺寸和 DPI 生成背景图 |
| `src\Store.cs` | 主题、参数和配置读写 |
| `src\Ui.cs` / `Program.cs` | 设置窗口、托盘、命令行、单实例、看门狗 |
| `tests\WindowTest.cs` | 真机窗口测试 |

- 用系统自带的 .NET Framework 编译器构建，只能用 C# 5 语法。
- 按包标识 `Claude_pzs8sxrjxfjjc` 识别 Claude，和版本、安装路径无关。
- 命令行：`--settings` `--pause` `--resume` `--exit` `--restore` `--autostart-on` `--autostart-off`。
- 背景窗口必须始终在 Claude 正下方；做不到时 `PutBelow` 会撤下背景并停用皮肤，不要去掉这个检查。
- 不要改成远程调试端口或脚本注入：那会把 Claude 的登录会话暴露给本机其他程序。
