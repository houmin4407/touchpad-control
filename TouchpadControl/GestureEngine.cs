namespace TouchpadControl;

/// <summary>
/// 三指手势状态机：
///   - 连续报告 ≥3 个接触点 → 累计手指移动距离，超过阈值后开始拖拽
///   - 光标位于窗口标题栏 → 移动窗口；位于窗口客户区 → 模拟按住左键拖动（选择文本/项目）
///   - 连续报告 &lt;3 个接触点 → 结束拖拽（松手）
/// 坐标均为 HID 逻辑单位，通过 MmPerUnit 与屏幕 DPI 换算成像素。
/// </summary>
internal sealed class GestureEngine
{
    private enum DragMode
    {
        None,
        Window,    // 标题栏：移动窗口
        LeftDrag,  // 客户区：模拟左键拖拽
    }

    private const int StableReportsToArm = 2;   // 连续 2 次报告 ≥3 指才进入预备状态
    private const int ReportsToEnd = 2;         // 连续 2 次报告 1~2 指才结束拖动（防抖）
    private const int WatchdogIntervalMs = 200; // 看门狗检查间隔
    private const int DragStaleTimeoutMs = 400; // 无新触摸报告超过该时长强制结束拖动（防卡死）

    private readonly Config _config;
    private readonly WindowDragger _windowDragger = new();
    private readonly LeftDragSimulator _leftDrag = new();
    private readonly object _sync = new();
    private DateTime _lastReportTime = DateTime.UtcNow;
    private System.Threading.Timer? _watchdog;

    private double _mmPerUnit = 0.01;
    private (double X, double Y)? _lastCentroid;
    private double _accumulatedDistance;   // 逻辑单位
    private int _stableThree;
    private int _belowThree;
    private bool _dragging;
    private bool _armed;
    private DragMode _dragMode = DragMode.None;
    private double _pxPerUnit;             // 拖动开始时计算
    private bool _moveFailedLogged;

    public event Action<string>? Log;

    public GestureEngine(Config config)
    {
        _config = config;
        _windowDragger.Log += message => Log?.Invoke(message);
        _watchdog = new System.Threading.Timer(WatchdogTick, null, WatchdogIntervalMs, WatchdogIntervalMs);
    }

    public bool IsDragging => _dragging;

    /// <summary>处理一次触摸报告（在 UI 线程调用）。</summary>
    public void OnReport(TouchpadReport report)
    {
        if (!_config.Enabled)
        {
            return;
        }

        lock (_sync)
        {
            _lastReportTime = DateTime.UtcNow;
            ProcessReport(report);
        }
    }

    private void ProcessReport(TouchpadReport report)
    {
        if (report.MmPerUnit > 0)
        {
            _mmPerUnit = report.MmPerUnit;
        }

        var contacts = report.Contacts;
        int count = contacts.Count;

        if (count >= 3)
        {
            _belowThree = 0;

            // 接触点质心（顺序无关，稳定）
            double cx = 0, cy = 0;
            foreach (var c in contacts)
            {
                cx += c.X;
                cy += c.Y;
            }
            cx /= count;
            cy /= count;

            if (_dragging)
            {
                if (_lastCentroid is { } prev)
                {
                    double dx = (cx - prev.X) * _config.Sensitivity;
                    double dy = (cy - prev.Y) * _config.Sensitivity;
                    int px = (int)Math.Round(dx * _pxPerUnit);
                    int py = (int)Math.Round(dy * _pxPerUnit);
                    if (_dragMode == DragMode.Window)
                    {
                        if (!_windowDragger.MoveBy(px, py) && !_moveFailedLogged)
                        {
                            _moveFailedLogged = true;
                            Log?.Invoke("拖动移动失败");
                        }
                    }
                    else if (_dragMode == DragMode.LeftDrag)
                    {
                        _leftDrag.MoveBy(px, py);
                    }
                }
                _lastCentroid = (cx, cy);
                return;
            }

            _stableThree++;
            if (_stableThree >= StableReportsToArm)
            {
                if (_lastCentroid is { } prev)
                {
                    double dist = Math.Sqrt((cx - prev.X) * (cx - prev.X) + (cy - prev.Y) * (cy - prev.Y));
                    _accumulatedDistance += dist;
                    if (!_armed && _accumulatedDistance >= _config.StartThresholdMm / _mmPerUnit)
                    {
                        _armed = true;
                        BeginDrag(cx, cy);
                    }
                }
            }
            _lastCentroid = (cx, cy);
        }
        else
        {
            // 接触点不足 3 个
            _lastCentroid = null;
            _stableThree = 0;
            _armed = false;
            _accumulatedDistance = 0;

            if (_dragging)
            {
                if (count == 0)
                {
                    // 所有手指完全抬起：立即结束拖动（无需防抖），确保松手即触发边缘吸附
                    EndDrag();
                }
                else
                {
                    _belowThree++;
                    if (_belowThree >= ReportsToEnd)
                    {
                        EndDrag();
                    }
                }
            }
            else
            {
                _belowThree = 0;
            }
        }
    }

    /// <summary>功能被禁用或程序退出时调用，立即结束拖拽（含左键抬起，避免左键卡住）。</summary>
    public void Reset()
    {
        if (_dragging)
        {
            EndDrag();
        }
        _dragMode = DragMode.None;
        _lastCentroid = null;
        _stableThree = 0;
        _belowThree = 0;
        _armed = false;
        _accumulatedDistance = 0;
    }

    private void BeginDrag(double cx, double cy)
    {
        if (!NativeMethods.GetCursorPos(out var pt))
        {
            _stableThree = 0;
            _accumulatedDistance = 0;
            _armed = false;
            return;
        }

        IntPtr hit = NativeMethods.WindowFromPoint(pt);
        IntPtr hwnd = WindowDragger.ResolveTopLevel(hit);
        if (hwnd == IntPtr.Zero)
        {
            Log?.Invoke("未找到可拖动的窗口，忽略本次手势");
            _stableThree = 0;
            _accumulatedDistance = 0;
            _armed = false;
            return;
        }

        // 拖动开始瞬间按光标所在显示器 DPI 计算毫米→像素换算
        _pxPerUnit = ComputePxPerUnit();
        _moveFailedLogged = false;

        if (WindowDragger.IsCaptionArea(hit, pt.X, pt.Y))
        {
            // 光标在标题栏（可拖区域）→ 移动窗口
            _windowDragger.Begin(hwnd, _config);
            _dragMode = DragMode.Window;
            Log?.Invoke($"开始拖窗 0x{hwnd.ToInt64():X}");
        }
        else
        {
            // 光标在窗口客户区 → 模拟按住左键拖动（文本/项目选择）
            _leftDrag.Begin();
            _dragMode = DragMode.LeftDrag;
            Log?.Invoke($"开始左键拖拽（客户区）0x{hwnd.ToInt64():X}");
        }

        _dragging = true;
        _lastCentroid = (cx, cy);
    }

    private void EndDrag()
    {
        if (_dragMode == DragMode.Window)
        {
            _windowDragger.End();
        }
        else if (_dragMode == DragMode.LeftDrag)
        {
            _leftDrag.End();
        }
        _dragMode = DragMode.None;
        _dragging = false;
        _belowThree = 0;
        // 统一重置预备状态，避免看门狗/异常路径结束后残留导致下次手势无法启动
        _armed = false;
        _accumulatedDistance = 0;
        _stableThree = 0;
        Log?.Invoke("结束拖拽");
    }

    /// <summary>
    /// 看门狗：若设备停止上报触摸报告（例如非规范设备在抬指后不再发报告），
    /// 强制结束拖动，防止拖拽状态卡死导致后续手势异常、边缘吸附永不触发。
    /// </summary>
    private void WatchdogTick(object? state)
    {
        lock (_sync)
        {
            if (_dragging && (DateTime.UtcNow - _lastReportTime).TotalMilliseconds > DragStaleTimeoutMs)
            {
                Log?.Invoke("拖拽超时（无新触摸报告），自动结束");
                EndDrag();
            }
        }
    }

    public void Dispose()
    {
        Reset(); // 确保左键抬起，不残留按下状态
        _watchdog?.Dispose();
        _watchdog = null;
    }

    private double ComputePxPerUnit()
    {
        double dpi = 96.0;
        try
        {
            if (NativeMethods.GetCursorPos(out var pt))
            {
                IntPtr monitor = NativeMethods.MonitorFromPoint(pt, NativeMethods.MONITOR_DEFAULTTONEAREST);
                if (monitor != IntPtr.Zero &&
                    NativeMethods.GetDpiForMonitor(monitor, NativeMethods.MDT_EFFECTIVE_DPI, out uint dpiX, out _) == 0)
                {
                    dpi = dpiX;
                }
            }
        }
        catch
        {
            // 取不到 DPI 时按 96 处理
        }
        return _mmPerUnit / 25.4 * dpi;
    }
}
