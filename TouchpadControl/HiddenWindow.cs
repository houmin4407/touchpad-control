namespace TouchpadControl;

/// <summary>
/// 不可见的消息窗口：承载 WM_INPUT 消息，驱动手势引擎。
/// </summary>
internal sealed class HiddenWindow : Form
{
    public event Action<IntPtr>? InputArrived;
    public event Action<IntPtr>? DeviceChanged;

    public HiddenWindow()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        Opacity = 0;
        Size = new Size(1, 1);
        StartPosition = FormStartPosition.Manual;
        Location = new Point(-32000, -32000);
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == RawInputListener.WM_INPUT)
        {
            InputArrived?.Invoke(m.LParam);
        }
        else if (m.Msg == RawInputListener.WM_INPUT_DEVICE_CHANGE)
        {
            DeviceChanged?.Invoke(m.WParam);
        }

        base.WndProc(ref m);
    }
}
