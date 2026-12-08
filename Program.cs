using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Contains("--list"))
        {
            try
            {
                using (var audio = new Audio())
                    foreach (var item in audio.List())
                        Console.WriteLine("{0}\t{1}\t{2}", item.Bluetooth ? "Bluetooth" : "Other", item.State, item.Name);
                return 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex);
                return 1;
            }
        }

        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        bool ownsMutex;
        using (var showWindow = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\WindowsAudioSwitch.Show"))
        using (var mutex = new Mutex(true, @"Local\WindowsAudioSwitch", out ownsMutex))
        {
            if (!ownsMutex) showWindow.Set();
            else
                using (var window = new SwitchWindow(showWindow,
                    args.Contains("--configure") || (Control.ModifierKeys & Keys.Shift) != 0))
                    Application.Run(window);
        }
        return 0;
    }
}

internal sealed class SwitchWindow : Form
{
    private static readonly string Settings = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "BluetoothHeadphones", "endpoint.txt");
    private static readonly string WiredSettings = Path.Combine(Path.GetDirectoryName(Settings), "wired-endpoint.txt");

    private readonly Label status = new Label();
    private readonly ComboBox choices = new ComboBox();
    private readonly Button connect = new Button();
    private readonly Button refresh = new Button();
    private readonly CheckBox otherOutputs = new CheckBox();
    private readonly ComboBox wiredChoices = new ComboBox();
    private readonly Button disconnect = new Button();
    private readonly ToolStripMenuItem trayDisconnect = new ToolStripMenuItem("断开蓝牙并切回有线");
    private readonly Label connection = new Label();
    private readonly NotifyIcon tray = new NotifyIcon();
    private readonly ContextMenuStrip trayMenu = new ContextMenuStrip();
    private readonly System.Windows.Forms.Timer monitor = new System.Windows.Forms.Timer();
    private readonly Icon appIcon = (Icon)SystemIcons.Application.Clone();
    private bool busy, checking, exiting;
    private string savedId;

    public SwitchWindow(EventWaitHandle showWindow, bool configure)
    {
        Text = "BlueClip · 蓝牙耳机切换";
        Icon = appIcon;
        StartPosition = FormStartPosition.CenterScreen;
        Font = new Font("Microsoft YaHei UI", 10);
        AutoScaleMode = AutoScaleMode.Font;
        ClientSize = new Size(480, 351);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = true;

        connection.SetBounds(18, 15, 444, 32);
        connection.Font = new Font(Font, FontStyle.Bold);
        status.SetBounds(18, 52, 444, 63);
        status.Text = "正在读取 Windows 播放设备…";
        choices.SetBounds(18, 117, 444, 29);
        choices.DropDownStyle = ComboBoxStyle.DropDownList;
        connect.SetBounds(18, 159, 184, 34);
        connect.Text = "连接并切换";
        refresh.SetBounds(213, 159, 132, 34);
        refresh.Text = "刷新设备";
        otherOutputs.SetBounds(18, 198, 270, 26);
        otherOutputs.Text = "显示其他播放设备";
        var wiredLabel = new Label { Text = "切回时使用的有线播放设备" };
        wiredLabel.SetBounds(18, 234, 444, 23);
        wiredChoices.SetBounds(18, 259, 444, 29);
        wiredChoices.DropDownStyle = ComboBoxStyle.DropDownList;
        wiredChoices.AccessibleName = wiredLabel.Text;
        disconnect.SetBounds(18, 303, 228, 34);
        disconnect.Text = trayDisconnect.Text;
        Controls.AddRange(new Control[] {
            connection, status, choices, connect, refresh, otherOutputs, wiredLabel, wiredChoices, disconnect
        });
        disconnect.Click += async (sender, e) => await DisconnectAndSwitchAsync();
        trayDisconnect.Click += async (sender, e) => await DisconnectAndSwitchAsync();
        AcceptButton = connect;
        connect.Click += async (sender, e) => await RunSelectionAsync();
        refresh.Click += async (sender, e) => await LoadAsync(false);
        otherOutputs.CheckedChanged += async (sender, e) => await LoadAsync(false);
        choices.SelectedIndexChanged += (sender, e) => SetConnection("正在检查设备状态…", SystemColors.GrayText);
        trayMenu.Items.Add("打开窗口", null, (sender, e) => ShowWindow());
        trayMenu.Items.Add(trayDisconnect);
        trayMenu.Items.Add("退出", null, (sender, e) => { exiting = true; Close(); });
        tray.ContextMenuStrip = trayMenu;
        tray.Icon = appIcon;
        tray.MouseClick += async (sender, e) =>
        {
            if (e.Button != MouseButtons.Left || busy) return;
            var saved = choices.Items.Cast<Output>().FirstOrDefault(output => output.Id == savedId);
            if (saved == null) ShowWindow();
            else await RunSelectionAsync(saved);
        };
        SetConnection("正在检查设备状态…", SystemColors.GrayText);
        monitor.Interval = 1500;
        monitor.Tick += async (sender, e) =>
        {
            if (showWindow.WaitOne(0)) ShowWindow();
            await UpdateConnectionAsync();
        };
        Shown += async (sender, e) =>
        {
            tray.Visible = true;
            monitor.Start();
            await LoadAsync(!configure);
            await UpdateConnectionAsync();
        };
        SetBusy(true);
    }

    private void ShowWindow()
    {
        Show();
        WindowState = FormWindowState.Normal;
        Activate();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!exiting && e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            Hide();
        }
        base.OnFormClosing(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            monitor.Dispose();
            tray.Dispose();
            trayMenu.Dispose();
            appIcon.Dispose();
        }
        base.Dispose(disposing);
    }

    private void SetConnection(string text, Color color)
    {
        connection.Text = text;
        connection.ForeColor = color;
        tray.Text = "蓝牙耳机 · " + text;
    }

    private async Task UpdateConnectionAsync()
    {
        var output = choices.SelectedItem as Output;
        if (busy || checking || output == null) return;
        checking = true;
        try
        {
            var state = await Task.Run(() =>
            {
                using (var audio = new Audio())
                {
                    if (!audio.IsActive(output.Id)) return 0;
                    return audio.DefaultId(1) == output.Id ? 2 : 1;
                }
            });
            if (busy || IsDisposed || choices.SelectedItem != output) return;
            if (state == 2) SetConnection("已连接 · 默认播放输出", Color.SeaGreen);
            else if (state == 1) SetConnection("已连接 · 当前使用其他输出", Color.RoyalBlue);
            else SetConnection("耳机未连接", SystemColors.GrayText);
        }
        catch (System.Runtime.InteropServices.COMException)
        {
            if (!busy && !IsDisposed && choices.SelectedItem == output)
                SetConnection("耳机状态不可用", SystemColors.GrayText);
        }
        finally { checking = false; }
    }

    private void SetBusy(bool busy)
    {
        this.busy = busy;
        UseWaitCursor = busy;
        choices.Enabled = !busy && choices.Items.Count > 0;
        connect.Enabled = choices.Enabled;
        refresh.Enabled = !busy;
        otherOutputs.Enabled = !busy;
        disconnect.Enabled = !busy;
        trayDisconnect.Enabled = !busy;
        wiredChoices.Enabled = !busy && wiredChoices.Items.Count > 0;
    }

    private async Task LoadAsync(bool autoConnect)
    {
        SetBusy(true);
        status.Text = "正在读取 Windows 播放设备…";
        try
        {
            savedId = File.Exists(Settings) ? File.ReadAllText(Settings).Trim() : null;
            string startupResult = null;
            if (autoConnect && !string.IsNullOrEmpty(savedId))
            {
                status.Text = "正在连接已保存的耳机…";
                string target = savedId;
                try
                {
                    await Task.Run(() => ConnectAndSwitch(target));
                    startupResult = "已切换到保存的耳机。";
                }
                catch (TimeoutException ex) { startupResult = ex.Message; }
                catch (Exception ex) { startupResult = "自动连接失败，请选择设备重试。错误代码 " + Code(ex); }
                status.Text = startupResult;
            }
            bool showAll = otherOutputs.Checked;
            string preferred = savedId;
            var currentWired = wiredChoices.SelectedItem as Output;
            string preferredWired = currentWired == null
                ? (File.Exists(WiredSettings) ? File.ReadAllText(WiredSettings).Trim() : null)
                : currentWired.Id;
            var all = await Task.Run(() =>
            {
                using (var audio = new Audio())
                    return audio.List().OrderBy(output => output.Name).ToArray();
            });
            var outputs = all.Where(output => showAll || output.Bluetooth || output.Id == preferred).ToArray();
            var wired = all.Where(output => output.Active && !output.Bluetooth && output.Id != preferred).ToArray();
            wiredChoices.Items.Clear();
            wiredChoices.Items.AddRange(wired);
            wiredChoices.SelectedIndex = Array.FindIndex(wired, output => output.Id == preferredWired);

            choices.Items.Clear();
            choices.Items.AddRange(outputs);
            int savedIndex = Array.FindIndex(outputs, output => output.Id == savedId);
            if (outputs.Length == 0)
            {
                SetConnection("未找到蓝牙耳机", SystemColors.GrayText);
                status.Text = "没有自动识别到蓝牙耳机。已配对的耳机也可在「显示其他播放设备」中查找。";
                return;
            }

            choices.SelectedIndex = savedIndex < 0 ? 0 : savedIndex;
            status.Text = startupResult ??
                "选择要使用的蓝牙耳机。成功后会记住该设备，以后启动即自动连接并切换。";
        }
        catch (Exception ex)
        {
            status.Text = "读取设备失败，请刷新重试。错误代码 " + Code(ex);
        }
        finally { SetBusy(false); }
    }

    private async Task RunSelectionAsync(Output target = null)
    {
        var output = target ?? choices.SelectedItem as Output;
        if (output == null || (target != null && busy)) return;
        choices.SelectedItem = output;
        SetBusy(true);
        SetConnection("正在连接并切换…", Color.RoyalBlue);
        status.Text = "正在连接并切换到 " + output.Name + "…";
        try
        {
            await Task.Run(() => ConnectAndSwitch(output.Id));
            try
            {
                if (savedId != output.Id)
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(Settings));
                    File.WriteAllText(Settings, output.Id);
                    savedId = output.Id;
                }
            }
            catch (IOException)
            {
                status.Text = "已切换播放输出，但无法保存耳机选择。";
                return;
            }
            catch (UnauthorizedAccessException)
            {
                status.Text = "已切换播放输出，但无法保存耳机选择。";
                return;
            }

            status.Text = "已切换到 " + output.Name;
            SetConnection("已连接 · 默认播放输出", Color.SeaGreen);
        }
        catch (TimeoutException ex)
        {
            status.Text = ex.Message;
            if (!Visible) ShowWindow();
        }
        catch (Exception ex)
        {
            status.Text = "连接或切换失败。请确认耳机已开机且在附近，然后重试。错误代码 " + Code(ex);
            if (!Visible) ShowWindow();
        }
        finally
        {
            if (!IsDisposed) SetBusy(false);
        }
    }

    private async Task DisconnectAndSwitchAsync()
    {
        if (busy) return;
        var wired = wiredChoices.SelectedItem as Output;
        var selected = choices.SelectedItem as Output;
        string bluetoothId = savedId ?? (selected != null && selected.Bluetooth ? selected.Id : null);
        if (wired == null || bluetoothId == null || wired.Id == bluetoothId)
        {
            status.Text = bluetoothId == null
                ? "请先使用「连接并切换」保存蓝牙耳机。"
                : "请插入有线耳机，刷新设备，再选择要切回的有线播放设备。";
            ShowWindow();
            return;
        }

        SetBusy(true);
        status.Text = "正在切回 " + wired.Name + "…";
        try
        {
            string disconnectError = await Task.Run(() =>
            {
                using (var audio = new Audio())
                {
                    if (!audio.IsActive(wired.Id))
                        throw new InvalidOperationException("有线播放设备当前不可用。请插入耳机并刷新设备。");
                    audio.SetDefault(wired.Id);
                    try
                    {
                        if (!audio.IsActive(bluetoothId)) return null;
                        audio.Disconnect(bluetoothId);
                        var elapsed = Stopwatch.StartNew();
                        while (audio.IsActive(bluetoothId))
                        {
                            if (elapsed.Elapsed >= TimeSpan.FromSeconds(10)) return "Windows 未确认蓝牙断开。";
                            Thread.Sleep(80);
                        }
                        return null;
                    }
                    catch (Exception ex)
                    {
                        return "蓝牙断开未确认。错误代码 " + Code(ex);
                    }
                }
            });
            if (IsDisposed) return;
            status.Text = disconnectError == null
                ? "蓝牙已断开，当前输出为 " + wired.Name
                : "已切换到 " + wired.Name + "。" + disconnectError;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(WiredSettings));
                File.WriteAllText(WiredSettings, wired.Id);
            }
            catch (IOException) { status.Text += " 有线设备选择未保存。"; }
            catch (UnauthorizedAccessException) { status.Text += " 有线设备选择未保存。"; }
            if (disconnectError != null && !Visible) ShowWindow();
        }
        catch (Exception ex)
        {
            if (IsDisposed) return;
            status.Text = ex is InvalidOperationException ? ex.Message : "切换有线输出失败。错误代码 " + Code(ex);
            if (!Visible) ShowWindow();
        }
        finally { if (!IsDisposed) SetBusy(false); }
    }

    private static string Code(Exception ex) { return "0x" + ex.HResult.ToString("X8"); }

    private static void ConnectAndSwitch(string id)
    {
        using (var audio = new Audio())
        {
            if (!audio.IsActive(id))
            {
                try { audio.Connect(id); }
                catch (System.Runtime.InteropServices.COMException)
                {
                    if (!audio.IsActive(id)) throw;
                }

                var elapsed = Stopwatch.StartNew();
                while (!audio.IsActive(id))
                {
                    if (elapsed.Elapsed >= TimeSpan.FromSeconds(15))
                        throw new TimeoutException("等待连接超时。请确认蓝牙已开启、耳机已开机且在附近，然后重试。");
                    Thread.Sleep(80);
                }
            }
            audio.SetDefault(id);
        }
    }
}

