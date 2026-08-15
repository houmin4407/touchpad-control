using System.Runtime.InteropServices;
using System.Text;

namespace TouchpadControl;

/// <summary>设备诊断：枚举原始输入设备并检查 PTP 触摸板。</summary>
internal static class TouchpadDiagnostics
{
    public static string BuildReport()
    {
        var sb = new StringBuilder();
        sb.AppendLine("=== 触摸板控制 · 设备诊断 ===");
        sb.AppendLine($"系统版本: {Environment.OSVersion.VersionString}");
        sb.AppendLine();

        uint count = 0;
        uint cb = (uint)Marshal.SizeOf<NativeMethods.RAWINPUTDEVICELIST>();
        NativeMethods.GetRawInputDeviceList(null, ref count, cb);
        if (count == 0)
        {
            sb.AppendLine("未找到任何原始输入设备。");
            return sb.ToString();
        }

        var devices = new NativeMethods.RAWINPUTDEVICELIST[count];
        NativeMethods.GetRawInputDeviceList(devices, ref count, cb);
        sb.AppendLine($"原始输入设备数量: {count}");
        sb.AppendLine();

        bool foundTouchpad = false;
        for (int i = 0; i < count; i++)
        {
            var device = devices[i];
            string name = GetDeviceName(device.hDevice);

            ushort page = 0, usage = 0;
            uint vid = 0, pid = 0;
            var info = new NativeMethods.RID_DEVICE_INFO { cbSize = (uint)Marshal.SizeOf<NativeMethods.RID_DEVICE_INFO>() };
            uint size = info.cbSize;
            if (NativeMethods.GetRawInputDeviceInfo(device.hDevice, NativeMethods.RIDI_DEVICEINFO, ref info, ref size) != unchecked((uint)-1))
            {
                page = info.u.hid.usUsagePage;
                usage = info.u.hid.usUsage;
                vid = info.u.hid.dwVendorId;
                pid = info.u.hid.dwProductId;
            }

            string typeName = device.dwType switch
            {
                NativeMethods.RIM_TYPEMOUSE => "鼠标",
                NativeMethods.RIM_TYPEKEYBOARD => "键盘",
                NativeMethods.RIM_TYPEHID => "HID",
                _ => $"类型{device.dwType}",
            };

            bool isTouchpad = device.dwType == NativeMethods.RIM_TYPEHID && page == 0x000D && usage == 0x0005;
            bool isTouchscreen = device.dwType == NativeMethods.RIM_TYPEHID && page == 0x000D && usage == 0x0004;
            if (isTouchpad)
            {
                foundTouchpad = true;
            }

            sb.Append($"  [{typeName}] usagePage=0x{page:X4} usage=0x{usage:X4} VID=0x{vid:X4} PID=0x{pid:X4}");
            if (isTouchpad)
            {
                sb.Append("  <= Precision Touchpad (PTP) 触摸板");
                AppendHidCaps(sb, device.hDevice);
            }
            else if (isTouchscreen)
            {
                sb.Append("  <= 触摸屏");
            }
            sb.AppendLine($"  设备: {name}");
        }

        sb.AppendLine();
        if (foundTouchpad)
        {
            sb.AppendLine("✓ 检测到 PTP 触摸板，三指拖窗功能可用。");
        }
        else
        {
            sb.AppendLine("✗ 未检测到 PTP 触摸板。三指拖窗无法工作，请确认：");
            sb.AppendLine("  1. 设备是否为精密触控板（设置 → 蓝牙和其他设备 → 触摸板 → 该设备是否为“精密触摸板”）");
            sb.AppendLine("  2. 是否安装了最新触摸板驱动（推荐从厂商官网更新，或安装 Windows 更新）");
        }

        sb.AppendLine();
        sb.AppendLine("提示：如需观察实时手势，请用 --debug 启动后查看日志:");
        sb.AppendLine($"  {Config.LogPath}");
        return sb.ToString();
    }

    private static void AppendHidCaps(StringBuilder sb, IntPtr hDevice)
    {
        try
        {
            uint size = 0;
            if (NativeMethods.GetRawInputDeviceInfo(hDevice, NativeMethods.RIDI_PREPARSEDDATA, IntPtr.Zero, ref size) != 0 || size == 0)
            {
                return;
            }

            IntPtr preparsed = Marshal.AllocHGlobal((int)size);
            try
            {
                if (NativeMethods.GetRawInputDeviceInfo(hDevice, NativeMethods.RIDI_PREPARSEDDATA, preparsed, ref size) == unchecked((uint)-1))
                {
                    return;
                }

                if (NativeMethods.HidP_GetCaps(preparsed, out var caps) != NativeMethods.HIDP_STATUS_SUCCESS)
                {
                    return;
                }

                sb.AppendLine();
                sb.Append($"    报告长度={caps.InputReportByteLength}B 值caps={caps.NumberInputValueCaps} 链接集合={caps.NumberLinkCollectionNodes}");

                ushort n = caps.NumberInputValueCaps;
                if (n == 0)
                {
                    return;
                }
                var valueCaps = new NativeMethods.HIDP_VALUE_CAPS[n];
                if (NativeMethods.HidP_GetValueCaps(NativeMethods.HidP_Input, valueCaps, ref n, preparsed) != NativeMethods.HIDP_STATUS_SUCCESS)
                {
                    return;
                }

                // 仅展示与触点解析相关的关键用法
                foreach (var c in valueCaps.OrderBy(v => v.LinkCollection))
                {
                    bool isX = c.UsagePage == 0x01 && c.Usage == 0x30;
                    bool isY = c.UsagePage == 0x01 && c.Usage == 0x31;
                    bool isId = c.UsagePage == 0x0D && c.Usage == 0x51;
                    bool isCount = c.UsagePage == 0x0D && c.Usage == 0x54;
                    if (isX || isY || isId || isCount)
                    {
                        sb.AppendLine();
                        sb.Append($"    集合{c.LinkCollection} page=0x{c.UsagePage:X2} usage=0x{c.Usage:X2} " +
                                  $"{(isX ? "X" : isY ? "Y" : isId ? "接触ID" : "接触数")} " +
                                  $"逻辑[{c.LogicalMin},{c.LogicalMax}] 物理[{c.PhysicalMin},{c.PhysicalMax}]");
                    }
                }
            }
            finally
            {
                Marshal.FreeHGlobal(preparsed);
            }
        }
        catch
        {
            // 诊断信息尽力而为
        }
    }

    private static string GetDeviceName(IntPtr hDevice)
    {
        uint size = 0;
        if (NativeMethods.GetRawInputDeviceInfo(hDevice, NativeMethods.RIDI_DEVICENAME, (IntPtr)null, ref size) != 0 || size == 0)
        {
            return "(未知)";
        }

        var sb = new StringBuilder((int)size);
        NativeMethods.GetRawInputDeviceInfo(hDevice, NativeMethods.RIDI_DEVICENAME, sb, ref size);
        return sb.ToString();
    }
}
