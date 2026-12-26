<#
.SYNOPSIS
    发布 XTools 宿主：Release、win-x64、自包含。
    Publish the XTools host: Release, win-x64, self-contained.

.PARAMETER Output
    输出目录，默认 artifacts/host。
    Output directory; defaults to artifacts/host.

.PARAMETER Configuration
    构建配置，默认 Release。
    Build configuration; defaults to Release.

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File tools/publish-host.ps1
#>
[CmdletBinding()]
param(
    [string]$Output = '',
    [string]$Configuration = 'Release'
)

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
if ([string]::IsNullOrWhiteSpace($Output)) {
    $Output = Join-Path $repoRoot 'artifacts/host'
}

$project = Join-Path $repoRoot 'src/XTools/XTools.csproj'
if (-not (Test-Path $project)) {
    throw "找不到宿主工程：$project"
}

# dotnet publish 是增量复制，不会删除上一次发布留下的文件；切换 UI 技术栈后
# 旧运行时 DLL 会残留在目录里并可能干扰启动，因此每次发布前清空输出目录。
# dotnet publish copies incrementally and leaves files from earlier publishes in place;
# after a UI stack switch, stale runtime DLLs can remain and break startup. Clear the output first.
if (Test-Path $Output) {
    Write-Host "==> 清空旧发布目录 $Output" -ForegroundColor Yellow
    Get-ChildItem -Path $Output -Force | Remove-Item -Recurse -Force
}
New-Item -ItemType Directory -Force -Path $Output | Out-Null

Write-Host "==> 发布 XTools 到 $Output" -ForegroundColor Cyan
& dotnet publish $project `
    -c $Configuration `
    -r win-x64 `
    --self-contained true `
    -p:PublishTrimmed=false `
    -p:PublishSingleFile=false `
    -o $Output `
    --nologo `
    -v minimal

if ($LASTEXITCODE -ne 0) {
    throw '宿主发布失败。'
}

# 符号文件占发布体积近一半（Skia/HarfBuzz 的 pdb 约 100 MB），运行不需要。
# 需要调试时保留 artifacts/host 同级的单独符号目录即可。
# Symbol files make up nearly half the publish size (Skia/HarfBuzz PDBs alone are about 100 MB) and are not needed at runtime.
# For debugging, keep them in a separate symbols directory next to artifacts/host instead.
$symbols = Get-ChildItem -Path $Output -Recurse -Filter *.pdb
if ($symbols.Count -gt 0) {
    Write-Host "==> 移除 $($symbols.Count) 个符号文件（约 $([math]::Round((($symbols | Measure-Object Length -Sum).Sum / 1MB), 1)) MB）" -ForegroundColor Yellow
    $symbols | Remove-Item -Force
}

$exe = Join-Path $Output 'XTools.exe'
if (-not (Test-Path $exe)) {
    throw "发布完成但找不到 XTools.exe：$Output"
}

$nativePinyin = Join-Path $Output 'xtools_pinyin_native.dll'
if (-not (Test-Path $nativePinyin)) {
    throw "发布完成但缺少拼音原生库：$nativePinyin"
}

$size = [math]::Round(((Get-ChildItem $Output -Recurse -File | Measure-Object -Property Length -Sum).Sum / 1MB), 1)
Write-Host "    已生成 $exe（约 $size MB）" -ForegroundColor Green
Write-Host '完成。双击 XTools.exe 后应用会在托盘运行，按 Alt+Space 呼出。'
