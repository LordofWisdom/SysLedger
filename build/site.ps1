<#
.SYNOPSIS
    Puts the web page together: site/ plus the pictures it shows from docs/screenshots and assets.

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File build/site.ps1 -Output "$env:TEMP\sysledger-site"
#>
[CmdletBinding()]
param([Parameter(Mandatory)][string]$Output)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$pictures = [ordered]@{
    'assets/logo/logo.svg'                      = 'img/logo.svg'
    'assets/social-preview.png'                 = 'img/social-preview.png'
    'docs/screenshots/02-main-light.png'        = 'img/main-light.png'
    'docs/screenshots/03-main-dark.png'         = 'img/main-dark.png'
    'docs/screenshots/05-one-page-pdf.png'      = 'img/one-page-pdf.png'
    'docs/screenshots/07-report-diff.png'       = 'img/report-diff.png'
    'docs/screenshots/08-handover-form.png'     = 'img/handover-form.png'
    'docs/screenshots/tr/02-main-light.png'     = 'img/tr/main-light.png'
    'docs/screenshots/tr/03-main-dark.png'      = 'img/tr/main-dark.png'
    'docs/screenshots/tr/05-one-page-pdf.png'   = 'img/tr/one-page-pdf.png'
    'docs/screenshots/tr/07-report-diff.png'    = 'img/tr/report-diff.png'
    'docs/screenshots/tr/08-handover-form.png'  = 'img/tr/handover-form.png'
    'llms.txt'                                  = 'llms.txt'
}

if (Test-Path -LiteralPath $Output) { throw "The output folder exists already: $Output" }
Copy-Item -LiteralPath (Join-Path $repo 'site') -Destination $Output -Recurse
foreach ($picture in $pictures.GetEnumerator()) {
    $target = Join-Path $Output $picture.Value
    New-Item -ItemType Directory -Force -Path (Split-Path -Parent $target) | Out-Null
    Copy-Item -LiteralPath (Join-Path $repo $picture.Key) -Destination $target
}

# Every local file a page names has to be there.
foreach ($page in Get-ChildItem -LiteralPath $Output -Recurse -Filter '*.html') {
    foreach ($match in [regex]::Matches((Get-Content -LiteralPath $page.FullName -Raw), '(?:src|srcset|href)="(?!https?:|#)([^"#]+)"')) {
        $file = Join-Path $page.DirectoryName $match.Groups[1].Value
        if (-not (Test-Path -LiteralPath $file)) { throw "$($page.Name) names a missing file: $($match.Groups[1].Value)" }
    }
}
Write-Host "Page written to $Output"
