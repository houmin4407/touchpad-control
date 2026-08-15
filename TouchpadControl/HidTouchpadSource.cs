using System.Runtime.InteropServices;

namespace TouchpadControl;

/// <summary>
/// 解析 Windows Precision Touchpad (PTP) 的 HID 输入报告，提取接触点。
///
/// 原理：触摸板以 HID 数字转换器（UsagePage 0x0D / Usage 0x05）设备上报原始报告。
/// 顶层集合中的 Usage 0x54 是 Contact Count；每个触点集合包含
/// Contact ID (0x0D/0x51)、X (0x01/0x30)、Y (0x01/0x31)。
/// 参考实现：https://github.com/emoacht/RawInput.Touchpad
/// </summary>
internal static class HidTouchpadSource
{
    private const ushort UsagePageDigitizer = 0x000D;
    private const ushort UsagePageGenericDesktop = 0x0001;
    private const ushort UsageContactCount = 0x54;
    private const ushort UsageContactId = 0x51;
    private const ushort UsageX = 0x30;
    private const ushort UsageY = 0x31;

    /// <summary>
    /// 解析一份触摸板 HID 报告。解析失败（如设备不兼容）返回 null。
    /// </summary>
    /// <param name="report">完整 HID 报告字节（含报告 ID，若有）。</param>
    /// <param name="preparsed">该设备的 preparsed data（由 GetRawInputDeviceInfo RIDI_PREPARSEDDATA 取得）。</param>
    public static TouchpadReport? Parse(byte[] report, IntPtr preparsed)
    {
        if (NativeMethods.HidP_GetCaps(preparsed, out var caps) != NativeMethods.HIDP_STATUS_SUCCESS)
        {
            return null;
        }

        ushort capCount = caps.NumberInputValueCaps;
        if (capCount == 0)
        {
            return null;
        }

        var valueCaps = new NativeMethods.HIDP_VALUE_CAPS[capCount];
        if (NativeMethods.HidP_GetValueCaps(NativeMethods.HidP_Input, valueCaps, ref capCount, preparsed) != NativeMethods.HIDP_STATUS_SUCCESS)
        {
            return null;
        }
        if (capCount != valueCaps.Length)
        {
            Array.Resize(ref valueCaps, capCount);
        }

        IntPtr reportPtr = Marshal.AllocHGlobal(report.Length);
        try
        {
            Marshal.Copy(report, 0, reportPtr, report.Length);

            uint contactCount = 0;
            bool contactCountFound = false;   // 设备是否上报了 Contact Count 用法（PTP 必须上报）
            // PTP 规范强制 X/Y 逻辑单位 = 0.01mm（Windows 的 PTP 驱动同样按此换算），
            // 直接用规范常量，不依赖设备上报的 PhysicalMin/Max（很多 OEM 设备该字段不规范）。
            double mmPerUnit = 0.01;
            var contacts = new List<TouchContact>(8);
            int? contactId = null;
            double? x = null;
            double? y = null;

            // 按集合分组遍历，使同一触点的 ID/X/Y 连续出现
            foreach (var cap in valueCaps.OrderBy(c => c.LinkCollection))
            {
                if (NativeMethods.HidP_GetUsageValue(
                        NativeMethods.HidP_Input,
                        cap.UsagePage,
                        cap.LinkCollection,
                        cap.Usage,
                        out uint value,
                        preparsed,
                        reportPtr,
                        (uint)report.Length) != NativeMethods.HIDP_STATUS_SUCCESS)
                {
                    continue;
                }

                if (cap.LinkCollection == 0)
                {
                    // 顶层集合：Contact Count
                    if (cap.UsagePage == UsagePageDigitizer && cap.Usage == UsageContactCount)
                    {
                        contactCount = value;
                        contactCountFound = true;
                    }
                    continue;
                }

                // 触点集合
                if (cap.UsagePage == UsagePageDigitizer && cap.Usage == UsageContactId)
                {
                    contactId = (int)value;
                }
                else if (cap.UsagePage == UsagePageGenericDesktop && cap.Usage == UsageX)
                {
                    x = value;
                }
                else if (cap.UsagePage == UsagePageGenericDesktop && cap.Usage == UsageY)
                {
                    y = value;
                }

                if (contactId.HasValue && x.HasValue && y.HasValue)
                {
                    contacts.Add(new TouchContact(contactId.Value, x.Value, y.Value));
                    contactId = null;
                    x = null;
                    y = null;
                    if (contactCount > 0 && contacts.Count >= contactCount)
                    {
                        break;
                    }
                }
            }

            // Contact Count 是设备上报的权威触点数量：
            //  - 为 0 表示所有手指已抬起 → 返回空报告（必须让手势引擎感知到，
            //    否则同时抬指时拖拽状态无法结束，边缘吸附也不会触发）
            //  - 大于 0 时若解析出的触点超出该数量，截断多余（部分设备会残留陈旧触点数据）
            if (contactCountFound && contactCount == 0)
            {
                contacts.Clear();
                return new TouchpadReport(0, contacts, mmPerUnit);
            }

            if (contacts.Count == 0)
            {
                return null;
            }

            if (contactCountFound && contacts.Count > contactCount)
            {
                contacts.RemoveRange((int)contactCount, contacts.Count - (int)contactCount);
            }

            int reportCount = contactCountFound ? (int)contactCount : contacts.Count;
            return new TouchpadReport(reportCount, contacts, mmPerUnit);
        }
        finally
        {
            Marshal.FreeHGlobal(reportPtr);
        }
    }
}
