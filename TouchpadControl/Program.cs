namespace TouchpadControl;

/// <summary>
/// 触摸板控制程序入口。
/// 用法:
///   TouchpadControl.exe            托盘常驻，启用三指拖窗
///   TouchpadControl.exe --info     输出设备诊断信息后退出
///   TouchpadControl.exe --selftest 创建测试窗口并模拟三指手势自检后退出
///   TouchpadControl.exe --debug    同时把诊断日志写入 %LOCALAPPDATA%\TouchpadControl\debug.log
/// </summary>
internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        Logger.Enabled = args.Contains("--debug", StringComparer.OrdinalIgnoreCase);
        Logger.LogAlways($"进程启动, 参数=[{string.Join(" | ", args)}]");

        if (args.Contains("--info", StringComparer.OrdinalIgnoreCase))
        {
            InfoMode.Run();
            return 0;
        }

        if (args.Contains("--selftest", StringComparer.OrdinalIgnoreCase))
        {
            return Selftest.Run();
        }

        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);

        Logger.LogAlways("==== 触摸板控制启动 ====");
        Logger.Log($"命令行参数: {string.Join(' ', args)}");

        try
        {
            var config = Config.Load();
            config.Save(); // 启动时写入配置，便于用户查看/编辑 config.json
            Logger.Log($"配置: 启用={config.Enabled} 吸附={config.SnapEnabled} 光标跟随={config.CursorFollows} 阈值={config.StartThresholdMm}mm 灵敏度={config.Sensitivity}");
            Application.Run(new TrayContext(config));
            return 0;
        }
        catch (Exception ex)
        {
            Logger.LogAlways($"程序异常退出: {ex}");
            MessageBox.Show($"程序发生错误：{ex.Message}\n\n详情见日志：{Config.LogPath}", "触摸板控制", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 1;
        }
    }
}
