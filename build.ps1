# 构建脚本：编译 TouchpadControl（使用用户目录下的 .NET 8 SDK）
# 用法：
#   .\build.ps1            # 仅构建
#   .\build.ps1 -Publish   # 构建并发布单文件可执行程序 (win-x64 self-contained)
param(
    [switch]$Publish
)

$ErrorActionPreference = 'Stop'

# 定位 dotnet：优先使用用户目录安装的 SDK，其次使用 PATH 中的 dotnet
$dotnet = Join-Path $env:LOCALAPPDATA "Microsoft\dotnet\dotnet.exe"
if (-not (Test-Path $dotnet)) {
    $dotnet = (Get-Command dotnet -ErrorAction SilentlyContinue).Source
}
if (-not $dotnet) {
    Write-Host "未找到 dotnet SDK。请先运行: irm https://dot.net/v1/dotnet-install.ps1 | iex; dotnet-install.ps1 -Channel 8.0"
    exit 1
}

Write-Host "使用 dotnet: $dotnet"
& $dotnet --list-sdks

$proj = Join-Path $PSScriptRoot "TouchpadControl\TouchpadControl.csproj"

if ($Publish) {
    & $dotnet publish $proj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true
    $out = Join-Path $PSScriptRoot "TouchpadControl\bin\Release\net8.0-windows\win-x64\publish"
    Write-Host ""
    Write-Host "发布完成: $out\TouchpadControl.exe"
} else {
    & $dotnet build $proj -c Release
    $out = Join-Path $PSScriptRoot "TouchpadControl\bin\Release\net8.0-windows"
    Write-Host ""
    Write-Host "构建完成: $out\TouchpadControl.exe"
}
