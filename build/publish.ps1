<#
.SYNOPSIS
    Reproducible Release build, test, security audit, and distribution packaging script
    for SysLedger.

.DESCRIPTION
    Builds the solution in Release mode (-warnaserror), executes all xUnit tests,
    checks NuGet packages for known vulnerabilities, and publishes:
      1. dist/win-x64/SysLedger.exe                        - Self-contained single-file portable EXE + SHA-256
      2. dist/SysLedger-v<ver>-Portable-win-x64.exe        - Release-named portable EXE + SHA-256
      3. dist/SysLedger-v<ver>-Slim-win-x64.zip            - Compact framework-dependent archive + SHA-256
      4. dist/SysLedger-v<ver>-Setup-win-x64.exe           - Inno Setup 6 installer (when ISCC.exe is installed)
      5. dist/SHA256SUMS.txt                               - Unified SHA-256 checksum manifest

    The work is split into stages so CI can code-sign between them (SL-017 / SL-018):
      Binaries  - build, test, audit, publish dist/win-x64 and dist/framework-dependent (cleans the output folder)
      Package   - release-named Portable EXE, Slim ZIP and Setup EXE from the (possibly signed) binaries
      Checksums - per-file .sha256 files and SHA256SUMS.txt, computed last so they match signed files
      All       - all three in order (default; same result as before the split)

.EXAMPLE
    pwsh -File build/publish.ps1
    powershell -ExecutionPolicy Bypass -File build/publish.ps1
    pwsh -File build/publish.ps1 -Stage Binaries -OutputRoot $env:TEMP\sysledger-dist
#>
[CmdletBinding()]
param(
    [switch]$SkipTests,
    [switch]$SkipVulnerabilityCheck,
    [switch]$SkipInstaller,
    # Optional. When omitted, the version is read from Directory.Build.props (the single version source).
    [string]$ReleaseVersion,
    [ValidateSet('All', 'Binaries', 'Package', 'Checksums')]
    [string]$Stage = 'All',
    # Optional. Output folder; defaults to <repo>/dist. The Binaries stage empties it first.
    [string]$OutputRoot
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

function Find-InnoSetupCompiler {
    $cmd = Get-Command iscc -ErrorAction SilentlyContinue
    if ($cmd) { return $cmd.Source }

    $candidates = @(
        (Join-Path $env:LOCALAPPDATA 'Programs\Inno Setup 6\ISCC.exe'),
        'C:\Program Files (x86)\Inno Setup 6\ISCC.exe',
        'C:\Program Files\Inno Setup 6\ISCC.exe'
    )
    foreach ($c in $candidates) {
        if (Test-Path -LiteralPath $c) { return $c }
    }
    return $null
}

function Write-Sha256File([string]$Path, [string]$DisplayName) {
    $hash = (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToLowerInvariant()
    [IO.File]::WriteAllText($Path + '.sha256', "$hash  $DisplayName`n", [Text.Encoding]::ASCII)
    return $hash
}

$repoRoot = Split-Path -Parent $PSScriptRoot
$publishTempRoot = $null
Push-Location $repoRoot

try {
    $propsPath = Join-Path $repoRoot 'Directory.Build.props'
    [xml]$props = Get-Content -LiteralPath $propsPath -Raw
    $versionNode = $props.SelectSingleNode('/Project/PropertyGroup/Version')
    $declaredVersion = if ($versionNode) { $versionNode.InnerText } else { $null }
    if ([string]::IsNullOrWhiteSpace($declaredVersion)) { throw "No <Version> found in $propsPath" }
    $declaredVersion = $declaredVersion.Trim()
    if ([string]::IsNullOrWhiteSpace($ReleaseVersion)) {
        $ReleaseVersion = $declaredVersion
    }
    elseif ($ReleaseVersion -ne $declaredVersion) {
        throw "-ReleaseVersion '$ReleaseVersion' does not match Directory.Build.props <Version> '$declaredVersion'. Change the version only in Directory.Build.props."
    }
    Write-Host "==> Release version: $ReleaseVersion (from Directory.Build.props), stage: $Stage" -ForegroundColor Cyan

    $distRoot = if ([string]::IsNullOrWhiteSpace($OutputRoot)) { Join-Path $repoRoot 'dist' } else { [IO.Path]::GetFullPath($OutputRoot) }
    $distPortable = Join-Path $distRoot 'win-x64'
    $distFrameworkDep = Join-Path $distRoot 'framework-dependent'
    $portableExe = Join-Path $distPortable 'SysLedger.exe'
    $releasePortableName = "SysLedger-v$ReleaseVersion-Portable-win-x64.exe"
    $releasePortablePath = Join-Path $distRoot $releasePortableName
    $slimZipName = "SysLedger-v$ReleaseVersion-Slim-win-x64.zip"
    $slimZip = Join-Path $distRoot $slimZipName
    $setupName = "SysLedger-v$ReleaseVersion-Setup-win-x64.exe"
    $setupPath = Join-Path $distRoot $setupName
    $publishTempRoot = Join-Path ([IO.Path]::GetTempPath()) ("SysLedger-build-" + [Guid]::NewGuid().ToString('N').Substring(0, 8))

    $runBinaries = $Stage -in 'All', 'Binaries'
    $runPackage = $Stage -in 'All', 'Package'
    $runChecksums = $Stage -in 'All', 'Checksums'

    if ($runBinaries) {
        Write-Host '==> [1/6] Restoring and building solution (Release, -warnaserror)...' -ForegroundColor Cyan
        dotnet build SysLedger.sln -c Release -warnaserror -m:1 -nr:false -p:UseSharedCompilation=false
        if ($LASTEXITCODE -ne 0) { throw "Build failed with exit code $LASTEXITCODE" }

        if (-not $SkipTests) {
            Write-Host '==> [2/6] Running automated xUnit test suite...' -ForegroundColor Cyan
            dotnet test tests/ITDeviceReporting.Tests/ITDeviceReporting.Tests.csproj -c Release --no-build
            if ($LASTEXITCODE -ne 0) { throw "Tests failed with exit code $LASTEXITCODE" }
        }

        if (-not $SkipVulnerabilityCheck) {
            Write-Host '==> [3/6] Checking NuGet dependencies for known vulnerabilities...' -ForegroundColor Cyan
            $vulnOut = dotnet list SysLedger.sln package --vulnerable --include-transitive | Out-String
            Write-Host $vulnOut
            if ($LASTEXITCODE -ne 0) { throw "Vulnerability scan command failed with exit code $LASTEXITCODE" }
            if ($vulnOut -match 'has the following vulnerable packages') {
                throw 'Vulnerable NuGet packages were detected! Resolve before publishing.'
            }
        }

        if (Test-Path -LiteralPath $distRoot) {
            Get-ChildItem -LiteralPath $distRoot -Force -ErrorAction SilentlyContinue | ForEach-Object {
                Remove-Item -LiteralPath $_.FullName -Recurse -Force -ErrorAction SilentlyContinue
            }
        }
        New-Item -ItemType Directory -Force -Path $distPortable, $distFrameworkDep | Out-Null

        Write-Host '==> [4/6] Publishing self-contained portable single-file EXE (win-x64)...' -ForegroundColor Cyan
        dotnet build-server shutdown | Out-Null
        dotnet publish src/Application/ITDeviceReporting.App.csproj `
            -c Release -r win-x64 -m:1 -nr:false -p:UseSharedCompilation=false `
            -p:UseArtifactsOutput=true "-p:ArtifactsPath=$(Join-Path $publishTempRoot 'portable')" `
            -p:SelfContained=true `
            -p:PublishSingleFile=true `
            -p:IncludeNativeLibrariesForSelfExtract=true `
            -p:EnableCompressionInSingleFile=true `
            -p:DebugType=none -p:DebugSymbols=false `
            -o $distPortable
        if ($LASTEXITCODE -ne 0) { throw "Portable publish failed with exit code $LASTEXITCODE" }
        Get-ChildItem -LiteralPath $distPortable -Filter '*.xml' -File -ErrorAction SilentlyContinue | Remove-Item -Force

        foreach ($doc in @('LICENSE', 'README.md', 'THIRD_PARTY_NOTICES.md', 'SECURITY.md')) {
            $src = Join-Path $repoRoot $doc
            if (Test-Path -LiteralPath $src) {
                Copy-Item -LiteralPath $src -Destination (Join-Path $distPortable $doc) -Force
            }
        }

        Write-Host '==> [5/6] Publishing framework-dependent distribution...' -ForegroundColor Cyan
        dotnet build-server shutdown | Out-Null
        dotnet publish src/Application/ITDeviceReporting.App.csproj `
            -c Release -r win-x64 -m:1 -nr:false -p:UseSharedCompilation=false `
            -p:UseArtifactsOutput=true "-p:ArtifactsPath=$(Join-Path $publishTempRoot 'slim')" `
            -p:SelfContained=false `
            -p:PublishSingleFile=false `
            -p:DebugType=none -p:DebugSymbols=false `
            -o $distFrameworkDep
        if ($LASTEXITCODE -ne 0) { throw "Framework-dependent publish failed with exit code $LASTEXITCODE" }
        Get-ChildItem -LiteralPath $distFrameworkDep -Filter '*.xml' -File -ErrorAction SilentlyContinue | Remove-Item -Force
    }

    if ($runPackage) {
        if (-not (Test-Path -LiteralPath $portableExe)) { throw "Portable EXE not found: $portableExe. Run -Stage Binaries first." }
        if (-not (Test-Path -LiteralPath (Join-Path $distFrameworkDep 'SysLedger.dll'))) { throw "Framework-dependent output not found in $distFrameworkDep. Run -Stage Binaries first." }

        Write-Host '==> Packaging release-named Portable EXE and Slim ZIP...' -ForegroundColor Cyan
        Copy-Item -LiteralPath $portableExe -Destination $releasePortablePath -Force

        New-Item -ItemType Directory -Force -Path $publishTempRoot | Out-Null
        $slimZipTemp = Join-Path $publishTempRoot $slimZipName
        Compress-Archive -Path (Join-Path $distFrameworkDep '*') -DestinationPath $slimZipTemp -CompressionLevel Optimal -Force
        Copy-Item -LiteralPath $slimZipTemp -Destination $slimZip -Force

        if (-not $SkipInstaller) {
            $iscc = Find-InnoSetupCompiler
            $issPath = Join-Path $repoRoot 'build\installer.iss'
            if ($iscc -and (Test-Path -LiteralPath $issPath)) {
                Write-Host "==> [6/6] Building Setup installer via Inno Setup ($iscc)..." -ForegroundColor Cyan
                $setupStage = Join-Path $publishTempRoot 'setup-out'
                New-Item -ItemType Directory -Force -Path $setupStage | Out-Null
                & $iscc "/DMyAppVersion=$ReleaseVersion" "/DPortableExe=$portableExe" "/O$setupStage" $issPath
                if ($LASTEXITCODE -ne 0) { throw "Inno Setup build failed with exit code $LASTEXITCODE" }

                $setupStageFile = Join-Path $setupStage $setupName
                if (-not (Test-Path -LiteralPath $setupStageFile)) {
                    throw "Expected installer output not found: $setupStageFile"
                }
                Copy-Item -LiteralPath $setupStageFile -Destination $setupPath -Force
            }
            else {
                Write-Warning 'Inno Setup (ISCC.exe) not found; skipping Setup.exe generation.'
            }
        }
    }

    if ($runChecksums) {
        Write-Host '==> Writing SHA-256 checksums...' -ForegroundColor Cyan
        if (Test-Path -LiteralPath $portableExe) { $null = Write-Sha256File $portableExe 'SysLedger.exe' }

        $checksumLines = [System.Collections.Generic.List[string]]::new()
        foreach ($asset in @(@($setupPath, $setupName), @($releasePortablePath, $releasePortableName), @($slimZip, $slimZipName))) {
            if (Test-Path -LiteralPath $asset[0]) {
                $hash = Write-Sha256File $asset[0] $asset[1]
                $checksumLines.Add("$hash  $($asset[1])")
                $sizeMb = [Math]::Round((Get-Item -LiteralPath $asset[0]).Length / 1MB, 2)
                Write-Host "  $($asset[1]) ($sizeMb MB)  $hash"
            }
        }
        if ($checksumLines.Count -eq 0) { throw "No release files found in $distRoot. Run -Stage Package first." }

        $checksumManifest = Join-Path $distRoot 'SHA256SUMS.txt'
        # LF, because sha256sum -c on Linux and macOS takes a CR as part of the file name.
        [IO.File]::WriteAllText($checksumManifest, (($checksumLines -join "`n") + "`n"), [Text.Encoding]::ASCII)
        Write-Host "  Manifest: $checksumManifest"
    }

    Write-Host ''
    Write-Host "Stage '$Stage' complete. Output: $distRoot" -ForegroundColor Green
}
finally {
    if ($publishTempRoot -and (Test-Path -LiteralPath $publishTempRoot)) {
        Remove-Item -LiteralPath $publishTempRoot -Recurse -Force -ErrorAction SilentlyContinue
    }
    Pop-Location
}
