using System.Runtime.InteropServices;
using System.Text;

namespace TouchpadControl;

/// <summary>
/// 查找并移动窗口。三指拖动期间用 SetWindowPos 按手指位移增量移动窗口，
/// 松手时若窗口贴近屏幕边缘则执行 Aero Snap 风格的吸附。
/// </summary>
internal sealed class WindowDragger
{
    private static readonly HashSet<string> ExcludedClasses = new(StringComparer.OrdinalIgnoreCase)
    {
        "Progman",              // 桌面
        "WorkerW",              // 桌面壁纸层
        "Shell_TrayWnd",        // 任务栏
        "Shell_SecondaryTrayWnd", // 副屏任务栏
    };

    private const int SnapThresholdPx = 20;
    private const int ShowMaximized = 3; // SW_MAXIMIZE
    private const int CaptionMinVisiblePx = 40; // 标题栏至少保留的可视尺寸（拉回钳制）

    private IntPtr _hwnd;
    private bool _active;
    private Config? _config;
    private bool _cursorFollows;
    private bool _warnedAccessDenied;

    public event Action<string>? Log;

    /// <summary>查找鼠标光标下的顶层窗口（排除桌面/任务栏）。</summary>
    public static IntPtr FindWindowUnderCursor()
    {
        if (!NativeMethods.GetCursorPos(out var pt))
        {
            return IntPtr.Zero;
        }

        IntPtr hit = NativeMethods.WindowFromPoint(pt);
        return ResolveTopLevel(hit);
    }

    /// <summary>把命中窗口解析为可拖动的顶层窗口（排除桌面/任务栏/我们的窗口）。</summary>
    public static IntPtr ResolveTopLevel(IntPtr hit)
    {
        if (hit == IntPtr.Zero)
        {
            return IntPtr.Zero;
        }

        IntPtr root = NativeMethods.GetAncestor(hit, NativeMethods.GA_ROOT);
        if (root == IntPtr.Zero || root == NativeMethods.GetDesktopWindow())
        {
            return IntPtr.Zero;
        }

        var className = new StringBuilder(256);
        NativeMethods.GetClassName(root, className, className.Capacity);
        if (className.Length > 0 && ExcludedClasses.Contains(className.ToString()))
        {
            return IntPtr.Zero;
        }

        return root;
    }

    /// <summary>
    /// 判断屏幕坐标是否位于窗口的标题栏（可拖动）区域。
    /// 通过 WM_NCHITTEST 让目标窗口自己判定：返回 HTCAPTION 即标题栏/自定义可拖区域；
    /// 客户区子窗口通常返回 HTCLIENT。命中窗口用光标下最顶层窗口（含子窗口）。
    /// </summary>
    public static bool IsCaptionArea(IntPtr hitWindow, int x, int y)
    {
        if (hitWindow == IntPtr.Zero)
        {
            return false;
        }

        IntPtr lParam = new IntPtr(((y & 0xFFFF) << 16) | (x & 0xFFFF)); // 屏幕坐标
        NativeMethods.SendMessageTimeout(
            hitWindow,
            NativeMethods.WM_NCHITTEST,
            IntPtr.Zero,
            lParam,
            NativeMethods.SMTO_ABORTIFHUNG,
            300,
            out IntPtr result);
        return result.ToInt64() == NativeMethods.HTCAPTION;
    }

    public bool IsActive => _active;

    public void Begin(IntPtr hwnd, Config config)
    {
        _hwnd = hwnd;
        _config = config;
        _cursorFollows = config.CursorFollows;
        _active = true;
        _warnedAccessDenied = false;

        // 最大化窗口先还原，才能被拖动（与鼠标拖动标题栏行为一致）
        if (NativeMethods.IsZoomed(hwnd))
        {
            NativeMethods.SendMessageTimeout(
                hwnd,
                NativeMethods.WM_SYSCOMMAND,
                (IntPtr)NativeMethods.SC_RESTORE,
                IntPtr.Zero,
                NativeMethods.SMTO_ABORTIFHUNG,
                300,
                out _);
            Log?.Invoke("已还原最大化窗口");
        }
    }

    /// <summary>按增量移动窗口。返回是否成功；窗口被销毁时返回 false。</summary>
    public bool MoveBy(int dx, int dy)
    {
        if (!_active || _hwnd == IntPtr.Zero || (dx == 0 && dy == 0))
        {
            return true;
        }

        if (!NativeMethods.GetWindowRect(_hwnd, out var rect))
        {
            Log?.Invoke("拖动中的窗口已不存在，结束拖动");
            End();
            return false;
        }

        // 光标跟随模式下：窗口位移 = 光标实际可移动量。
        // 光标到达虚拟屏幕边缘后会被系统钳制，这里同步钳制窗口位移，
        // 使窗口在光标贴边时停止移动（与原生拖动标题栏一致，避免窗口继续滑出屏幕）。
        if (_cursorFollows)
        {
            if (NativeMethods.GetCursorPos(out var cursor))
            {
                NativeMethods.GetVirtualScreenBounds(out int vsLeft, out int vsTop, out int vsRight, out int vsBottom);
                int targetX = Math.Clamp(cursor.X + dx, vsLeft, vsRight - 1);
                int targetY = Math.Clamp(cursor.Y + dy, vsTop, vsBottom - 1);
                dx = targetX - cursor.X;
                dy = targetY - cursor.Y;
                if (dx == 0 && dy == 0)
                {
                    return true; // 光标已在屏幕边缘，窗口保持不动
                }
            }
        }

        int newX = rect.Left + dx;
        int newY = rect.Top + dy;

        // 标题栏拉回：标题栏（窗口顶部区域）超出虚拟屏幕时，把窗口钳制回来，
        // 保证标题栏始终至少部分可见，便于后续继续拖动窗口。
        NativeMethods.GetVirtualScreenBounds(out int vsL, out int vsT, out int vsR, out int vsB);
        int minVisibleX = Math.Min(CaptionMinVisiblePx, rect.Width);   // 标题栏水平至少可见宽度
        int minVisibleY = Math.Min(CaptionMinVisiblePx, rect.Height);  // 标题栏垂直至少可见高度
        newY = Math.Clamp(newY, vsT, vsB - minVisibleY);
        newX = Math.Clamp(newX, vsL + minVisibleX - rect.Width, vsR - minVisibleX);

        bool ok = NativeMethods.SetWindowPos(
            _hwnd,
            IntPtr.Zero,
            newX,
            newY,
            0,
            0,
            NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOZORDER | NativeMethods.SWP_NOACTIVATE);

        // 光标跟随：让鼠标与窗口同步移动，保持光标在窗口上的相对位置不变
        // （三指拖动时 PTP 本身不产生指针移动，需手动同步）
        if (ok && _cursorFollows)
        {
            if (NativeMethods.GetCursorPos(out var cursor))
            {
                NativeMethods.SetCursorPos(cursor.X + dx, cursor.Y + dy);
            }
        }

        if (!ok && !_warnedAccessDenied)
        {
            _warnedAccessDenied = true;
            Log?.Invoke("无法移动窗口（可能是管理员权限窗口）。如需要，请以管理员身份运行本程序。");
        }
        return ok;
    }

    public void End()
    {
        if (!_active)
        {
            return;
        }
        _active = false;

        if (_hwnd != IntPtr.Zero)
        {
            if (_config is { SnapEnabled: true })
            {
                var snap = ComputeSnapTarget();
                if (snap.HasValue)
                {
                    Log?.Invoke($"边缘吸附: 位置=({snap.Value.rect.Left},{snap.Value.rect.Top}) 尺寸={snap.Value.rect.Width}x{snap.Value.rect.Height}");
                    ApplySnap(_hwnd, snap.Value);
                }
                else
                {
                    Log?.Invoke("边缘吸附未触发: 光标未贴近屏幕边缘");
                }
            }
            else
            {
                Log?.Invoke("边缘吸附未触发: 该功能已禁用");
            }
        }

        _hwnd = IntPtr.Zero;
        _config = null;
    }

    private void ApplySnap(IntPtr hwnd, (NativeMethods.RECT rect, int showCmd) target)
    {
        if (target.showCmd == ShowMaximized)
        {
            NativeMethods.SendMessageTimeout(
                hwnd,
                NativeMethods.WM_SYSCOMMAND,
                (IntPtr)NativeMethods.SC_MAXIMIZE,
                IntPtr.Zero,
                NativeMethods.SMTO_ABORTIFHUNG,
                300,
                out _);
        }
        else
        {
            NativeMethods.SetWindowPos(
                hwnd,
                IntPtr.Zero,
                target.rect.Left,
                target.rect.Top,
                target.rect.Width,
                target.rect.Height,
                NativeMethods.SWP_NOZORDER | NativeMethods.SWP_NOACTIVATE);
        }

        // 吸附完成后把光标移到吸附窗口的中心（与 Windows 原生吸附行为一致）
        if (_cursorFollows)
        {
            NativeMethods.SetCursorPos(target.rect.Left + target.rect.Width / 2, target.rect.Top + target.rect.Height / 2);
        }
    }

    /// <summary>
    /// 以光标位置与工作区边缘的距离计算吸附目标（而非窗口边缘）：
    /// 上边缘→最大化；左右→半屏；四角→四分之一屏。
    /// </summary>
    private static (NativeMethods.RECT rect, int showCmd)? ComputeSnapTarget()
    {
        // 判定依据为光标位置，监视器取光标所在显示器
        if (!NativeMethods.GetCursorPos(out var cursor))
        {
            return null;
        }

        IntPtr monitor = NativeMethods.MonitorFromPoint(cursor, NativeMethods.MONITOR_DEFAULTTONEAREST);
        if (monitor == IntPtr.Zero)
        {
            return null;
        }

        var mi = new NativeMethods.MONITORINFO { cbSize = (uint)Marshal.SizeOf<NativeMethods.MONITORINFO>() };
        if (!NativeMethods.GetMonitorInfo(monitor, ref mi))
        {
            return null;
        }

        var work = mi.rcWork;
        bool nearLeft = Math.Abs(cursor.X - work.Left) <= SnapThresholdPx;
        bool nearRight = Math.Abs(work.Right - cursor.X) <= SnapThresholdPx;
        bool nearTop = Math.Abs(cursor.Y - work.Top) <= SnapThresholdPx;
        bool nearBottom = Math.Abs(work.Bottom - cursor.Y) <= SnapThresholdPx;

        int halfW = work.Width / 2;
        int halfH = work.Height / 2;

        if (nearTop && !nearLeft && !nearRight)
        {
            // 最大化目标矩形取工作区（用于吸附后光标定位）
            return (work, ShowMaximized);
        }

        if (nearLeft && !nearTop && !nearBottom)
        {
            return (new NativeMethods.RECT { Left = work.Left, Top = work.Top, Right = work.Left + halfW, Bottom = work.Top + work.Height }, 0);
        }

        if (nearRight && !nearTop && !nearBottom)
        {
            return (new NativeMethods.RECT { Left = work.Left + halfW, Top = work.Top, Right = work.Right, Bottom = work.Top + work.Height }, 0);
        }

        if (nearLeft && nearTop)
        {
            return (new NativeMethods.RECT { Left = work.Left, Top = work.Top, Right = work.Left + halfW, Bottom = work.Top + halfH }, 0);
        }

        if (nearRight && nearTop)
        {
            return (new NativeMethods.RECT { Left = work.Left + halfW, Top = work.Top, Right = work.Right, Bottom = work.Top + halfH }, 0);
        }

        if (nearLeft && nearBottom)
        {
            return (new NativeMethods.RECT { Left = work.Left, Top = work.Top + halfH, Right = work.Left + halfW, Bottom = work.Bottom }, 0);
        }

        if (nearRight && nearBottom)
        {
            return (new NativeMethods.RECT { Left = work.Left + halfW, Top = work.Top + halfH, Right = work.Right, Bottom = work.Bottom }, 0);
        }

        return null;
    }
}
