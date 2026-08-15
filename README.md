# TouchpadControl · 触摸板三指拖窗

<!-- ⚠️ 推送到 GitHub 后，请把下面徽章链接中的“houmin4407”替换为你的 GitHub 用户名（例如 houmin/touchpad-control），徽章即自动生效 -->
[![license](https://img.shields.io/github/license/houmin4407/touchpad-control.svg?style=flat-square)](LICENSE)
[![stars](https://img.shields.io/github/stars/houmin4407/touchpad-control.svg?style=flat-square)](https://github.com/houmin4407/touchpad-control/stargazers)
[![forks](https://img.shields.io/github/forks/houmin4407/touchpad-control.svg?style=flat-square)](https://github.com/houmin4407/touchpad-control/network/members)
[![release](https://img.shields.io/github/v/release/houmin4407/touchpad-control.svg?style=flat-square)](https://github.com/houmin4407/touchpad-control/releases)
[![issues](https://img.shields.io/github/issues/houmin4407/touchpad-control.svg?style=flat-square)](https://github.com/houmin4407/touchpad-control/issues)
[![language](https://img.shields.io/badge/language-C%23-239120.svg?style=flat-square)](https://github.com/houmin4407/touchpad-control)
[![platform](https://img.shields.io/badge/platform-Windows-0078D6.svg?style=flat-square)]()

> 一个 Windows 托盘常驻程序：**三指按住触摸板拖动**——光标在窗口**标题栏**时移动窗口（类似 macOS 三指拖拽），在窗口**内部**时模拟按住鼠标左键拖动（可选择文本、框选项目）；松手时支持 Aero Snap 风格的边缘吸附。

---

## 功能特性

- 🖐️ **三指拖窗**：光标在窗口标题栏时，三指拖动移动窗口（自动识别标题栏，含应用自定义拖拽区，如浏览器标签栏）
- 📌 **标题栏拉回**：拖动到屏幕边缘时，标题栏超出屏幕会自动拉回屏内，保证可继续拖动窗口
- 📝 **三指框选**：光标在窗口内部时，三指拖动等价于按住鼠标左键拖动 —— 文本选择、文件框选、拖拽元素等全部生效
- 🎯 **光标跟随**：拖动时鼠标光标与窗口同步移动（类似拖动标题栏的自然手感，可关闭）
- ⚡ **拖动速度可调**：托盘菜单一键切换 4×–14× 拖动速度
- 🧲 **边缘吸附**：以光标位置判定，拖到屏幕边缘松手自动吸附 —— 上缘最大化、左右半屏、四角四分之一屏
- 🪟 **最大化窗口**：直接拖动会自动还原后再跟随（与拖动标题栏行为一致）
- 📦 **托盘常驻**：通知区图标，支持启用/禁用、开机自启、诊断信息
- 🔍 **诊断模式**：检测触摸板设备、输出 HID 报告结构，便于排查
- ✅ **自检模式**：创建真实窗口并注入模拟手势，验证核心链路

## 系统要求

- Windows 10 / Windows 11
- **Precision Touchpad (PTP) 精密触控板**（2016 年后的主流笔记本基本都支持；可在 *设置 → 蓝牙和其他设备 → 触摸板* 中确认）
- 运行 `TouchpadControl.exe --info` 可检测本机触摸板是否支持

## 构建

项目已配置为使用用户目录下的 .NET 8 SDK（无需管理员权限）。

```powershell
# 方式一：使用仓库脚本（自动定位 SDK）
.\build.ps1                 # 构建（输出到 TouchpadControl\bin\Release\net8.0-windows\）
.\build.ps1 -Publish        # 发布单文件便携版（win-x64 自包含，无需安装 .NET）

# 方式二：手动
$env:LOCALAPPDATA\Microsoft\dotnet\dotnet.exe build .\TouchpadControl\TouchpadControl.csproj -c Release
```

> 若本机尚未安装 .NET SDK：`irm https://dot.net/v1/dotnet-install.ps1 | iex` 后执行
> `dotnet-install.ps1 -Channel 8.0`（安装到用户目录，无需管理员）。

> 程序图标：`TouchpadControl\TouchpadControl.ico`（蓝色触摸板 + 三指）由
> `TouchpadControl\make-icon.ps1` 脚本生成，同时用作可执行文件图标与托盘图标；
> 如需调整样式可修改脚本后重新运行。

## 使用方法

1. 运行 `TouchpadControl.exe`（可右键图标 → 开机自启 设为常驻）
2. **光标在窗口标题栏，三指按住拖动 → 移动窗口**；三指抬起停止
3. **光标在窗口内部，三指按住拖动 → 相当于按住鼠标左键拖动**（选中文本、框选文件等）
4. 右键托盘图标：
   - **三指拖窗: 已启用/禁用** —— 总开关（双击图标也可切换）
   - **边缘吸附** —— 松手时是否执行边缘吸附
   - **光标跟随窗口** —— 拖动时光标是否与窗口同步移动
   - **拖动速度** —— 4×/6×/8×/10×/12×/14× 六档速度预设
   - **开机自启** —— 写入当前用户注册表 Run 键
   - **诊断信息** —— 显示设备检测结果（同 `--info`）

### 命令行参数

| 参数 | 说明 |
| --- | --- |
| （无） | 托盘常驻运行 |
| `--info` | 输出设备诊断（终端可见，同时保存到 `%LOCALAPPDATA%\TouchpadControl\info.txt`） |
| `--selftest` | 创建测试窗口 + 模拟三指手势自检，退出码 0 = 通过（结果在 `selftest.txt`） |
| `--debug` | 输出详细日志到 `%LOCALAPPDATA%\TouchpadControl\debug.log` |

### 配置（config.json）

位于 `%LOCALAPPDATA%\TouchpadControl\config.json`（程序启动及设置变更时自动保存，也可手动编辑）：

```json
{
  "Enabled": true,          // 三指拖窗总开关
  "SnapEnabled": true,      // 边缘吸附
  "CursorFollows": true,    // 拖动时光标跟随窗口同步移动
  "StartThresholdMm": 1.0,  // 手指移动多少毫米后开始拖动（防误触死区）
  "Sensitivity": 4.0        // 拖动速度倍率（托盘菜单可调 4×–14×）
}
```

> 若拖动速度与手指位移感觉不一致（个别触摸板 OEM 报告不规范），调高/调低
> `Sensitivity`（或使用托盘菜单“拖动速度”预设）即可。

## 工作原理

1. **HID 原始输入**：程序以 `RIDEV_INPUTSINK` 注册 Precision Touchpad
   （UsagePage `0x000D` / Usage `0x0005`）的原始输入，即使不在前台也能收到 WM_INPUT。
2. **HID 报告解析**：用 `HidP_GetValueCaps` + `HidP_GetUsageValue` 提取每个触点的
   Contact ID（`0x0D/0x51`）、X/Y（`0x01/0x30`、`0x01/0x31`）与接触数（`0x0D/0x54`）。
3. **手势引擎**：连续 2 帧 ≥3 触点进入预备状态；累计手指位移超过阈值（默认 1mm）后开始拖拽；
   按光标位置分流——**标题栏**（WM_NCHITTEST 返回 HTCAPTION，含应用自定义拖拽区）→ 移动窗口；
   **窗口客户区** → 模拟按住左键拖动（SendInput 注入左键按下/抬起，光标随手指移动）；
   拖拽中按触点质心位移增量移动；触点 <3 结束拖拽（**0 触点立即结束**，另设看门狗：
   设备停止上报超过 400ms 自动结束，防止拖拽状态卡死）。
4. **坐标换算**：按 PTP 规范（1 逻辑单位 = 0.01mm）结合光标所在显示器 DPI
   把手指位移换算成屏幕像素，`Sensitivity` 作为拖动速度倍率（默认 4×，托盘菜单可调）。
5. **光标跟随**：每次移动窗口后调用 `SetCursorPos` 把光标同步移动相同位移
   （三指拖动时 PTP 不产生指针移动，需手动同步）；**窗口位移 = 光标实际可移动量，
   光标到达屏幕边缘后窗口随之停止**（与原生拖动标题栏一致）；吸附完成后光标移到吸附窗口中心。
6. **标题栏拉回**：移动窗口时把窗口位置钳制在虚拟屏幕内——标题栏（窗口顶部区域）
   至少保留 40px 可见，窗口被拖到边缘时标题栏不会完全移出屏幕，可继续拖动。
7. **边缘吸附**：松手时以**光标位置**与工作区边缘的距离（≤20px）判定，
   执行最大化 / 半屏 / 四分之一屏吸附（吸附目标为光标所在显示器的工作区）。

### 项目结构

```
TouchpadControl/
├── NativeMethods.cs        # Win32 / hid.dll P/Invoke
├── RawInputListener.cs     # 原始输入注册与 WM_INPUT 处理
├── HidTouchpadSource.cs    # PTP HID 报告 → 触点列表
├── GestureEngine.cs        # 三指手势状态机（标题栏移窗 / 客户区左键拖拽分流）
├── LeftDragSimulator.cs    # 客户区三指拖动 = 模拟按住左键拖动
├── WindowDragger.cs        # 窗口查找 / 标题栏判定 / 移动 / 边缘吸附 / 标题栏拉回
├── TrayContext.cs          # 托盘 UI 与生命周期
├── TouchpadDiagnostics.cs  # 设备诊断
├── Selftest.cs             # --selftest 自检
└── ...
```

## 故障排查

- **托盘提示“未检测到 PTP 触摸板”**：运行 `--info` 查看设备列表。若没有
  `usagePage=0x000D usage=0x0005` 的设备，说明不是精密触控板，需更新驱动或更换设备。
- **三指手势与系统手势冲突**：Windows 默认把三指手势映射为“切换应用/搜索”等操作。
  建议在 *设置 → 蓝牙和其他设备 → 触摸板 → 三指手势* 中把各方向设为 **“无”**，
  避免拖动窗口时误触系统手势。
- **边缘吸附不触发**：确认托盘菜单“边缘吸附”已勾选；松手时光标需贴近屏幕边缘
  （20px 内）。可用 `--debug` 启动后查看日志中的“结束拖拽/边缘吸附”记录定位问题。
- **无法拖动管理员窗口**：普通权限进程无法移动提权窗口，请以管理员身份运行本程序。
- **想观察实时手势数据**：`--debug` 启动，触摸触摸板，查看 `debug.log`
  （出现“首次收到触摸报告”即表示 HID 解析链路正常）。

## 贡献指南

欢迎贡献！参与方式：

1. **报告问题**：在 [Issues](https://github.com/houmin4407/touchpad-control/issues) 提交，请附上
   `TouchpadControl.exe --info` 与 `--debug` 日志，便于定位。
2. **提交代码**：Fork 本仓库 → 创建特性分支 → 提交变更 → 发起 Pull Request。
3. **代码规范**：C# / .NET 8，WinForms；提交前请运行 `--selftest` 自检保证核心链路通过。

## 开源协议

本项目采用 [MIT 协议](LICENSE)。你可以自由使用、修改、分发，包括商用，只需保留版权声明。

---

## 致谢与参考

- [Windows Precision Touchpad 规范（PTP HID 用法定义）](https://learn.microsoft.com/en-us/windows-hardware/design/component-guidelines/windows-precision-touchpad-required-hid-top-level-collections)
- [HidP_GetUsageValue (hidpi.h)](https://learn.microsoft.com/en-us/windows-hardware/drivers/ddi/hidpi/nf-hidpi-hidp_getusagevalue)
- HID 解析思路参考开源项目 [emoacht/RawInput.Touchpad](https://github.com/emoacht/RawInput.Touchpad)
