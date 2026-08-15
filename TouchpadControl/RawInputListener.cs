using System.Runtime.InteropServices;

namespace TouchpadControl;

/// <summary>
/// 注册 PTP 触摸板原始输入（UsagePage 0x0D / Usage 0x05），处理 WM_INPUT 消息，
/// 把 HID 报告解析结果通过 <see cref="TouchReport"/> 事件发布。
/// </summary>
internal sealed class RawInputListener : IDisposable
{
    public const int WM_INPUT = 0x00FF;
    public const int WM_INPUT_DEVICE_CHANGE = 0x00FE;

    private const ushort TouchpadUsagePage = 0x000D;
    private const ushort TouchpadUsage = 0x0005;

    private readonly IntPtr _window;
    private bool _disposed;
    private bool _loggedFirstReport;

    /// <summary>解析后的触摸报告（每次 WM_INPUT 触发一次）。</summary>
    public event Action<TouchpadReport>? TouchReport;

    /// <summary>诊断日志。</summary>
    public event Action<string>? Log;

    public RawInputListener(IntPtr windowHandle)
    {
        _window = windowHandle;
    }

    /// <summary>
    /// 注册 PTP 触摸板原始输入。注册后即使程序不在前台（托盘常驻）也能收到 WM_INPUT。
    /// </summary>
    public bool Register()
    {
        var device = new NativeMethods.RAWINPUTDEVICE
        {
            usUsagePage = TouchpadUsagePage,
            usUsage = TouchpadUsage,
            dwFlags = NativeMethods.RIDEV_INPUTSINK | NativeMethods.RIDEV_DEVNOTIFY,
            hwndTarget = _window,
        };

        bool ok = NativeMethods.RegisterRawInputDevices(new[] { device }, 1, (uint)Marshal.SizeOf<NativeMethods.RAWINPUTDEVICE>());
        if (ok)
        {
            Log?.Invoke("已注册触摸板原始输入 (PTP 0x000D/0x0005)");
        }
        else
        {
            Log?.Invoke($"注册触摸板原始输入失败，Win32 错误: {Marshal.GetLastWin32Error()}");
        }
        return ok;
    }

    /// <summary>处理 WM_INPUT_DEVICE_CHANGE（设备插拔）。</summary>
    public void OnDeviceChange(IntPtr wParam)
    {
        int code = unchecked((int)(long)wParam);
        Log?.Invoke(code == NativeMethods.GIDC_REMOVAL ? "触摸板设备移除" : code == NativeMethods.GIDC_ARRIVAL ? "触摸板设备接入" : $"设备变化 ({code})");
    }

    /// <summary>处理 WM_INPUT，提取 HID 报告并解析。</summary>
    public void HandleWmInput(IntPtr lParam)
    {
        if (_disposed)
        {
            return;
        }

        uint headerSize = (uint)Marshal.SizeOf<NativeMethods.RAWINPUTHEADER>();
        uint size = 0;

        // 第一次调用获取缓冲区大小
        if (NativeMethods.GetRawInputData(lParam, NativeMethods.RID_INPUT, IntPtr.Zero, ref size, headerSize) != 0)
        {
            return;
        }
        if (size <= headerSize)
        {
            return;
        }

        IntPtr ptr = Marshal.AllocHGlobal((int)size);
        try
        {
            if (NativeMethods.GetRawInputData(lParam, NativeMethods.RID_INPUT, ptr, ref size, headerSize) == unchecked((uint)-1))
            {
                return;
            }

            var buffer = new byte[size];
            Marshal.Copy(ptr, buffer, 0, buffer.Length);

            // RAWINPUT.header.dwType
            uint type = BitConverter.ToUInt32(buffer, 0);
            if (type != NativeMethods.RIM_TYPEHID)
            {
                return;
            }

            // RAWINPUT.header.hDevice
            IntPtr hDevice = Marshal.ReadIntPtr(ptr, 8);

            // RAWHID: dwSizeHid, dwCount, bRawData[]
            uint dwSizeHid = BitConverter.ToUInt32(buffer, (int)headerSize);
            uint dwCount = BitConverter.ToUInt32(buffer, (int)headerSize + 4);
            int dataLen = checked((int)(dwSizeHid * dwCount));
            if (dataLen <= 0 || dataLen > 512)
            {
                return; // 非触摸板或异常数据
            }

            int offset = (int)headerSize + 8;
            if (offset + dataLen > buffer.Length)
            {
                return;
            }

            var report = new byte[dataLen];
            Buffer.BlockCopy(buffer, offset, report, 0, dataLen);

            // 获取该设备的 preparsed data（每次查询，使用后释放，确保生命周期安全）
            IntPtr preparsed = IntPtr.Zero;
            try
            {
                uint preparsedSize = 0;
                if (NativeMethods.GetRawInputDeviceInfo(hDevice, NativeMethods.RIDI_PREPARSEDDATA, IntPtr.Zero, ref preparsedSize) != 0 || preparsedSize == 0)
                {
                    return;
                }

                preparsed = Marshal.AllocHGlobal((int)preparsedSize);
                if (NativeMethods.GetRawInputDeviceInfo(hDevice, NativeMethods.RIDI_PREPARSEDDATA, preparsed, ref preparsedSize) == unchecked((uint)-1))
                {
                    return;
                }

                var parsed = HidTouchpadSource.Parse(report, preparsed);
                if (parsed == null)
                {
                    return;
                }

                if (!_loggedFirstReport)
                {
                    _loggedFirstReport = true;
                    Log?.Invoke($"首次收到触摸报告: 接触点={parsed.ContactCount} 毫米/单位={parsed.MmPerUnit:0.####}");
                }

                TouchReport?.Invoke(parsed);
            }
            finally
            {
                if (preparsed != IntPtr.Zero)
                {
                    Marshal.FreeHGlobal(preparsed);
                }
            }
        }
        finally
        {
            Marshal.FreeHGlobal(ptr);
        }
    }

    public void Dispose()
    {
        _disposed = true;
    }
}
