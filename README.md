# Tasklet

Tasklet 是一款 Windows 桌面待办工具，支持截止时间、备注、拖动排序、完成历史、CSV 导出和撤销。窗口可置顶、收起为悬浮图标，也可以隐藏到托盘。任务只保存在本机。

**当前版本 2.2.1** · Windows 10 / 11 x64 · .NET Framework 4.8

[安装、使用和数据恢复](src/README.md) · [报告问题](https://github.com/835208148/Tasklet/issues)

![Tasklet 主窗口，使用示例任务](docs/Tasklet-preview.png)

## 从源码构建

在 Windows PowerShell 或 PowerShell 7 中运行以下命令。重新构建前，先从托盘退出正在使用同一路径的 Tasklet。

~~~powershell
git clone https://github.com/835208148/Tasklet.git
Set-Location Tasklet
.\src\build.ps1
.\src\tests\run.ps1
~~~

测试使用临时数据，会短暂显示测试窗口。通过后运行 `dist\Tasklet.exe` 即可使用免安装版。

## 制作安装包

安装 WiX Toolset 6 和同版本的 WiX UI 扩展。以下命令使用 .NET SDK 安装打包工具，并将已测试的 EXE 打包为当前用户使用的中文 MSI。

~~~powershell
dotnet tool install --global wix --version 6.0.2
wix extension add --global WixToolset.UI.wixext/6.0.2
.\src\package.ps1 -Executable .\dist\Tasklet.exe
~~~

安装包输出到 `dist\Tasklet-Setup-2.2.1-x64.msi`。构建目录和发布文件由 Git 忽略。

## 项目结构

- [src](src/) 包含 WPF 窗口、任务逻辑、本地存储、构建和打包脚本。
- [src/tests](src/tests/) 包含回归测试。测试用临时文件存储模拟任务。
- 根目录的 `one-piece.ico` 和 `zoro.png` 会在构建时嵌入应用。

## 升级与数据

Tasklet 与轻单 2.x 共用本机事项和设置，默认数据文件为 `%APPDATA%\QingDanDesk\items.json`。从旧版 To-do list 1.x 升级时，程序会尝试只读导入原数据库，之后两款程序独立保存。

提交问题时请隐去私人事项、备注和本机路径。
