# Windows Audio Switch

Windows 11 通知区域小工具，用于连接已配对的经典蓝牙耳机并切换默认播放输出，也可以切回指定的有线设备。

## 使用

1. 在 Windows 蓝牙设置中配对耳机。
2. 运行 WindowsAudioSwitch.exe，选择耳机并点「连接并切换」。
3. 选择有线播放设备后，可在窗口或通知区域右键菜单点「断开蓝牙并切回有线」。

点窗口右上角的关闭按钮可收起到通知区域。左键单击通知区域图标可连接已保存的耳机。设备列表缺少目标时，可勾选「显示其他播放设备」并刷新。

## 构建

在此目录运行 PowerShell。

```powershell
$compiler = Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
New-Item -ItemType Directory -Force dist | Out-Null
& $compiler /nologo /target:winexe /out:dist/WindowsAudioSwitch.exe Program.cs Audio.cs
```

## 兼容性与数据

音频切换依赖 Windows Core Audio 和系统音频策略接口，蓝牙连接依赖经典蓝牙音频驱动。仅支持 LE Audio 的设备可能无法连接。所选设备 ID 保存在当前用户的本地应用数据目录。程序无需联网。

反馈问题时，请提供 Windows 版本、复现步骤和错误码。分享日志或截图前，请遮盖用户名、设备 ID 和其他识别信息。

## 许可证

[MIT](LICENSE)
