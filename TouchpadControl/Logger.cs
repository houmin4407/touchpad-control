using System.Text;

namespace TouchpadControl;

/// <summary>简单文件日志（仅 --debug 模式启用）。</summary>
internal static class Logger
{
    private static readonly UTF8Encoding Utf8Bom = new(encoderShouldEmitUTF8Identifier: true);

    public static bool Enabled { get; set; }

    private static readonly object Sync = new();

    public static void Log(string message)
    {
        if (!Enabled)
        {
            return;
        }

        try
        {
            lock (Sync)
            {
                Directory.CreateDirectory(Config.ConfigDir);
                File.AppendAllText(Config.LogPath, $"{DateTime.Now:HH:mm:ss.fff} {message}{Environment.NewLine}", Utf8Bom);
            }
        }
        catch
        {
            // 日志失败不影响主功能
        }
    }

    /// <summary>总是记录（即使未开启 --debug），用于崩溃排查。</summary>
    public static void LogAlways(string message)
    {
        try
        {
            lock (Sync)
            {
                Directory.CreateDirectory(Config.ConfigDir);
                File.AppendAllText(Config.LogPath, $"{DateTime.Now:HH:mm:ss.fff} {message}{Environment.NewLine}", Utf8Bom);
            }
        }
        catch
        {
        }
    }
}
