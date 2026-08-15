using System.Text.Json;

namespace TouchpadControl;

/// <summary>
/// 用户配置，持久化到 %LOCALAPPDATA%\TouchpadControl\config.json。
/// </summary>
internal sealed class Config
{
    /// <summary>三指拖窗总开关。</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>松手时是否启用边缘吸附（Aero Snap 风格）。</summary>
    public bool SnapEnabled { get; set; } = true;

    /// <summary>拖动时鼠标光标是否跟随窗口同步移动（类似拖动标题栏的自然行为）。</summary>
    public bool CursorFollows { get; set; } = true;

    /// <summary>手指移动多少毫米后开始拖动（防误触死区）。</summary>
    public double StartThresholdMm { get; set; } = 1.0;

    /// <summary>拖动速度倍率（托盘菜单可调 4×–14×）。</summary>
    public double Sensitivity { get; set; } = 4.0;

    public static string ConfigDir =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TouchpadControl");

    public static string ConfigPath => Path.Combine(ConfigDir, "config.json");

    public static string LogPath => Path.Combine(ConfigDir, "debug.log");

    public static string InfoPath => Path.Combine(ConfigDir, "info.txt");

    public static string SelftestPath => Path.Combine(ConfigDir, "selftest.txt");

    public static Config Load()
    {
        try
        {
            if (File.Exists(ConfigPath))
            {
                return JsonSerializer.Deserialize<Config>(File.ReadAllText(ConfigPath)) ?? new Config();
            }
        }
        catch
        {
            // 配置损坏时使用默认值
        }
        return new Config();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(ConfigDir);
            File.WriteAllText(ConfigPath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch
        {
        }
    }
}
