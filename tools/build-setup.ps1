<#
.SYNOPSIS
    Build the XTools x64 installer and GitHub release assets. Does not install or upload anything.
.PARAMETER PreviousReleaseDir
    Directory containing an earlier XTools.Desktop-*-full.nupkg for delta generation.
.PARAMETER PreviousTag
    Previous published tag for the release notes. Local builds infer it from Git.
#>
[CmdletBinding()]
param([string]$PreviousReleaseDir, [string]$PreviousTag)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $csc)) { throw 'The Windows .NET Framework x64 compiler is required.' }
$icon = Join-Path $root 'src/XTools/Assets/XTools.ico'
$releases = Join-Path $root 'artifacts/releases'
$work = Join-Path $root 'artifacts/setup'
$publish = Join-Path $work 'host'
$pack = Join-Path $work 'pack'
$stage = Join-Path $work 'release'
$packageId = 'XTools.Desktop'

if ($PreviousReleaseDir) {
    $previous = (Resolve-Path -LiteralPath $PreviousReleaseDir).Path.TrimEnd('\')
    if ($previous -in $pack,$publish,$stage) { throw 'Use a release directory outside the temporary build folders.' }
}

Push-Location $root
try {
    & dotnet tool restore
    if ($LASTEXITCODE) { throw 'Failed to restore vpk.' }

    & "$PSScriptRoot/publish-host.ps1" -Output $publish
    $exe = Get-Item -LiteralPath (Join-Path $publish 'XTools.exe')
    $version = ([version]$exe.VersionInfo.FileVersion).ToString(3)
    $core = [Reflection.AssemblyName]::GetAssemblyName((Join-Path $publish 'XTools.Core.dll'))
    if ($core.Version.ToString(3) -ne $version) { throw 'Host and Core versions differ.' }
    Copy-Item -LiteralPath 'LICENSE','native/XTools.PinyinNative/LICENSE-ib-matcher.txt' -Destination $publish

    foreach ($dir in $pack,$stage) {
        if (Test-Path -LiteralPath $dir) { Remove-Item -LiteralPath $dir -Recurse -Force }
        New-Item -Path $dir -ItemType Directory | Out-Null
    }

    $delta = 'None'
    if ($previous) {
        $base = Get-ChildItem -LiteralPath $previous -File -Filter "$packageId-*-full.nupkg" |
            Where-Object { $_.Name -match '^XTools\.Desktop-(\d+\.\d+\.\d+)-full\.nupkg$' -and
                [version]$Matches[1] -lt [version]$version } |
            Sort-Object { [version]$_.Name.Split('-')[1] } -Descending | Select-Object -First 1
        if (-not $base) { throw "No full XTools package older than $version found in $previous." }
        Copy-Item -LiteralPath $base.FullName -Destination $pack
        $delta = 'BestSpeed'
    }

    $notesArgs = @{ Version = $version }
    if ($PSBoundParameters.ContainsKey('PreviousTag')) { $notesArgs.PreviousTag = $PreviousTag }
    $notes = & "$PSScriptRoot/get-release-notes.ps1" @notesArgs
    $notesFile = Join-Path $work 'RELEASE_NOTES.md'
    [IO.File]::WriteAllText($notesFile, $notes.Replace("`r`n", "`n"))

    $options = @(
        '--releaseNotes', $notesFile,
        '--packId', $packageId, '--packTitle', 'XTools', '--packAuthors', 'yiszza',
        '--packDir', $publish, '--outputDir', $pack, '--packVersion', $version,
        '--channel', 'win', '--runtime', 'win-x64', '--mainExe', 'XTools.exe',
        '--icon', $icon, '--shortcuts', 'Desktop,StartMenuRoot', '--noPortable', '--delta', $delta
    )
    & dotnet tool run vpk -- --skip-updates pack @options
    if ($LASTEXITCODE) { throw 'vpk pack failed.' }

    # Distribute only the guarded installer. The inner Setup would otherwise bypass migration checks.
    $payload = Join-Path $pack "$packageId-win-Setup.exe"
    $setup = Join-Path $stage "XTools-$version-win-x64-Setup.exe"
    $info = Join-Path $work 'AssemblyInfo.cs'
    @"
using System.Reflection;
[assembly: AssemblyTitle("XTools Setup")]
[assembly: AssemblyProduct("XTools")]
[assembly: AssemblyCompany("yiszza")]
[assembly: AssemblyVersion("$version.0")]
"@ | Set-Content -LiteralPath $info -Encoding ASCII
    & $csc /nologo /target:winexe /platform:x64 /optimize+ /codepage:65001 /reference:System.Windows.Forms.dll /reference:System.Xml.Linq.dll "/win32icon:$icon" "/out:$setup" "/resource:$payload,Setup.exe" "$PSScriptRoot\setup\Setup.cs" $info
    if ($LASTEXITCODE) { throw 'Could not compile the setup bootstrapper.' }
    Remove-Item -LiteralPath $payload

    $index = Get-Content -LiteralPath (Join-Path $pack 'releases.win.json') -Raw -Encoding UTF8 | ConvertFrom-Json
    $index.Assets = @($index.Assets | Where-Object { $_.Version -eq $version -and $_.PackageId -eq $packageId })
    if ('Full' -notin $index.Assets.Type -or ($previous -and 'Delta' -notin $index.Assets.Type)) {
        throw 'Missing full or requested delta package.'
    }
    if ([string]::IsNullOrWhiteSpace(($index.Assets | Where-Object Type -eq 'Full').NotesMarkdown)) {
        throw 'Velopack did not include the release notes.'
    }
    foreach ($asset in $index.Assets) {
        $file = Join-Path $pack $asset.FileName
        if ((Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash -ne $asset.SHA256) {
            throw "Incorrect package hash for $file"
        }
        Copy-Item -LiteralPath $file -Destination $stage
    }
    [IO.File]::WriteAllText((Join-Path $stage 'releases.win.json'), ($index | ConvertTo-Json -Depth 10))
    $hashes = Get-ChildItem -LiteralPath $stage -File | Sort-Object Name | ForEach-Object {
        '{0}  {1}' -f (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash, $_.Name
    }
    # The release job verifies these Windows artifacts with sha256sum on Linux.
    [IO.File]::WriteAllText((Join-Path $stage 'SHA256SUMS.txt'), ($hashes -join "`n") + "`n", [Text.Encoding]::ASCII)

    # Preserve older releases outside the upload directory, even if they were the delta source.
    if (Test-Path -LiteralPath $releases) {
        $archive = Join-Path $work ('previous-' + [guid]::NewGuid().ToString('N'))
        Move-Item -LiteralPath $releases -Destination $archive
        Write-Host "Previous release saved in $archive"
    }
    Move-Item -LiteralPath $stage -Destination $releases
    Write-Host "Ready for GitHub Releases: $releases" -ForegroundColor Green
    Get-ChildItem -LiteralPath $releases -File | Select-Object Name,Length
}
finally {
    Pop-Location
}
