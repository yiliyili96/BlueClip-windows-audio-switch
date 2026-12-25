# BlueClip

<img src="docs/app-icon.png" width="88" alt="BlueClip icon">

**蓝牙与有线音频，一键切换** · Switch between paired Bluetooth headphones and wired audio from the Windows tray.

<img src="docs/app-screenshot.png" width="420" alt="BlueClip running on Windows with anonymized device labels">

[下载 Windows 免安装版 / Download for Windows](../../releases/latest)

[简体中文](#简体中文) · [English](#english) · [Build / 构建](#build--构建) · [Releases](../../releases)

## 简体中文

**耳机已经戴上，声音还从扬声器出来？点一下，连上蓝牙耳机并把声音切过去。要换回有线耳麦，也只点一下。**

像 Free Clip 这种开放式耳夹耳机，戴着轻巧，放在耳朵上很容易忘了它。如果你常在两台电脑之间切换，可以让一台电脑连耳夹耳机，另一台电脑接有线耳麦，省下反复插拔和翻设置的时间。

**快速上手。** 先在 Windows 设置配对耳机。打开应用，选中耳机并点「连接并切换」。插入有线耳机后可指定回退设备，再点「断开蓝牙并切回有线」。

关闭窗口后应用会收起到托盘。托盘左键连接已保存的耳机，右键可切回有线。使用经典蓝牙音频，实际连接速度取决于系统和设备。 需要 Windows 11。设备选择保存在本机，应用无需联网。反馈问题时请遮盖截图中的个人信息和设备 ID。

在「声音输入（麦克风）」选中设备，点「设为默认输入」。这会设置 Windows 的默认麦克风和默认通信输入。连接新设备后可点「刷新设备」。

## English

**Headphones on, but sound still coming from the speakers? One click connects your Bluetooth headphones and sends audio to them. One more click switches back to your wired headset.**

Lightweight, open-ear clip-on headphones such as Free Clip can be easy to forget you are wearing. If you work across two computers, keep the clip-ons connected to one and a wired headset plugged into the other to spend less time unplugging cables or digging through settings.

**Quick start.** Pair your headphones in Windows Settings. Open the app, select the headphones, and click Connect and switch (连接并切换). Select a wired fallback to use Disconnect and switch (断开蓝牙并切回有线).

Close the window to keep the app in the tray. Left-click the tray icon to connect the saved headphones, or right-click for the wired fallback. Classic Bluetooth audio is supported. Connection time depends on Windows and your hardware. Requires Windows 11. Device selections stay on your PC, and the app works offline. Remove personal information and device IDs from screenshots when reporting an issue. The app interface is in Simplified Chinese.

Under 声音输入（麦克风） (Audio input), select a microphone and click 设为默认输入 (Set as default input). This sets the Windows default and communications input. Use Refresh devices after connecting new hardware.

## Build / 构建

**一键编译**　下载本版 Source code (zip)，右键「全部解压」，进入含 Program.cs 的文件夹，双击 **build.cmd**。成功后会自动打开文件夹并选中 **dist\BlueClip.exe**。无需安装 Visual Studio，脚本使用 Windows 自带的 .NET Framework 4.x 编译器，离线即可构建。

**One-click build**　Extract the entire source ZIP and double-click **build.cmd** next to Program.cs. Explorer selects **dist\BlueClip.exe** when the build succeeds. Uses the .NET Framework 4.x compiler offline. For automation run `build.cmd --quiet`.

升级时先从托盘退出旧版。如果任务栏仍显示旧图标，请取消固定旧快捷方式，再固定新版 EXE。

Exit the old copy from the tray before upgrading. If Windows retains the old icon, unpin the old shortcut and pin the new EXE.

## License / 许可证

[MIT](LICENSE)

