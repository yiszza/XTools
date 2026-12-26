#Requires -Version 7.5
<#
.SYNOPSIS
    Add one immutable version to a local XTools store. This never commits or pushes.
.EXAMPLE
    ./tools/publish-plugin.ps1 -Plugin Timestamp -Changelog 'Support UTC'
.EXAMPLE
    ./tools/publish-plugin.ps1 -PackagePath ./output/quick-note -StoreRoot ../XTools.Store
#>
[CmdletBinding(DefaultParameterSetName = 'Build')]
param(
    [Parameter(Mandatory, ParameterSetName = 'Build')][string]$Plugin,
    [Parameter(ParameterSetName = 'Build')][string]$PluginRoot = (Join-Path $PSScriptRoot '../../XTools.Plugins'),
    [Parameter(ParameterSetName = 'Build')][string]$Configuration = 'Release',
    [Parameter(Mandatory, ParameterSetName = 'Package')][string]$PackagePath,
    [string]$StoreRoot = (Join-Path $PSScriptRoot '../../XTools.Store'),
    [string]$Changelog = ''
)

$ErrorActionPreference = 'Stop'
function Read-StoreJson([string]$Path) {
    Get-Content -LiteralPath $Path -Raw -Encoding utf8 | ConvertFrom-Json -AsHashtable -DateKind String
}
function Write-StoreJson([string]$Path, $Value) {
    [IO.File]::WriteAllText($Path, (ConvertTo-Json -InputObject $Value -Depth 50) + [Environment]::NewLine)
}
function Get-StoreDigest([string]$Path) {
    (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToLowerInvariant()
}

$root = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($StoreRoot)
$work = Join-Path $root ('.publish-' + [guid]::NewGuid().ToString('N'))
if ($PSCmdlet.ParameterSetName -eq "Package") {
    $source = (Get-Item -LiteralPath $PackagePath).FullName
    if ($root -eq $source -or $root.StartsWith($source + '\', [StringComparison]::OrdinalIgnoreCase)) {
        throw 'The target store must be outside the input package.'
    }
}
[IO.Directory]::CreateDirectory($work) | Out-Null
$lock = $null
try {
    if ($PSCmdlet.ParameterSetName -eq 'Build') {
        $builder = Join-Path $PluginRoot 'tools/publish-plugin.ps1'
        & $builder -Configuration $Configuration -Plugin $Plugin -RepositoryRoot $work
        $built = @(Get-ChildItem -LiteralPath (Join-Path $work 'plugins') -Directory)
        if ($built.Count -ne 1) { throw 'Expected one built plugin. Alternatively, use -PackagePath.' }
        $source = $built[0].FullName
    }

    # Take an exclusive lock while reading and replacing the two shared indexes.
    $lock = [IO.FileStream]::new((Join-Path $root '.publish.lock'), [IO.FileMode]::OpenOrCreate,
        [IO.FileAccess]::ReadWrite, [IO.FileShare]::None, 1, [IO.FileOptions]::DeleteOnClose)
    $m = Read-StoreJson (Join-Path $source 'plugin.json')
    $id = $m.id
    $version = $m.version
    if ($m.schemaVersion -ne 1 -or $id -cnotmatch '\A[a-z0-9][a-z0-9-]{1,62}\z' -or
        $id -match '^(con|prn|aux|nul|com\d|lpt\d)$' -or !$m.name -or !$m.entryType -or !$m.commands -or
        $version -cnotmatch '\A\d+\.\d+\.\d+([-+][a-zA-Z0-9.+-]+)?\z' -or !($version -as [semver])) {
        throw 'Invalid plugin.json'
    }
    $dir = Join-Path $root "plugins/$id"
    $destination = Join-Path $dir $version
    $catalogPath = Join-Path $root 'index.json'
    $versionsPath = Join-Path $dir 'versions.json'
    $catalog = [ordered]@{ schemaVersion = 1; plugins = @() }
    if (Test-Path -LiteralPath $catalogPath) {
        $catalog = Read-StoreJson $catalogPath
        if ($catalog.schemaVersion -ne 1 -or $catalog.plugins -isnot [array]) { throw 'Invalid index.json' }
    } elseif (Test-Path -LiteralPath (Join-Path $root 'plugins')) {
        if (Get-ChildItem -LiteralPath (Join-Path $root 'plugins') -Force) { throw 'Use an empty store or an indexed store.' }
    }
    $existing = @($catalog.plugins | Where-Object { $_.id -eq $id })
    $history = [ordered]@{ schemaVersion = 1; id = $id; versions = @() }
    if (Test-Path -LiteralPath $versionsPath) {
        $history = Read-StoreJson $versionsPath
        if ($history.schemaVersion -ne 1 -or $history.id -cne $id -or $history.versions -isnot [array] -or
            $existing.Count -ne 1 -or $existing[0].versionsSha256 -ne (Get-StoreDigest $versionsPath)) {
            throw "Inconsistent history for $id"
        }
    } elseif ($existing.Count -gt 0) { throw "Missing versions.json for $id" }
    if ((Test-Path -LiteralPath $destination) -or
        ($history.versions | Where-Object { [semver]$_.version -eq [semver]$version })) {
        throw "Version $id $version already exists. Increase version in plugin.json."
    }

    $stage = Join-Path $work 'package'
    $files = @(foreach ($file in Get-ChildItem -LiteralPath $source -Recurse -Force | Sort-Object FullName) {
        $relative = [IO.Path]::GetRelativePath($source, $file.FullName).Replace('\', '/')
        if (($file.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
            $file.Name -in '.git', '.gitignore', '.gitattributes' -or $relative -eq 'files.json') {
            throw "Unsupported package entry: $relative"
        }
        if ($file.PSIsContainer) { continue }
        $target = Join-Path $stage $relative
        [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($target)) | Out-Null
        [IO.File]::Copy($file.FullName, $target)
        [ordered]@{ path = $relative; size = $file.Length; sha256 = Get-StoreDigest $target }
    })
    if ('plugin.json' -cnotin $files.path -or $m.entryAssembly -cnotin $files.path) {
        throw 'Missing plugin.json or entry assembly. Check filename casing.'
    }
    $fileIndex = Join-Path $stage 'files.json'
    Write-StoreJson $fileIndex ([ordered]@{ schemaVersion = 1; id = $id; version = $version; files = $files })
    $release = [ordered]@{
        id = $id
        version = $version
        name = $m.name
        description = $m.description
        author = $m.author
        tags = @($m.tags | Where-Object { $_ } | Select-Object -First 5)
        locales = $m.locales
        minHostVersion = $m.minHostVersion
        contractVersion = $m.contractVersion
        returnTypes = @($m.commands.returnType | Sort-Object -Unique)
        icon = $files | Where-Object { $_.path -ieq ([string]$m.icon).Replace('\', '/') }
        readmes = @($files | Where-Object { $_.path -match '^readme[^/]*\.md$' })
        filesSha256 = Get-StoreDigest $fileIndex
        publishedAt = [DateTime]::UtcNow.ToString('yyyy-MM-dd')
        changelog = $Changelog
    }
    $history.versions = @((@($history.versions) + $release) | Sort-Object { [semver]$_.version } -Descending)
    $nextHistory = Join-Path $work 'versions.json'
    Write-StoreJson $nextHistory $history
    $latest = $history.versions[0]
    $latest.versionsSha256 = Get-StoreDigest $nextHistory
    $others = @($catalog.plugins | Where-Object { $_.id -ne $id })
    $catalog.plugins = @(($others + $latest) | Sort-Object { $_.id })
    $nextCatalog = Join-Path $work 'index.json'
    Write-StoreJson $nextCatalog $catalog

    # Git must preserve the exact bytes hashed above, including line endings in JSON and Markdown.
    $attributes = Join-Path $root '.gitattributes'
    if (!(Test-Path -LiteralPath $attributes) -or
        !(Select-String -LiteralPath $attributes -SimpleMatch '/plugins/** -text' -Quiet)) {
        [IO.File]::AppendAllText($attributes, [Environment]::NewLine + '/plugins/** -text' + [Environment]::NewLine)
    }
    [IO.Directory]::CreateDirectory($dir) | Out-Null
    [IO.Directory]::Move($stage, $destination)
    try {
        $backup = Join-Path $work 'previous.json'
        if ($existing.Count) { [IO.File]::Copy($versionsPath, $backup) }
        [IO.File]::Move($nextHistory, $versionsPath, $true)
        try {
            [IO.File]::Move($nextCatalog, $catalogPath, $true)
        } catch {
            if ($existing.Count) { [IO.File]::Move($backup, $versionsPath, $true) }
            else { [IO.File]::Delete($versionsPath) }
            throw
        }
    } catch {
        [IO.Directory]::Move($destination, $stage)
        throw
    }
    Write-Host "Published $id $version to $root ($($files.Count) files)."
} finally {
    if ($lock) { $lock.Dispose() }
    if ([IO.Path]::GetDirectoryName($work) -eq [IO.Path]::TrimEndingDirectorySeparator($root) -and
        [IO.Path]::GetFileName($work) -match '^\.publish-[0-9a-f]{32}$') {
        Remove-Item -LiteralPath $work -Recurse -Force
    }
}
