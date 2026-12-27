<#
.SYNOPSIS
    Resolve a host release's Markdown from docs/releases or conventional commit subjects.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidatePattern('^\d+\.\d+\.\d+$')][string]$Version,
    [ValidatePattern('^(v\d+\.\d+\.\d+)?$')][string]$PreviousTag
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$file = Join-Path $root "docs/releases/$Version.md"
if (Test-Path -LiteralPath $file -PathType Leaf) {
    $notes = [IO.File]::ReadAllText($file).Trim()
    if ($notes) { return $notes }
}

# A tag push supplies the previous published release, even when no delta can be built.
# A local build uses the highest older version reachable from this checkout.
if (-not $PSBoundParameters.ContainsKey('PreviousTag')) {
    $tags = git -C $root tag --merged HEAD --list 'v*'
    if ($LASTEXITCODE) { throw "Cannot read Git tags. Supply docs/releases/$Version.md." }
    $PreviousTag = $tags | Where-Object {
        $_ -cmatch '^v\d+\.\d+\.\d+$' -and [version]$_.Substring(1) -lt [version]$Version
    } | Sort-Object { [version]$_.Substring(1) } -Descending | Select-Object -First 1
}

$range = if ($PreviousTag) { "$PreviousTag..HEAD" } else { 'HEAD' }
$encoding = [Console]::OutputEncoding
try {
    [Console]::OutputEncoding = [Text.UTF8Encoding]::new($false)
    $subjects = git -C $root log --no-merges --encoding=UTF-8 --format=%s $range --
    if ($LASTEXITCODE) { throw "Cannot read Git history for $range. Supply docs/releases/$Version.md." }
}
finally {
    [Console]::OutputEncoding = $encoding
}

$groups = [ordered]@{
    'New features' = @()
    'Bug fixes' = @()
    'Performance improvements' = @()
    'Documentation' = @()
    'Other changes' = @()
}
$categories = @{ feat = 'New features'; fix = 'Bug fixes'; perf = 'Performance improvements'; docs = 'Documentation' }
foreach ($subject in $subjects) {
    $section = 'Other changes'
    $summary = $subject
    if ($subject -match '^(\w+)(?:\(([^)]+)\))?(!?):\s+(.+)$') {
        if ($categories.ContainsKey($Matches[1])) { $section = $categories[$Matches[1]] }
        $summary = $Matches[4]
        if ($Matches[2]) { $summary = "$($Matches[2]) - $summary" }
        if ($Matches[3]) { $summary = "Breaking change - $summary" }
    }
    # Commit subjects are plain text, not Markdown links, images or HTML.
    $summary = $summary -replace '([\\*\[\]_<>`])', '\$1'
    $groups[$section] += "- $summary"
}

$sections = foreach ($section in $groups.Keys) {
    if ($groups[$section].Count) {
        "## $section`n`n$($groups[$section] -join "`n")"
    }
}
if (!$sections) { return "XTools $Version" }
return $sections -join "`n`n"
