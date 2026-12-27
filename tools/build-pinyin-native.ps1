param(
    [ValidateSet('debug','release')]
    [string]$Configuration = 'release'
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$project = Join-Path $root 'native/XTools.PinyinNative'
if (-not (Test-Path $project)) {
    throw "找不到拼音原生库工程：$project"
}

Write-Host "==> cargo build $Configuration" -ForegroundColor Cyan
$oldRustFlags = $env:RUSTFLAGS
Push-Location $project
try {
    # Keep the distributed DLL independent of the Visual C++ Redistributable.
    $env:RUSTFLAGS = "$oldRustFlags -C target-feature=+crt-static".Trim()
    $profile = if ($Configuration -eq 'debug') { 'dev' } else { 'release' }
    & cargo build --profile $profile --locked --target x86_64-pc-windows-msvc
    if ($LASTEXITCODE -ne 0) {
        throw '拼音原生库构建失败。'
    }

    $source = Join-Path $project "target/x86_64-pc-windows-msvc/$Configuration/xtools_pinyin_native.dll"
    if (-not (Test-Path $source)) {
        throw "构建完成但找不到 DLL：$source"
    }

    Copy-Item $source (Join-Path $project 'xtools_pinyin_native.dll') -Force
    $size = [math]::Round((Get-Item $source).Length / 1KB, 1)
    Write-Host "    已更新 native/XTools.PinyinNative/xtools_pinyin_native.dll（$size KB）" -ForegroundColor Green
    Write-Host '    普通 dotnet build 会从该目录复制到宿主与测试输出。'
}
finally {
    $env:RUSTFLAGS = $oldRustFlags
    Pop-Location
}
