using System.Text;

namespace TouchpadControl;

/// <summary>--info 模式：输出设备诊断报告（尝试附加父控制台，同时保存到文件）。</summary>
internal static class InfoMode
{
    public static void Run()
    {
        string report = TouchpadDiagnostics.BuildReport();

        // 附加到父进程控制台输出（从终端启动时可见）
        ConsoleHelper.Write(report);

        // 同时保存到文件（托盘菜单“诊断信息”也使用该文件）
        try
        {
            Directory.CreateDirectory(Config.ConfigDir);
            File.WriteAllText(Config.InfoPath, report, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        }
        catch
        {
        }
    }
}
