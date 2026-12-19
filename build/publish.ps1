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

.EXAMPLE
    pwsh -File build/publish.ps1
    powershell -ExecutionPolicy Bypass -File build/publish.ps1
#>
[CmdletBinding()]
param(
    [switch]$SkipTests,
    [switch]$SkipVulnerabilityCheck,
    [switch]$SkipInstaller,
    # Optional. When omitted, the version is read from Directory.Build.props (the single version source).
    [string]$ReleaseVersion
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
    Write-Host "==> Release version: $ReleaseVersion (from Directory.Build.props)" -ForegroundColor Cyan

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

    $distRoot = Join-Path $repoRoot 'dist'
    $distPortable = Join-Path $distRoot 'win-x64'
    $distFrameworkDep = Join-Path $distRoot 'framework-dependent'
    if (Test-Path -LiteralPath $distRoot) {
        Get-ChildItem -LiteralPath $distRoot -Force -ErrorAction SilentlyContinue | ForEach-Object {
            Remove-Item -LiteralPath $_.FullName -Recurse -Force -ErrorAction SilentlyContinue
        }
    }
    New-Item -ItemType Directory -Force -Path $distPortable, $distFrameworkDep | Out-Null

    $publishTempRoot = Join-Path ([IO.Path]::GetTempPath()) ("SysLedger-build-" + [Guid]::NewGuid().ToString('N').Substring(0, 8))
    $portableArtifacts = Join-Path $publishTempRoot 'portable'
    $slimArtifacts = Join-Path $publishTempRoot 'slim'

    Write-Host '==> [4/6] Publishing self-contained portable single-file EXE (dist/win-x64)...' -ForegroundColor Cyan
    dotnet build-server shutdown | Out-Null
    dotnet publish src/Application/ITDeviceReporting.App.csproj `
        -c Release -r win-x64 -m:1 -nr:false -p:UseSharedCompilation=false `
        -p:UseArtifactsOutput=true "-p:ArtifactsPath=$portableArtifacts" `
        -p:SelfContained=true `
        -p:PublishSingleFile=true `
        -p:IncludeNativeLibrariesForSelfExtract=true `
        -p:EnableCompressionInSingleFile=true `
        -p:DebugType=none -p:DebugSymbols=false `
        -o $distPortable
    if ($LASTEXITCODE -ne 0) { throw "Portable publish failed with exit code $LASTEXITCODE" }

    Get-ChildItem -LiteralPath $distPortable -Filter '*.xml' -File -ErrorAction SilentlyContinue | Remove-Item -Force

    $portableExe = Join-Path $distPortable 'SysLedger.exe'
    $portableHash = (Get-FileHash -LiteralPath $portableExe -Algorithm SHA256).Hash.ToLowerInvariant()
    "$portableHash  SysLedger.exe" | Out-File -FilePath (Join-Path $distPortable 'SysLedger.exe.sha256') -Encoding ascii

    $releasePortableName = "SysLedger-v$ReleaseVersion-Portable-win-x64.exe"
    $releasePortablePath = Join-Path $distRoot $releasePortableName
    Copy-Item -LiteralPath $portableExe -Destination $releasePortablePath -Force
    "$portableHash  $releasePortableName" | Out-File -FilePath ($releasePortablePath + '.sha256') -Encoding ascii

    foreach ($doc in @('LICENSE', 'README.md', 'THIRD_PARTY_NOTICES.md', 'SECURITY.md')) {
        $src = Join-Path $repoRoot $doc
        if (Test-Path -LiteralPath $src) {
            Copy-Item -LiteralPath $src -Destination (Join-Path $distPortable $doc) -Force
        }
    }

    Write-Host '==> [5/6] Publishing framework-dependent distribution (dist/framework-dependent)...' -ForegroundColor Cyan
    dotnet build-server shutdown | Out-Null
    $slimStage = Join-Path $publishTempRoot 'slim-out'
    New-Item -ItemType Directory -Force -Path $slimStage | Out-Null
    dotnet publish src/Application/ITDeviceReporting.App.csproj `
        -c Release -r win-x64 -m:1 -nr:false -p:UseSharedCompilation=false `
        -p:UseArtifactsOutput=true "-p:ArtifactsPath=$slimArtifacts" `
        -p:SelfContained=false `
        -p:PublishSingleFile=false `
        -p:DebugType=none -p:DebugSymbols=false `
        -o $slimStage
    if ($LASTEXITCODE -ne 0) { throw "Framework-dependent publish failed with exit code $LASTEXITCODE" }

    Get-ChildItem -LiteralPath $slimStage -Filter '*.xml' -File -ErrorAction SilentlyContinue | Remove-Item -Force

    $slimZipName = "SysLedger-v$ReleaseVersion-Slim-win-x64.zip"
    $slimZipTemp = Join-Path $publishTempRoot $slimZipName
    $slimZip = Join-Path $distRoot $slimZipName
    Compress-Archive -Path (Join-Path $slimStage '*') -DestinationPath $slimZipTemp -CompressionLevel Optimal -Force
    Copy-Item -LiteralPath $slimZipTemp -Destination $slimZip -Force
    Copy-Item -Path (Join-Path $slimStage '*') -Destination $distFrameworkDep -Recurse -Force
    $slimHash = (Get-FileHash -LiteralPath $slimZip -Algorithm SHA256).Hash.ToLowerInvariant()
    "$slimHash  $slimZipName" | Out-File -FilePath ($slimZip + '.sha256') -Encoding ascii

    $checksumLines = [System.Collections.Generic.List[string]]::new()

    $setupPath = $null
    $setupHash = $null
    if (-not $SkipInstaller) {
        $iscc = Find-InnoSetupCompiler
        $issPath = Join-Path $repoRoot 'build\installer.iss'
        if ($iscc -and (Test-Path -LiteralPath $issPath)) {
            Write-Host "==> [6/6] Building Setup installer via Inno Setup ($iscc)..." -ForegroundColor Cyan
            $setupStage = Join-Path $publishTempRoot 'setup-out'
            New-Item -ItemType Directory -Force -Path $setupStage | Out-Null
            & $iscc "/DMyAppVersion=$ReleaseVersion" "/O$setupStage" $issPath
            if ($LASTEXITCODE -ne 0) { throw "Inno Setup build failed with exit code $LASTEXITCODE" }

            $setupName = "SysLedger-v$ReleaseVersion-Setup-win-x64.exe"
            $setupStageFile = Join-Path $setupStage $setupName
            $setupPath = Join-Path $distRoot $setupName
            if (-not (Test-Path -LiteralPath $setupStageFile)) {
                throw "Expected installer output not found: $setupStageFile"
            }

            Copy-Item -LiteralPath $setupStageFile -Destination $setupPath -Force
            $setupHash = (Get-FileHash -LiteralPath $setupPath -Algorithm SHA256).Hash.ToLowerInvariant()
            "$setupHash  $setupName" | Out-File -FilePath ($setupPath + '.sha256') -Encoding ascii
            $checksumLines.Add("$setupHash  $setupName")
        }
        else {
            Write-Warning 'Inno Setup (ISCC.exe) not found; skipping Setup.exe generation.'
        }
    }

    $checksumLines.Add("$portableHash  $releasePortableName")
    $checksumLines.Add("$slimHash  $slimZipName")
    $checksumManifest = Join-Path $distRoot 'SHA256SUMS.txt'
    $checksumLines | Out-File -FilePath $checksumManifest -Encoding ascii

    $sizeMb = [Math]::Round((Get-Item -LiteralPath $portableExe).Length / 1MB, 2)
    $slimSizeMb = [Math]::Round((Get-Item -LiteralPath $slimZip).Length / 1MB, 2)
    Write-Host ''
    Write-Host 'Build & packaging complete!' -ForegroundColor Green
    if ($setupPath) {
        $setupSizeMb = [Math]::Round((Get-Item -LiteralPath $setupPath).Length / 1MB, 2)
        Write-Host "  Setup EXE    : $setupPath ($setupSizeMb MB)"
        Write-Host "  Setup SHA256 : $setupHash"
    }
    Write-Host "  Portable EXE : $releasePortablePath ($sizeMb MB)"
    Write-Host "  SHA-256      : $portableHash"
    Write-Host "  Slim ZIP     : $slimZip ($slimSizeMb MB)"
    Write-Host "  Slim SHA-256 : $slimHash"
    Write-Host "  Manifest     : $checksumManifest"
}
finally {
    if ($publishTempRoot -and (Test-Path -LiteralPath $publishTempRoot)) {
        Remove-Item -LiteralPath $publishTempRoot -Recurse -Force -ErrorAction SilentlyContinue
    }
    Pop-Location
}
