using System.Runtime.InteropServices;

namespace TouchpadControl;

/// <summary>
/// 模拟按住鼠标左键拖动（用于光标位于窗口客户区时的三指拖动）：
///   Begin  → 注入左键按下
///   MoveBy → 移动光标（钳制到虚拟屏幕，贴边后停止，与原生拖拽一致）
///   End    → 注入左键抬起
/// 这样系统会像真实的左键拖拽一样处理：文本选择、文件框选、可拖拽元素等全部生效。
/// </summary>
internal sealed class LeftDragSimulator
{
    private bool _active;

    public bool IsActive => _active;

    /// <summary>在当前位置注入左键按下。返回是否注入成功。</summary>
    public bool Begin()
    {
        if (_active)
        {
            return false;
        }
        _active = true;
        return SendMouse(NativeMethods.MOUSEEVENTF_LEFTDOWN);
    }

    /// <summary>按增量移动光标（钳制到虚拟屏幕边界）。返回 false 表示状态异常。</summary>
    public bool MoveBy(int dx, int dy)
    {
        if (!_active || (dx == 0 && dy == 0))
        {
            return true;
        }

        if (!NativeMethods.GetCursorPos(out var cursor))
        {
            return true;
        }

        NativeMethods.GetVirtualScreenBounds(out int vsLeft, out int vsTop, out int vsRight, out int vsBottom);
        int targetX = Math.Clamp(cursor.X + dx, vsLeft, vsRight - 1);
        int targetY = Math.Clamp(cursor.Y + dy, vsTop, vsBottom - 1);
        NativeMethods.SetCursorPos(targetX, targetY);
        return true;
    }

    /// <summary>注入左键抬起，结束拖拽。返回是否注入成功。</summary>
    public bool End()
    {
        if (!_active)
        {
            return false;
        }
        _active = false;
        return SendMouse(NativeMethods.MOUSEEVENTF_LEFTUP);
    }

    private static bool SendMouse(uint flags)
    {
        var inputs = new[]
        {
            new NativeMethods.INPUT
            {
                type = NativeMethods.INPUT_MOUSE,
                u = new NativeMethods.INPUTUNION
                {
                    mi = new NativeMethods.MOUSEINPUT
                    {
                        dx = 0, // 相对当前光标位置
                        dy = 0,
                        mouseData = 0,
                        dwFlags = flags,
                        time = 0,
                        dwExtraInfo = IntPtr.Zero,
                    },
                },
            },
        };
        return NativeMethods.SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<NativeMethods.INPUT>()) != 0;
    }
}
