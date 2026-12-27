<#
.SYNOPSIS
    One entry point for everyday development work. Every command ends with exit code 0 only when it succeeded.

.DESCRIPTION
    doctor      Checks the tools (Windows, .NET SDK, Inno Setup, commit signing) and changes nothing.
    build       Debug build, warnings as errors.
    test        Builds, then runs the tests. -Filter <text> runs only the tests whose name contains the text.
    check       What CI checks before packaging: Release build, all tests, vulnerable packages.
    run         Starts the Debug build with its own settings folder, so your real settings stay untouched.
    silent      Creates a masked report without a window in a temporary folder and prints the result file.
    smoke       Checks finished packages (build/package-smoke.ps1). -Packages <folder>, default dist.

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File build/dev.ps1 test -Filter Masking
#>
[CmdletBinding()]
param(
    [Parameter(Position = 0)]
    [ValidateSet('doctor', 'build', 'test', 'check', 'run', 'silent', 'smoke')]
    [string]$Command = 'doctor',
    [string]$Filter,
    [string]$Packages
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$tests = 'tests/ITDeviceReporting.Tests/ITDeviceReporting.Tests.csproj'
$debugExe = Join-Path $repo 'src/Application/bin/Debug/net10.0-windows/SysLedger.exe'

function Invoke-Step([string]$Name, [scriptblock]$Action) {
    Write-Host "==> $Name" -ForegroundColor Cyan
    & $Action
    if ($LASTEXITCODE -ne 0) { throw "$Name failed with exit code $LASTEXITCODE" }
}

function Show-Check([string]$Name, [bool]$Ok, [string]$Detail, [switch]$Optional) {
    $mark = if ($Ok) { 'ok      ' } elseif ($Optional) { 'optional' } else { 'missing ' }
    Write-Host ('{0}  {1,-14} {2}' -f $mark, $Name, $Detail)
    return ($Ok -or $Optional)
}

function Use-DevelopmentData {
    # Only Debug builds read this variable (src/Security/UserDataFolder.cs).
    $env:SYSLEDGER_DEV_DATA = Join-Path ([IO.Path]::GetTempPath()) 'SysLedger-dev-data'
    New-Item -ItemType Directory -Force -Path $env:SYSLEDGER_DEV_DATA | Out-Null
}

$previousData = $env:SYSLEDGER_DEV_DATA
Push-Location $repo
try {
    switch ($Command) {
        'doctor' {
            $ok = Show-Check 'Windows' ([Environment]::OSVersion.Platform -eq 'Win32NT') ([Environment]::OSVersion.VersionString)
            $sdk = Get-Command dotnet -ErrorAction SilentlyContinue
            $version = if ($sdk) { (& dotnet --version 2>$null) } else { $null }
            $ok = (Show-Check '.NET 10 SDK' ($version -like '10.*') $(if ($version) { $version } else { 'https://dotnet.microsoft.com/download/dotnet/10.0' })) -and $ok
            $iscc = @((Join-Path $env:LOCALAPPDATA 'Programs\Inno Setup 6\ISCC.exe'), 'C:\Program Files (x86)\Inno Setup 6\ISCC.exe', 'C:\Program Files\Inno Setup 6\ISCC.exe') |
                Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
            [void](Show-Check 'Inno Setup 6' ([bool]$iscc) 'only needed to build Setup.exe' -Optional)
            [void](Show-Check 'Signed commits' ((& git config commit.gpgsign) -eq 'true') 'git config commit.gpgsign true' -Optional)
            $global:LASTEXITCODE = 0
            if (-not $ok) { throw 'A required tool is missing.' }
        }
        'build' { Invoke-Step 'Build (Debug)' { dotnet build SysLedger.sln -c Debug -warnaserror -v q -nologo } }
        'test' {
            Invoke-Step 'Build (Debug)' { dotnet build SysLedger.sln -c Debug -warnaserror -v q -nologo }
            $arguments = @('test', $tests, '-c', 'Debug', '--no-build', '-v', 'q', '-nologo')
            if ($Filter) { $arguments += @('--filter', "FullyQualifiedName~$Filter") }
            Invoke-Step 'Tests' { dotnet @arguments }
        }
        'check' {
            Invoke-Step 'Build (Release)' { dotnet build SysLedger.sln -c Release -warnaserror -v q -nologo }
            # The package check only waits for the network, so it runs beside the tests.
            $packageCheck = Start-Job -ArgumentList $repo -ScriptBlock {
                Set-Location -LiteralPath $args[0]
                $text = dotnet list SysLedger.sln package --vulnerable --include-transitive | Out-String
                [pscustomobject]@{ Text = $text; ExitCode = $LASTEXITCODE }
            }
            Invoke-Step 'Tests' { dotnet test $tests -c Release --no-build -v q -nologo }
            Write-Host '==> Vulnerable packages' -ForegroundColor Cyan
            $done = $packageCheck | Wait-Job | Receive-Job
            Remove-Job $packageCheck
            $report = $done.Text
            if ($done.ExitCode -ne 0) { throw "The package check failed: $report" }
            if ($report -match 'has the following vulnerable packages') { throw $report }
            Write-Host 'none'
        }
        'run' {
            Invoke-Step 'Build (Debug)' { dotnet build SysLedger.sln -c Debug -warnaserror -v q -nologo }
            Use-DevelopmentData
            Start-Process -FilePath $debugExe
            Write-Host "Started with the settings in $env:SYSLEDGER_DEV_DATA"
        }
        'silent' {
            Invoke-Step 'Build (Debug)' { dotnet build SysLedger.sln -c Debug -warnaserror -v q -nologo }
            Use-DevelopmentData
            $out = Join-Path ([IO.Path]::GetTempPath()) ('SysLedger-silent-' + [Guid]::NewGuid().ToString('N').Substring(0, 8))
            $result = Join-Path $out 'result.json'
            $run = Start-Process -FilePath $debugExe -Wait -PassThru -ArgumentList @('--silent', '--mask', '--mode', 'Standard', '--lang', 'en-US', '--out', "`"$out`"", '--result', "`"$result`"")
            if (Test-Path -LiteralPath $result) { Get-Content -LiteralPath $result -Raw }
            Write-Host "Reports: $out"
            if ($run.ExitCode -ne 0) { throw "The run failed with exit code $($run.ExitCode)" }
        }
        'smoke' {
            $folder = if ($Packages) { $Packages } else { Join-Path $repo 'dist' }
            & (Join-Path $PSScriptRoot 'package-smoke.ps1') -Packages $folder
        }
    }
}
finally {
    $env:SYSLEDGER_DEV_DATA = $previousData
    Pop-Location
}
