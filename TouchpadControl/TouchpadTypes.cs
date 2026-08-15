namespace TouchpadControl;

/// <summary>一个触摸接触点（HID 逻辑坐标，PTP 下 1 单位 = 0.01mm）。</summary>
public readonly struct TouchContact
{
    public int Id { get; }
    public double X { get; }
    public double Y { get; }

    public TouchContact(int id, double x, double y)
    {
        Id = id;
        X = x;
        Y = y;
    }

    public override string ToString() => $"#{Id}({X:0.#},{Y:0.#})";
}

/// <summary>一次触摸板 HID 报告的解析结果。</summary>
public sealed class TouchpadReport
{
    /// <summary>设备上报的接触点数量。</summary>
    public int ContactCount { get; }

    /// <summary>解析出的接触点列表。</summary>
    public IReadOnlyList<TouchContact> Contacts { get; }

    /// <summary>毫米 / 逻辑单位（用于把手指位移换算成屏幕像素）。</summary>
    public double MmPerUnit { get; }

    public TouchpadReport(int contactCount, IReadOnlyList<TouchContact> contacts, double mmPerUnit)
    {
        ContactCount = contactCount;
        Contacts = contacts;
        MmPerUnit = mmPerUnit;
    }
}
