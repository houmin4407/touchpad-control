using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace TouchpadControl;

/// <summary>
/// 托盘常驻的 ApplicationContext：
/// 持有隐藏消息窗口、原始输入监听器、手势引擎与托盘菜单。
/// </summary>
internal sealed class TrayContext : ApplicationContext
{
    private const string RunKeyName = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RunValueName = "TouchpadControl";

    private readonly Config _config;
    private readonly HiddenWindow _window;
    private readonly RawInputListener _listener;
    private readonly GestureEngine _engine;
    private readonly NotifyIcon _tray;
    private readonly ToolStripMenuItem _menuDrag;
    private readonly ToolStripMenuItem _menuSnap;
    private readonly ToolStripMenuItem _menuCursorFollow;
    private readonly ToolStripMenuItem _menuSpeed;
    private readonly ToolStripMenuItem _menuStartup;

    public TrayContext(Config config)
    {
        _config = config;

        // 隐藏消息窗口（原始输入目标）
        _window = new HiddenWindow();
        _ = _window.Handle; // 强制创建句柄

        _listener = new RawInputListener(_window.Handle);
        _listener.TouchReport += OnTouchReport;
        _listener.Log += Logger.Log;
        _window.InputArrived += _listener.HandleWmInput;
        _window.DeviceChanged += _listener.OnDeviceChange;

        _engine = new GestureEngine(config);
        _engine.Log += Logger.Log;

        bool registered = _listener.Register();

        _tray = new NotifyIcon
        {
            Icon = IconFactory.Create(),
            Text = "触摸板控制 - 三指拖窗",
            Visible = true,
        };
        _tray.DoubleClick += (_, _) => ToggleDrag();

        var menu = new ContextMenuStrip();
        _menuDrag = new ToolStripMenuItem("三指拖窗: 已启用", null, (_, _) => ToggleDrag());
        _menuSnap = new ToolStripMenuItem("边缘吸附", null, (_, _) => ToggleSnap());
        _menuCursorFollow = new ToolStripMenuItem("光标跟随窗口", null, (_, _) => ToggleCursorFollow());
        _menuSpeed = new ToolStripMenuItem("拖动速度");
        foreach (var (label, value) in new[]
                 {
                     ("4×", 4.0),
                     ("6×", 6.0),
                     ("8×", 8.0),
                     ("10×", 10.0),
                     ("12×", 12.0),
                     ("14×", 14.0),
                 })
        {
            var speedItem = new ToolStripMenuItem(label) { Tag = value };
            speedItem.Click += (_, _) => SetSpeed((double)speedItem.Tag!);
            _menuSpeed.DropDownItems.Add(speedItem);
        }
        _menuStartup = new ToolStripMenuItem("开机自启", null, (_, _) => ToggleAutoStart());
        menu.Items.Add(_menuDrag);
        menu.Items.Add(_menuSnap);
        menu.Items.Add(_menuCursorFollow);
        menu.Items.Add(_menuSpeed);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(_menuStartup);
        menu.Items.Add(new ToolStripMenuItem("诊断信息", null, (_, _) => ShowDiagnostics()));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(new ToolStripMenuItem("退出", null, (_, _) => ExitApp()));
        _tray.ContextMenuStrip = menu;
        UpdateMenu();

        if (registered)
        {
            _tray.ShowBalloonTip(3000, "触摸板控制", "三指按住触摸板并移动即可拖动窗口（单击图标可开关）", ToolTipIcon.Info);
        }
        else
        {
            _tray.ShowBalloonTip(6000, "触摸板控制", "未检测到 Precision Touchpad (PTP) 触摸板。右键图标 → 诊断信息 查看详情。", ToolTipIcon.Warning);
        }
    }

    private void OnTouchReport(TouchpadReport report)
    {
        try
        {
            _engine.OnReport(report);
        }
        catch (Exception ex)
        {
            Logger.LogAlways($"处理触摸报告异常: {ex}");
        }
    }

    private void ToggleDrag()
    {
        _config.Enabled = !_config.Enabled;
        _config.Save();
        if (!_config.Enabled)
        {
            _engine.Reset();
        }
        UpdateMenu();
    }

    private void ToggleSnap()
    {
        _config.SnapEnabled = !_config.SnapEnabled;
        _config.Save();
        UpdateMenu();
    }

    private void ToggleCursorFollow()
    {
        _config.CursorFollows = !_config.CursorFollows;
        _config.Save();
        UpdateMenu();
    }

    private void SetSpeed(double value)
    {
        _config.Sensitivity = value;
        _config.Save();
        UpdateMenu();
    }

    private void ToggleAutoStart()
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKeyName);
            if (IsAutoStartEnabled())
            {
                key.DeleteValue(RunValueName, false);
            }
            else
            {
                key.SetValue(RunValueName, $"\"{Environment.ProcessPath}\"");
            }
            UpdateMenu();
        }
        catch (Exception ex)
        {
            MessageBox.Show($"设置开机自启失败：{ex.Message}", "触摸板控制", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private bool IsAutoStartEnabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyName);
            return key?.GetValue(RunValueName) is string value && value.Contains(Environment.ProcessPath ?? string.Empty, StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    private void ShowDiagnostics()
    {
        string report = TouchpadDiagnostics.BuildReport();
        try
        {
            Directory.CreateDirectory(Config.ConfigDir);
            File.WriteAllText(Config.InfoPath, report, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        }
        catch
        {
        }
        MessageBox.Show(report, "触摸板控制 - 诊断信息", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    private void UpdateMenu()
    {
        _menuDrag.Checked = _config.Enabled;
        _menuDrag.Text = _config.Enabled ? "三指拖窗: 已启用" : "三指拖窗: 已禁用";
        _menuSnap.Checked = _config.SnapEnabled;
        _menuCursorFollow.Checked = _config.CursorFollows;
        foreach (ToolStripMenuItem item in _menuSpeed.DropDownItems)
        {
            item.Checked = Math.Abs((double)item.Tag! - _config.Sensitivity) < 0.001;
        }
        _menuStartup.Checked = IsAutoStartEnabled();
    }

    private void ExitApp()
    {
        Logger.Log("用户退出");
        _tray.Visible = false;
        _tray.Dispose();
        _listener.Dispose();
        _engine.Reset();
        _engine.Dispose();
        _window.Dispose();
        ExitThread();
    }
}
