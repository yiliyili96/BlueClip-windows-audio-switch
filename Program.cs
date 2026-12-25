using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

[assembly: System.Reflection.AssemblyFileVersion("1.1.1.0")]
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
    private static readonly Color Cream = Color.FromArgb(250, 245, 235);
    private static readonly Color Ink = Color.FromArgb(51, 39, 62);
    private static readonly string Settings = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "BluetoothHeadphones", "endpoint.txt");
    private static readonly string WiredSettings = Path.Combine(Path.GetDirectoryName(Settings), "wired-endpoint.txt");

    private readonly Label status = new Label();
    private readonly ComboBox choices = new ComboBox();
    private readonly Button connect = new ActionCard("连接并切换", true);
    private readonly Button refresh = new Button();
    private readonly CheckBox otherOutputs = new CheckBox();
    private readonly ComboBox wiredChoices = new ComboBox();
    private readonly ComboBox microphones = new ComboBox();
    private readonly Label microphoneStatus = new Label();
    private readonly Button setMicrophone = new Button();
    private readonly Button disconnect = new ActionCard("断开蓝牙并切回有线", false);
    private readonly ToolStripMenuItem trayDisconnect = new ToolStripMenuItem("断开蓝牙并切回有线");
    private readonly Label connection = new Label();
    private readonly NotifyIcon tray = new NotifyIcon();
    private readonly ContextMenuStrip trayMenu = new ContextMenuStrip();
    private readonly System.Windows.Forms.Timer monitor = new System.Windows.Forms.Timer();
    private readonly Icon appIcon = new Icon(typeof(SwitchWindow), "BlueClip.ico");
    private bool busy, checking, exiting;
    private string savedId;

    public SwitchWindow(EventWaitHandle showWindow, bool configure)
    {
        Text = "BlueClip · 蓝牙耳机切换";
        Icon = appIcon;
        StartPosition = FormStartPosition.CenterScreen;
        Font = new Font("Microsoft YaHei UI", 10);
        AutoScaleMode = AutoScaleMode.Font;
        ClientSize = new Size(520, 516);
        BackColor = Cream;
        ForeColor = Ink;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = true;

        var title = new Label { Text = "BlueClip", Font = new Font(Font.FontFamily, 23, FontStyle.Bold) };
        title.SetBounds(23, 15, 320, 43);
        connection.SetBounds(25, 66, 470, 24);
        connection.Font = new Font(Font, FontStyle.Bold);
        status.SetBounds(25, 94, 470, 46);
        status.Text = "正在读取 Windows 播放设备…";
        var bluetoothLabel = new Label { Text = "蓝牙播放设备" };
        bluetoothLabel.SetBounds(25, 252, 320, 21);
        choices.SetBounds(25, 276, 470, 29);
        choices.AccessibleName = bluetoothLabel.Text;
        choices.DropDownStyle = ComboBoxStyle.DropDownList;
        connect.SetBounds(24, 143, 230, 98);
        disconnect.SetBounds(266, 143, 230, 98);
        refresh.SetBounds(392, 25, 103, 32);
        refresh.FlatStyle = FlatStyle.Flat;
        refresh.FlatAppearance.BorderColor = Color.FromArgb(204, 188, 165);
        refresh.Text = "刷新设备";
        otherOutputs.SetBounds(25, 372, 350, 26);
        otherOutputs.Text = "显示其他播放设备";
        var wiredLabel = new Label { Text = "切回时使用的有线播放设备" };
        wiredLabel.SetBounds(25, 312, 470, 21);
        wiredChoices.SetBounds(25, 336, 470, 29);
        wiredChoices.DropDownStyle = ComboBoxStyle.DropDownList;
        wiredChoices.AccessibleName = wiredLabel.Text;
        var microphoneLabel = new Label { Text = "声音输入（麦克风）" };
        microphoneLabel.SetBounds(25, 418, 470, 22);
        microphones.SetBounds(25, 444, 339, 29);
        microphones.DropDownStyle = ComboBoxStyle.DropDownList;
        microphones.AccessibleName = microphoneLabel.Text;
        setMicrophone.SetBounds(375, 442, 120, 32);
        setMicrophone.Text = "设为默认输入";
        setMicrophone.FlatStyle = refresh.FlatStyle;
        setMicrophone.FlatAppearance.BorderColor = refresh.FlatAppearance.BorderColor;
        microphoneStatus.SetBounds(25, 481, 470, 27);
        Controls.AddRange(new Control[] {
            title, connection, status, connect, disconnect, bluetoothLabel, choices, wiredLabel,
            wiredChoices, refresh, otherOutputs, microphoneLabel, microphones, setMicrophone, microphoneStatus
        });
        setMicrophone.Click += async (sender, e) => await SetMicrophoneAsync();
        microphones.SelectedIndexChanged += (sender, e) =>
            setMicrophone.Enabled = !busy && microphones.SelectedItem != null;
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

    private sealed class ActionCard : Button
    {
        private readonly bool wireless;

        public ActionCard(string label, bool wireless)
        {
            Text = label;
            this.wireless = wireless;
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Cream);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            bool hover = Enabled && ClientRectangle.Contains(PointToClient(MousePosition));
            Color accent = wireless ? Color.FromArgb(211, 191, 243) : Color.FromArgb(242, 211, 159);
            Tile(g, new Rectangle(1, 4, Width - 2, Height - 5), 20, Color.FromArgb(224, 211, 190));
            Tile(g, new Rectangle(1, 1, Width - 2, Height - 5), 20,
                hover ? accent : Color.FromArgb(255, 252, 246));
            int x = Width / 2;
            Color line = Enabled ? Ink : SystemColors.GrayText;
            using (var brush = new SolidBrush(accent))
                g.FillEllipse(brush, x - 23, 12, 46, 46);
            using (var pen = new Pen(line, 2.6f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            {
                if (wireless)
                    g.DrawLines(pen, new[] { new Point(x - 9, 25), new Point(x + 9, 43),
                        new Point(x, 50), new Point(x, 20), new Point(x + 9, 28), new Point(x - 9, 45) });
                else
                {
                    g.DrawLine(pen, x - 5, 22, x - 5, 29);
                    g.DrawLine(pen, x + 5, 22, x + 5, 29);
                    g.DrawArc(pen, x - 10, 24, 20, 18, 0, 180);
                    g.DrawLine(pen, x - 10, 33, x + 10, 33);
                    g.DrawLine(pen, x, 42, x, 50);
                }
            }
            TextRenderer.DrawText(g, Text, Font, new Rectangle(9, 62, Width - 18, 26), line,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g, Rectangle.Inflate(ClientRectangle, -8, -8));
        }

        private static void Tile(Graphics g, Rectangle rect, int radius, Color color)
        {
            using (var path = new GraphicsPath())
            using (var brush = new SolidBrush(color))
            {
                int d = radius * 2;
                path.AddArc(rect.Left, rect.Top, d, d, 180, 90);
                path.AddArc(rect.Right - d, rect.Top, d, d, 270, 90);
                path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
                path.AddArc(rect.Left, rect.Bottom - d, d, d, 90, 90);
                path.CloseFigure();
                g.FillPath(brush, path);
            }
        }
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
        microphones.Enabled = !busy && microphones.Items.Count > 0;
        setMicrophone.Enabled = !busy && microphones.SelectedItem != null;
    }

    private async Task RefreshMicrophonesAsync()
    {
        try
        {
            string defaultId = null;
            var inputs = await Task.Run(() =>
            {
                using (var audio = new Audio())
                {
                    var available = audio.List(capture: true).OrderBy(input => input.Name).ToArray();
                    try { defaultId = audio.DefaultId(1, capture: true); }
                    catch (System.Runtime.InteropServices.COMException ex)
                    {
                        if ((uint)ex.ErrorCode != 0x80070490) throw;
                    }
                    return available;
                }
            });
            if (IsDisposed) return;
            microphones.Items.Clear();
            microphones.Items.AddRange(inputs);
            int index = Array.FindIndex(inputs, input => input.Id == defaultId);
            microphones.SelectedIndex = index;
            microphoneStatus.Text = index >= 0 ? "当前默认输入：" + inputs[index].Name :
                inputs.Length == 0 ? "没有可用的麦克风。" : "请选择麦克风。";
        }
        catch (Exception ex)
        {
            if (IsDisposed) return;
            microphones.Items.Clear();
            microphoneStatus.Text = "读取麦克风失败。错误代码 " + Code(ex);
        }
    }

    private async Task SetMicrophoneAsync()
    {
        var input = microphones.SelectedItem as Output;
        if (busy || input == null) return;
        SetBusy(true);
        try
        {
            await Task.Run(() =>
            {
                using (var audio = new Audio())
                    audio.SetDefault(input.Id, capture: true);
            });
            await RefreshMicrophonesAsync();
        }
        catch (Exception ex)
        {
            if (!IsDisposed) microphoneStatus.Text = "切换麦克风失败。请刷新设备后重试。错误代码 " + Code(ex);
        }
        finally { if (!IsDisposed) SetBusy(false); }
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
            await RefreshMicrophonesAsync();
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
            await RefreshMicrophonesAsync();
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
            await RefreshMicrophonesAsync();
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

