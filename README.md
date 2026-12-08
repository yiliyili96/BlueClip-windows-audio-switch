# Windows Audio Switch

**蓝牙与有线音频，一键切换** · Switch between paired Bluetooth headphones and wired audio from the Windows tray.

![Windows Audio Switch cover illustration](docs/overview.png)

[简体中文](#简体中文) · [English](#english) · [Build / 构建](#build--构建) · [Releases](../../releases)

## 简体中文

**快速上手。** 先在 Windows 设置配对耳机。打开应用，选中耳机并点「连接并切换」。插入有线耳机后可指定回退设备，再点「断开蓝牙并切回有线」。

关闭窗口后应用会收起到托盘。托盘左键连接已保存的耳机，右键可切回有线。使用经典蓝牙音频，实际连接速度取决于系统和设备。 需要 Windows 11。设备选择保存在本机，应用无需联网。反馈问题时请遮盖截图中的个人信息和设备 ID。

## English

**Quick start.** Pair your headphones in Windows Settings. Open the app, select the headphones, and click Connect and switch (连接并切换). Select a wired fallback to use Disconnect and switch (断开蓝牙并切回有线).

Close the window to keep the app in the tray. Left-click the tray icon to connect the saved headphones, or right-click for the wired fallback. Classic Bluetooth audio is supported. Connection time depends on Windows and your hardware. Requires Windows 11. Device selections stay on your PC, and the app works offline. Remove personal information and device IDs from screenshots when reporting an issue. The app interface is in Simplified Chinese.

## Build / 构建

Run in PowerShell from the repository root. 在仓库根目录打开 PowerShell。

```powershell
$compiler = Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
New-Item -ItemType Directory -Force dist | Out-Null
& $compiler /nologo /target:winexe /out:dist/WindowsAudioSwitch.exe Program.cs Audio.cs
```

## License / 许可证

[MIT](LICENSE)
