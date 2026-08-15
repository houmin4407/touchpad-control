using System.Drawing.Drawing2D;

namespace TouchpadControl;

/// <summary>
/// 托盘图标：优先从嵌入资源加载 TouchpadControl.ico（多尺寸，取 16x16 清晰渲染），
/// 资源缺失时退回程序化绘制的三圆点图标。
/// </summary>
internal static class IconFactory
{
    public static Icon Create()
    {
        try
        {
            using var stream = typeof(IconFactory).Assembly.GetManifestResourceStream("TouchpadControl.TouchpadControl.ico");
            if (stream != null)
            {
                // 取系统小图标尺寸（通常 16x16）的条目，保证托盘清晰
                return new Icon(stream, SystemInformation.SmallIconSize);
            }
        }
        catch
        {
            // 退回程序化图标
        }
        return DrawFallback();
    }

    private static Icon DrawFallback()
    {
        using var bitmap = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.Clear(Color.Transparent);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using var brush = new SolidBrush(Color.FromArgb(0, 114, 198));
            g.FillEllipse(brush, 4, 13, 7, 7);
            g.FillEllipse(brush, 13, 13, 7, 7);
            g.FillEllipse(brush, 22, 13, 7, 7);
        }
        return Icon.FromHandle(bitmap.GetHicon());
    }
}
