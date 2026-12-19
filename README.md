# 专注计时器

适用于 Windows 的专注小窗，支持倒计时、正计时和本地历史统计。

## 安装和使用

从仓库的 Releases 下载 `FocusTimer-Setup-*.msi`，双击安装后从开始菜单打开「专注计时器」。程序使用 .NET Framework 4.8。

- 倒计时可设置分钟数，到点在小窗静默显示「时间到」。正计时从零开始累计。
- 点击右上方的图钉，随时置顶或取消置顶。
- 点击标题栏的最小化按钮可将小窗收进任务栏，计时会继续。
- 拖动窗口边缘可调整大小。窗口变窄后，控件会自动换行。
- 点击「极简」只保留时间。按 F2 可切换模式，在极简模式下按 Esc、双击时间或右键选择「显示详细模式」可返回。
- 两种计时都可以暂停、继续和结束。已结束的记录自动保存在 `%LOCALAPPDATA%\FocusTimer\History`。
- 点击「统计」，按日、周、月查看专注时长、轮次和单轮记录。
- 在「统计」里选中记录，点击「删除所选」并确认。可按住 Ctrl 或 Shift 多选，删除后相关统计会更新。

## 从源码构建

在 Windows 的 PowerShell 中执行 `./build.ps1`，生成便携版 `FocusTimer.exe`。

制作 MSI 需要 WiX Toolset 5.0.2。可以用 `dotnet tool install --global wix --version 5.0.2` 安装构建工具，再执行 `./installer/build.ps1`。安装包生成在 `dist` 目录。
