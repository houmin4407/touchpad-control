using System.Runtime.InteropServices;
using System.Text;

namespace TouchpadControl;

/// <summary>
/// --selftest 模式：创建一个真实测试窗口，注入模拟的三指手势数据，
/// 验证「手势引擎 → 窗口移动」完整链路。返回 0 表示通过。
/// </summary>
internal static class Selftest
{
    public static int Run()
    {
        var sb = new StringBuilder();
        sb.AppendLine("=== 触摸板控制 · 三指拖窗自检 ===");
        try
        {
            Logger.LogAlways("[selftest] 开始");
            if (!NativeMethods.GetCursorPos(out var pt))
            {
                sb.AppendLine("失败: 无法获取光标位置");
                return Finish(sb, 1);
            }
            Logger.LogAlways($"[selftest] 光标位置: ({pt.X},{pt.Y})");

            // 在光标位置创建一个真实测试窗口
            using var form = new Form
            {
                Text = "TouchpadControl Selftest",
                FormBorderStyle = FormBorderStyle.FixedSingle,
                StartPosition = FormStartPosition.Manual,
                Size = new Size(320, 200),
                TopMost = true,
                ShowInTaskbar = false,
                Location = new Point(pt.X - 160, pt.Y - 100),
            };
            Logger.LogAlways("[selftest] 测试窗口已创建");
            form.Show();
            IntPtr hwnd = form.Handle;
            Logger.LogAlways($"[selftest] 测试窗口句柄: 0x{hwnd.ToInt64():X}");

            // 把光标对准测试窗口中心并置顶，排除共享桌面上其他窗口/实时光标的干扰
            if (!AimAtWindow(hwnd))
            {
                sb.AppendLine("测试环境异常: 光标无法对准测试窗口（可能被其他置顶窗口遮挡），请稍后重试");
                return Finish(sb, 1);
            }

            if (!NativeMethods.GetWindowRect(hwnd, out var before))
            {
                sb.AppendLine("失败: 无法读取测试窗口位置");
                return Finish(sb, 1);
            }

            var config = new Config { Enabled = true, SnapEnabled = false, StartThresholdMm = 1.0, Sensitivity = 1.0, CursorFollows = true };
            var engine = new GestureEngine(config);
            Logger.LogAlways("[selftest] 手势引擎已创建");

            AimAtWindow(hwnd);
            NativeMethods.GetCursorPos(out var cursorBefore);

            // 拖动方向自适应：远离光标所在侧的屏幕边缘（避免光标贴边时被钳制导致无位移）
            NativeMethods.GetVirtualScreenBounds(out int vsLeft, out _, out int vsRight, out _);
            double dir = cursorBefore.X < (vsLeft + vsRight) / 2.0 ? 1.0 : -1.0;

            // 模拟三指手势：三个触点以 20 逻辑单位/帧 沿远离屏幕边缘的方向移动，共 60 帧
            // (1 单位 = 0.01mm，阈值 1mm = 100 单位，之后继续移动应驱动窗口位移)
            double x = 100;
            for (int i = 0; i < 60; i++)
            {
                x += 20 * dir;
                var contacts = new List<TouchContact>
                {
                    new(1, x, 0),
                    new(2, x + 100, 0),
                    new(3, x + 200, 0),
                };
                engine.OnReport(new TouchpadReport(3, contacts, 0.01));
            }
            Logger.LogAlways("[selftest] 三指手势模拟完成");

            NativeMethods.GetWindowRect(hwnd, out var after);
            NativeMethods.GetCursorPos(out var cursorAfter);
            bool moved = after.Left != before.Left || after.Top != before.Top;
            // 光标应与窗口同步移动（位移一致，允许 8px 容差以吸收测试期间用户的真实鼠标移动）
            bool cursorFollowed =
                Math.Abs((cursorAfter.X - cursorBefore.X) - (after.Left - before.Left)) <= 8 &&
                Math.Abs((cursorAfter.Y - cursorBefore.Y) - (after.Top - before.Top)) <= 8;
            Logger.LogAlways($"[selftest] 窗口位移: ({before.Left},{before.Top}) -> ({after.Left},{after.Top}) moved={moved} " +
                             $"光标: ({cursorBefore.X},{cursorBefore.Y}) -> ({cursorAfter.X},{cursorAfter.Y}) follow={cursorFollowed}");

            // 松手（触点减少到 2 → 1 → 0）
            engine.OnReport(new TouchpadReport(2, new List<TouchContact> { new(1, x, 0), new(2, x + 100, 0) }, 0.01));
            engine.OnReport(new TouchpadReport(1, new List<TouchContact> { new(1, x, 0) }, 0.01));
            engine.OnReport(new TouchpadReport(0, new List<TouchContact>(), 0.01));

            sb.AppendLine($"测试1 窗口移动: ({before.Left},{before.Top}) -> ({after.Left},{after.Top})");
            sb.AppendLine($"测试1 光标跟随: ({cursorBefore.X},{cursorBefore.Y}) -> ({cursorAfter.X},{cursorAfter.Y})");
            sb.AppendLine(moved && cursorFollowed
                ? "✓ 通过：三指手势驱动窗口移动，且光标同步跟随"
                : moved
                    ? "✗ 失败：窗口已移动但光标未跟随，请检查光标跟随逻辑"
                    : "✗ 失败：窗口未被移动，请检查手势引擎或运行环境");

            // ===== 测试2: 边缘吸附 =====
            config.SnapEnabled = true;
            IntPtr monitor = NativeMethods.MonitorFromWindow(hwnd, NativeMethods.MONITOR_DEFAULTTONEAREST);
            var mi = new NativeMethods.MONITORINFO { cbSize = (uint)Marshal.SizeOf<NativeMethods.MONITORINFO>() };
            bool snapOk = false;
            if (NativeMethods.GetMonitorInfo(monitor, ref mi))
            {
                var work = mi.rcWork;
                // 发起拖拽（越过启动阈值）
                AimAtWindow(hwnd);
                double gx = 100;
                for (int i = 0; i < 40; i++)
                {
                    gx += 20 * dir;
                    engine.OnReport(new TouchpadReport(3, new List<TouchContact> { new(1, gx, 0), new(2, gx + 100, 0), new(3, gx + 200, 0) }, 0.01));
                }
                // 把光标移到距工作区左缘 5px 处（吸附阈值内），模拟用户把光标拖到屏幕边缘
                NativeMethods.SetCursorPos(work.Left + 5, work.Top + 60);
                // 松手
                engine.OnReport(new TouchpadReport(2, new List<TouchContact> { new(1, gx, 0), new(2, gx + 100, 0) }, 0.01));
                engine.OnReport(new TouchpadReport(1, new List<TouchContact> { new(1, gx, 0) }, 0.01));
                engine.OnReport(new TouchpadReport(0, new List<TouchContact>(), 0.01));

                NativeMethods.GetWindowRect(hwnd, out var snapped);
                snapOk =
                    Math.Abs(snapped.Left - work.Left) <= 2 &&
                    Math.Abs(snapped.Right - (work.Left + work.Width / 2)) <= 2;
                Logger.LogAlways($"[selftest] 吸附后窗口: ({snapped.Left},{snapped.Top})-({snapped.Right},{snapped.Bottom})");
                sb.AppendLine($"测试2 边缘吸附: 实际=[{snapped.Left},{snapped.Top}]-[{snapped.Right},{snapped.Bottom}] 目标左半屏=[{work.Left},{work.Top}]-[{work.Left + work.Width / 2},{work.Bottom}]");
                sb.AppendLine(snapOk ? "✓ 通过：窗口吸附到左半屏" : "✗ 失败：窗口未吸附到左半屏");
            }
            else
            {
                sb.AppendLine("测试2 边缘吸附: ✗ 失败：无法获取显示器信息");
            }

            // ===== 测试3: 同时抬指（3→0 空报告）应立即结束拖拽 =====
            config.SnapEnabled = false;
            AimAtWindow(hwnd);
            double hx = 100;
            for (int i = 0; i < 40; i++)
            {
                hx += 20 * dir;
                engine.OnReport(new TouchpadReport(3, new List<TouchContact> { new(1, hx, 0), new(2, hx + 100, 0), new(3, hx + 200, 0) }, 0.01));
            }
            bool wasDraggingAfterStart = engine.IsDragging;
            engine.OnReport(new TouchpadReport(0, new List<TouchContact>(), 0.01)); // 模拟同时抬起全部手指
            bool endedOnZero = !engine.IsDragging;
            Logger.LogAlways($"[selftest] 同时抬指: 拖拽中={wasDraggingAfterStart} 空报告后已结束={endedOnZero}");
            sb.AppendLine($"测试3 同时抬指: 拖拽中={wasDraggingAfterStart} 空报告后立即结束={endedOnZero}");
            sb.AppendLine(wasDraggingAfterStart && endedOnZero ? "✓ 通过：0 触点报告立即结束拖拽" : "✗ 失败：拖拽状态未在 0 触点时结束");

            // ===== 测试4: 看门狗（设备静默时强制结束拖拽） =====
            AimAtWindow(hwnd);
            double wx = 100;
            for (int i = 0; i < 40; i++)
            {
                wx += 20 * dir;
                engine.OnReport(new TouchpadReport(3, new List<TouchContact> { new(1, wx, 0), new(2, wx + 100, 0), new(3, wx + 200, 0) }, 0.01));
            }
            bool startedAgain = engine.IsDragging;
            Thread.Sleep(700); // 不再上报任何报告，等待看门狗（400ms 超时）触发
            bool watchdogEnded = !engine.IsDragging;
            Logger.LogAlways($"[selftest] 看门狗: 再次拖拽={startedAgain} 静默后已结束={watchdogEnded}");
            sb.AppendLine($"测试4 看门狗: 再次拖拽={startedAgain} 静默700ms后强制结束={watchdogEnded}");
            sb.AppendLine(startedAgain && watchdogEnded ? "✓ 通过：设备静默时看门狗强制结束拖拽" : "✗ 失败：看门狗未结束拖拽");

            // ===== 测试5: 窗口客户区三指拖动 = 模拟左键拖拽（选择文本/项目） =====
            NativeMethods.GetWindowRect(hwnd, out var clientBefore);
            // 光标放到窗口客户区中心（非标题栏）
            NativeMethods.SetCursorPos(clientBefore.Left + clientBefore.Width / 2, clientBefore.Top + clientBefore.Height / 2);
            bool clientAimed = false;
            if (NativeMethods.GetCursorPos(out var cpt))
            {
                IntPtr chit = NativeMethods.WindowFromPoint(cpt);
                clientAimed = chit != IntPtr.Zero && NativeMethods.GetAncestor(chit, NativeMethods.GA_ROOT) == hwnd;
            }

            bool leftDragOk = false;
            if (clientAimed)
            {
                // 客户区不应判定为标题栏
                bool captionCheck = WindowDragger.IsCaptionArea(NativeMethods.WindowFromPoint(cpt), cpt.X, cpt.Y);
                NativeMethods.GetCursorPos(out var ldBefore);

                double cx2 = 100;
                for (int i = 0; i < 40; i++)
                {
                    cx2 += 20 * dir;
                    engine.OnReport(new TouchpadReport(3, new List<TouchContact> { new(1, cx2, 0), new(2, cx2 + 100, 0), new(3, cx2 + 200, 0) }, 0.01));
                }

                // 左键拖拽模式下：光标跟随手指移动（窗口不动）—— 移动即证明 LeftDrag 已激活（LEFTDOWN 已注入）
                NativeMethods.GetCursorPos(out var ldAfter);
                int ldDist = Math.Abs(ldAfter.X - ldBefore.X) + Math.Abs(ldAfter.Y - ldBefore.Y);

                // 松手 → 拖拽结束（LEFTUP 注入）
                engine.OnReport(new TouchpadReport(0, new List<TouchContact>(), 0.01));
                bool ended = !engine.IsDragging;

                NativeMethods.GetWindowRect(hwnd, out var clientAfter);
                bool windowNotMoved = clientAfter.Left == clientBefore.Left && clientAfter.Top == clientBefore.Top;
                leftDragOk = !captionCheck && ldDist >= 10 && windowNotMoved && ended;
                Logger.LogAlways($"[selftest] 客户区左键拖拽: 标题栏判定={captionCheck} 光标位移={ldDist}px 窗口未移动={windowNotMoved} 已结束={ended}");
                sb.AppendLine($"测试5 客户区左键拖拽: 客户区非标题栏={!captionCheck} 光标移动={ldDist}px 窗口未移动={windowNotMoved} 松手结束={ended}");
            }
            else
            {
                sb.AppendLine("测试5 客户区左键拖拽: ✗ 失败：光标无法对准测试窗口客户区");
            }
            sb.AppendLine(leftDragOk ? "✓ 通过：窗口客户区三指拖动模拟左键拖拽（可选中文本/项目）" : "✗ 失败：客户区左键拖拽模拟异常");

            // ===== 测试6: 标题栏拉回（窗口顶部不超出屏幕） =====
            bool captionKept = false;
            NativeMethods.GetVirtualScreenBounds(out _, out int vsTop6, out _, out _);
            NativeMethods.GetWindowRect(hwnd, out var t6Rect);
            // 先把窗口恢复为小尺寸并移到屏幕顶部附近（标题栏在屏内），随后向上猛拖
            NativeMethods.SetWindowPos(hwnd, IntPtr.Zero, t6Rect.Left, vsTop6 + 40, 320, 200,
                NativeMethods.SWP_NOZORDER | NativeMethods.SWP_NOACTIVATE);
            if (AimAtWindow(hwnd))
            {
                double ty6 = 1000;
                for (int i = 0; i < 60; i++)
                {
                    ty6 -= 20; // 触点向上移动
                    engine.OnReport(new TouchpadReport(3, new List<TouchContact> { new(1, 0, ty6), new(2, 100, ty6), new(3, 200, ty6) }, 0.01));
                }
                engine.OnReport(new TouchpadReport(0, new List<TouchContact>(), 0.01));
                NativeMethods.GetWindowRect(hwnd, out var t6After);
                captionKept = Math.Abs(t6After.Top - vsTop6) <= 1; // 窗口顶部被钳制在屏顶（标题栏可见）
                Logger.LogAlways($"[selftest] 标题栏拉回: 窗口Top={t6After.Top} 屏顶={vsTop6} 已拉回={captionKept}");
                sb.AppendLine($"测试6 标题栏拉回: 窗口Top={t6After.Top} 屏幕顶部={vsTop6} 标题栏保持屏内={captionKept}");
            }
            else
            {
                NativeMethods.GetWindowRect(hwnd, out var t6Fail);
                int failCaption = NativeMethods.GetSystemMetrics(NativeMethods.SM_CYCAPTION);
                var failHits = new List<string>();
                for (int dy = 2; dy <= Math.Max(failCaption, 30); dy += 2)
                {
                    bool ok6 = WindowDragger.IsCaptionArea(hwnd, t6Fail.Left + t6Fail.Width / 2, t6Fail.Top + dy);
                    failHits.Add($"+{dy}={(ok6 ? "Y" : "n")}");
                }
                sb.AppendLine($"测试6 标题栏拉回: ✗ 无法对准标题栏 窗口=({t6Fail.Left},{t6Fail.Top})-({t6Fail.Right},{t6Fail.Bottom}) 屏顶={vsTop6} SM_CYCAPTION={failCaption} 扫描={string.Join(" ", failHits)}");
            }
            sb.AppendLine(captionKept ? "✓ 通过：标题栏超出屏幕时被拉回屏内" : "✗ 失败：标题栏拉回异常");

            engine.Dispose();

            bool allPass = moved && cursorFollowed && snapOk && endedOnZero && watchdogEnded && leftDragOk && captionKept;
            sb.AppendLine(allPass ? "== 全部通过 ==" : "== 存在失败项 ==");
            return Finish(sb, allPass ? 0 : 1);
        }
        catch (Exception ex)
        {
            sb.AppendLine($"自检异常: {ex}");
            return Finish(sb, 1);
        }
    }

    /// <summary>
    /// 把测试窗口移到屏幕内安全位置，再把光标对准其标题栏（扫描 WM_NCHITTEST 找到
    /// 真正的 HTCAPTION 区域）并置顶，返回“光标下确实是测试窗口”。带重试。
    /// </summary>
    private static bool AimAtWindow(IntPtr hwnd)
    {
        NativeMethods.GetVirtualScreenBounds(out int vsLeft, out int vsTop, out int vsRight, out int vsBottom);

        for (int attempt = 0; attempt < 5; attempt++)
        {
            if (!NativeMethods.GetWindowRect(hwnd, out var rect))
            {
                return false;
            }

            // 标题栏（窗口顶部区域）若在屏幕外，先移到屏幕内安全位置。
            // 只要求标题栏可见（顶部 + 左右至少 100px），窗口比屏幕大时也能定位。
            bool topVisible = rect.Top >= vsTop && rect.Top <= vsBottom - 100;
            bool leftVisible = rect.Left >= vsLeft - (rect.Width - 100) && rect.Left <= vsRight - 100;
            if (!topVisible || !leftVisible)
            {
                int newLeft = vsLeft + Math.Max(0, (vsRight - vsLeft - rect.Width) / 2);
                int newTop = vsTop + Math.Max(60, (vsBottom - vsTop - rect.Height) / 2);
                NativeMethods.SetWindowPos(hwnd, IntPtr.Zero, newLeft, newTop, 0, 0,
                    NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOZORDER | NativeMethods.SWP_NOACTIVATE);
                continue; // 重新读取位置
            }

            // 扫描窗口顶部，找一个 WM_NCHITTEST 返回 HTCAPTION 的标题栏位置
            int cx = rect.Left + rect.Width / 2;
            int cyCaption = NativeMethods.GetSystemMetrics(NativeMethods.SM_CYCAPTION);
            int? captionY = null;
            for (int dy = 2; dy <= Math.Max(cyCaption, 30); dy += 2)
            {
                if (WindowDragger.IsCaptionArea(hwnd, cx, rect.Top + dy))
                {
                    captionY = rect.Top + dy;
                    break;
                }
            }
            if (captionY == null)
            {
                Thread.Sleep(80);
                continue;
            }

            NativeMethods.SetCursorPos(cx, captionY.Value);

            // 提升到所有置顶窗口之上（HWND_TOPMOST）
            NativeMethods.SetWindowPos(
                hwnd,
                new IntPtr(-1),
                0, 0, 0, 0,
                NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE);

            if (NativeMethods.GetCursorPos(out var cursor))
            {
                IntPtr hit = NativeMethods.WindowFromPoint(cursor);
                if (hit != IntPtr.Zero && NativeMethods.GetAncestor(hit, NativeMethods.GA_ROOT) == hwnd)
                {
                    return true;
                }
            }

            Thread.Sleep(80); // 等待瞬时干扰消失后重试
        }
        return false;
    }

    private static int Finish(StringBuilder sb, int code)
    {
        // 结果文件是可靠通道，先写文件
        try
        {
            Directory.CreateDirectory(Config.ConfigDir);
            File.WriteAllText(Config.SelftestPath, sb.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        }
        catch
        {
        }

        // 控制台输出尽力而为（后台线程，绝不阻塞退出）
        ConsoleHelper.Write(sb.ToString());
        return code;
    }
}
