<#
.SYNOPSIS
    将已发布的 XTools 安装到当前用户的 Programs 目录并启动。
    Install the published XTools build under the current user's Programs directory and launch it.

.DESCRIPTION
    Windows 安全策略可能限制位于工作区/桌面目录下的未签名宿主写入
    %LocalAppData%\XTools，导致扩展安装报 Access denied。安装到
    %LocalAppData%\Programs\XTools 后再运行，可以避开该限制。

.PARAMETER Source
    已发布的宿主目录，默认 artifacts/host。
    Published host directory; defaults to artifacts/host.

.PARAMETER Target
    安装目录，默认 %LocalAppData%\Programs\XTools。
    Install directory; defaults to %LocalAppData%\Programs\XTools.

.PARAMETER NoLaunch
    只复制，不启动。
    Copy only; do not launch.

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File tools/install-host.ps1
#>
[CmdletBinding()]
param(
    [string]$Source = '',
    [string]$Target = '',
    [switch]$NoLaunch
)

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
if ([string]::IsNullOrWhiteSpace($Source)) {
    $Source = Join-Path $repoRoot 'artifacts/host'
}
if ([string]::IsNullOrWhiteSpace($Target)) {
    $Target = Join-Path $env:LOCALAPPDATA 'Programs/XTools'
}

$sourceExe = Join-Path $Source 'XTools.exe'
if (-not (Test-Path $sourceExe)) {
    throw "找不到已发布的 XTools：$sourceExe。请先运行 tools/publish-host.ps1。"
}

# Never mirror over a Velopack installation, including its current directory.
if ((Test-Path -LiteralPath (Join-Path $Target 'Update.exe')) -or
    (Test-Path -LiteralPath (Join-Path $Target 'current/sq.version')) -or
    (Test-Path -LiteralPath (Join-Path $Target 'sq.version'))) {
    throw 'This directory is managed by Setup. Update XTools from Settings > About or run Setup.exe.'
}

$running = Get-Process XTools -ErrorAction SilentlyContinue |
    Where-Object { $_.Path -and $_.Path.StartsWith($Target, [StringComparison]::OrdinalIgnoreCase) }
if ($running) {
    throw "XTools 正在从 $Target 运行，请先退出后再安装。"
}

New-Item -ItemType Directory -Force -Path $Target | Out-Null
Write-Host "==> 安装 XTools 到 $Target" -ForegroundColor Cyan
& robocopy $Source $Target /MIR /NFL /NDL /NJH /NJS /NP | Out-Null
if ($LASTEXITCODE -ge 8) {
    throw "复制 XTools 失败，robocopy 退出码：$LASTEXITCODE"
}

$targetExe = Join-Path $Target 'XTools.exe'
Write-Host "已安装：$targetExe" -ForegroundColor Green

if (-not $NoLaunch) {
    Start-Process -FilePath $targetExe -WorkingDirectory $Target
}