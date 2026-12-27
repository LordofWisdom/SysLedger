<#
.SYNOPSIS
    Starts finished packages and checks that they work: Portable, Slim and - only on a throwaway computer - Setup with
    update, rollback to the previous version and removal.

.DESCRIPTION
    Each package makes one masked One-Page report without a window. The check passes when the exit code is 0, the
    expected files exist and neither the computer name nor the user name is in a file name or a text file.

    -TestSetup installs and removes the program for the current user. It refuses to run outside CI, because it would
    replace the installation of the person who starts it. -PreviousSetup <file> adds update and rollback.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Packages,
    [switch]$TestSetup,
    [string]$PreviousSetup
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$work = Join-Path ([IO.Path]::GetTempPath()) ('SysLedger-smoke-' + [Guid]::NewGuid().ToString('N').Substring(0, 8))
New-Item -ItemType Directory -Path $work | Out-Null

function Find-Package([string]$Pattern) {
    $found = @(Get-ChildItem -LiteralPath $Packages -Filter $Pattern -File)
    if ($found.Count -ne 1) { throw "Expected exactly one $Pattern in $Packages, found $($found.Count)" }
    return $found[0].FullName
}

function Test-Checksum([string]$File) {
    $expected = ((Get-Content -LiteralPath "$File.sha256" -Raw).Trim() -split '\s+')[0]
    if ((Get-FileHash -LiteralPath $File -Algorithm SHA256).Hash -ne $expected) { throw "Checksum does not match: $File" }
}

# -HasResultFile $false is for versions before 0.9.6, which do not know --result.
function Test-Report([string]$Exe, [string]$Name, [bool]$HasResultFile = $true) {
    $out = Join-Path $work "$Name-reports"
    $result = Join-Path $work "$Name.json"
    $arguments = @('--silent', '--mask', '--mode', 'OnePageSummary', '--lang', 'en-US', '--out', "`"$out`"")
    if ($HasResultFile) { $arguments += @('--result', "`"$result`"") }
    $run = Start-Process -FilePath $Exe -ArgumentList $arguments -PassThru
    if (-not $run.WaitForExit(180000)) { $run.Kill(); throw "$Name did not finish in 3 minutes" }
    if ($run.ExitCode -ne 0) { throw "$Name ended with exit code $($run.ExitCode)" }

    foreach ($extension in 'pdf', 'html', 'json', 'csv') {
        if (-not (Get-ChildItem -LiteralPath $out -Recurse -Filter "*.$extension" | Where-Object Length -gt 0)) { throw "$Name wrote no $extension file" }
    }
    if ($HasResultFile) {
        $data = Get-Content -LiteralPath $result -Raw | ConvertFrom-Json
        if (-not $data.Succeeded -or -not $data.Masked -or $data.IgnoredArguments.Count -ne 0) { throw "$Name wrote an unexpected result file" }
    }

    # Every HTML report names the author of the program. That line is no leak on the author's own computer.
    $texts = Get-Content -LiteralPath (Join-Path $PSScriptRoot '../src/Localization/Resources/en-US.json') -Raw -Encoding utf8
    $credit = [regex]::Match($texts, '"about.createdBy": "([^"]+)"').Groups[1].Value
    if (-not $credit) { throw 'The author line was not found in en-US.json' }
    $private = @(@{ Label = '<computer>'; Value = $env:COMPUTERNAME }, @{ Label = '<user>'; Value = $env:USERNAME }) | Where-Object { $_.Value -and $_.Value.Length -ge 4 }
    $leaks = @(foreach ($file in Get-ChildItem -LiteralPath $out -Recurse -File) {
        $lines = if ($file.Extension -in '.html', '.json', '.csv') { @(Get-Content -LiteralPath $file.FullName -Encoding utf8) } else { @() }
        foreach ($secret in $private) {
            if ($file.Name -like "*$($secret.Value)*") { "$($file.Extension) file name contains $($secret.Label)" }
            $pattern = '(?i)(?<!\w)' + [regex]::Escape($secret.Value) + '(?!\w)'
            foreach ($line in $lines) {
                $text = $line.Replace([Net.WebUtility]::HtmlEncode($credit), '').Replace($credit, '')
                # The list of the program stays on the computer and holds the full path of each file (PRIVACY.md, section 5):
                # there only the file name counts.
                if ($file.Name -eq 'Reports_Index.json') { $text = $text -replace '^(\s*"(?:Html|Pdf|Docx|Csv|Json)Path": ")(?:[^"\\]*\\\\)+', '$1' -replace '^(\s*"OutputDirectory": ")[^"]*', '$1' }
                $match = [regex]::Match($text, $pattern)
                if (-not $match.Success) { continue }
                # The place is shown, the name itself is not.
                $start = [Math]::Max(0, $match.Index - 80)
                $place = [regex]::Replace($text, $pattern, $secret.Label)
                "$($file.Extension): " + $place.Substring($start, [Math]::Min(160, $place.Length - $start)).Trim()
            }
        }
    })
    if ($leaks.Count -gt 0) { throw "$Name left a real name in a masked report:`n" + (($leaks | Select-Object -First 12) -join "`n") }
    Write-Host "passed  $Name"
}

function Invoke-Setup([string]$File) {
    $run = Start-Process -FilePath $File -ArgumentList '/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', '/CURRENTUSER', "/LOG=`"$work\setup.log`"" -Wait -PassThru
    if ($run.ExitCode -ne 0) { throw "Setup ended with exit code $($run.ExitCode)" }
}

function Get-Installation {
    $key = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\{B9F6E2A1-4C7D-4E53-A19E-7F8D6C3A0920}_is1'
    if (Test-Path -LiteralPath $key) { return Get-ItemProperty -LiteralPath $key }
    return $null
}

try {
    $portable = Find-Package 'SysLedger-*-Portable-win-x64.exe'
    Test-Checksum $portable
    Test-Report $portable 'Portable'

    $slim = Find-Package 'SysLedger-*-Slim-win-x64.zip'
    Test-Checksum $slim
    Expand-Archive -LiteralPath $slim -DestinationPath "$work\slim"
    $slimExe = Get-ChildItem -LiteralPath "$work\slim" -Recurse -Filter 'SysLedger.exe' | Select-Object -First 1
    if (-not $slimExe) { throw 'The Slim package has no SysLedger.exe' }
    Test-Report $slimExe.FullName 'Slim'

    $setup = Find-Package 'SysLedger-*-Setup-win-x64.exe'
    Test-Checksum $setup
    if (-not $TestSetup) {
        Write-Host 'skipped Setup (only with -TestSetup on a CI computer)'
    }
    else {
        if ($env:CI -ne 'true') { throw '-TestSetup replaces the installed program and therefore runs in CI only.' }
        if (Get-Installation) { throw 'SysLedger is already installed on this computer.' }
        $version = [regex]::Match((Split-Path -Leaf $setup), 'v(\d+\.\d+\.\d+)').Groups[1].Value
        $settings = Join-Path $env:LOCALAPPDATA 'ITDeviceReporting\preferences.json'

        if ($PreviousSetup) {
            Invoke-Setup $PreviousSetup
            $previousVersion = (Get-Installation).DisplayVersion
            New-Item -ItemType Directory -Force -Path (Split-Path -Parent $settings) | Out-Null
            '{"LanguageCode":"en-US","Theme":"Dark"}' | Set-Content -LiteralPath $settings -Encoding ascii
            $before = (Get-FileHash -LiteralPath $settings).Hash
        }

        Invoke-Setup $setup
        if ((Get-Installation).DisplayVersion -ne $version) { throw "Installed version is not $version" }
        Test-Report (Join-Path (Get-Installation).InstallLocation 'SysLedger.exe') 'Setup'

        if ($PreviousSetup) {
            Invoke-Setup $PreviousSetup
            if ((Get-Installation).DisplayVersion -ne $previousVersion) { throw 'Rollback did not restore the previous version' }
            if ((Get-FileHash -LiteralPath $settings).Hash -ne $before) { throw 'Update or rollback changed the settings' }
            Test-Report (Join-Path (Get-Installation).InstallLocation 'SysLedger.exe') 'Rollback' ([version]$previousVersion -ge [version]'0.9.6')
        }

        $location = (Get-Installation).InstallLocation
        $uninstaller = (Get-Installation).UninstallString.Trim('"')
        Start-Process -FilePath $uninstaller -ArgumentList '/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART' -Wait
        for ($i = 0; $i -lt 20 -and (Get-Installation); $i++) { Start-Sleep -Milliseconds 500 }
        if ((Get-Installation) -or (Test-Path -LiteralPath (Join-Path $location 'SysLedger.exe'))) { throw 'The program was not removed' }
        if ($PreviousSetup -and -not (Test-Path -LiteralPath $settings)) { throw 'Removal deleted the settings' }
        Write-Host 'passed  Setup, removal'
    }
}
finally {
    Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue
}
