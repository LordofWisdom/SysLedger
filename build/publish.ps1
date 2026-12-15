<#
.SYNOPSIS
    Reproducible Release build, test, security audit, and distribution packaging script
    for SysBrief (Windows IT Device Reporting).

.DESCRIPTION
    Builds the solution in Release mode (-warnaserror), executes all xUnit tests,
    checks NuGet packages for known vulnerabilities, and publishes:
      1. dist/win-x64/SysBrief.exe                     - Self-contained single-file portable EXE + SHA-256
      2. dist/SysBrief-v0.9.1-Portable-win-x64.exe     - Release-named portable EXE + SHA-256
      3. dist/SysBrief-v0.9.1-Slim-win-x64.zip         - Compact framework-dependent archive + SHA-256

.EXAMPLE
    pwsh -File build/publish.ps1
    powershell -ExecutionPolicy Bypass -File build/publish.ps1
#>
[CmdletBinding()]
param(
    [switch]$SkipTests,
    [switch]$SkipVulnerabilityCheck,
    [string]$ReleaseVersion = '0.9.1'
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$repoRoot = Split-Path -Parent $PSScriptRoot
$publishTempRoot = $null
Push-Location $repoRoot

try {
    Write-Host '==> [1/5] Restoring and building solution (Release, -warnaserror)...' -ForegroundColor Cyan
    dotnet build IT-Device-Reporting.sln -c Release -warnaserror
    if ($LASTEXITCODE -ne 0) { throw "Build failed with exit code $LASTEXITCODE" }

    if (-not $SkipTests) {
        Write-Host '==> [2/5] Running automated xUnit test suite...' -ForegroundColor Cyan
        dotnet test tests/ITDeviceReporting.Tests/ITDeviceReporting.Tests.csproj -c Release --no-build
        if ($LASTEXITCODE -ne 0) { throw "Tests failed with exit code $LASTEXITCODE" }
    }

    if (-not $SkipVulnerabilityCheck) {
        Write-Host '==> [3/5] Checking NuGet dependencies for known vulnerabilities...' -ForegroundColor Cyan
        dotnet list IT-Device-Reporting.sln package --vulnerable --include-transitive
        if ($LASTEXITCODE -ne 0) { throw "Vulnerability scan command failed with exit code $LASTEXITCODE" }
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

    $publishTempRoot = Join-Path ([IO.Path]::GetTempPath()) ("SysBrief-build-" + [Guid]::NewGuid().ToString('N').Substring(0, 8))
    $portableArtifacts = Join-Path $publishTempRoot 'portable'
    $slimArtifacts = Join-Path $publishTempRoot 'slim'

    Write-Host '==> [4/5] Publishing self-contained portable single-file EXE (dist/win-x64)...' -ForegroundColor Cyan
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

    $portableExe = Join-Path $distPortable 'SysBrief.exe'
    $hash = (Get-FileHash -LiteralPath $portableExe -Algorithm SHA256).Hash.ToLowerInvariant()
    "$hash  SysBrief.exe" | Out-File -FilePath (Join-Path $distPortable 'SysBrief.exe.sha256') -Encoding ascii

    # Copy release-named portable artifact to dist/ root for direct GitHub Releases upload
    $releasePortableName = "SysBrief-v$ReleaseVersion-Portable-win-x64.exe"
    $releasePortablePath = Join-Path $distRoot $releasePortableName
    Copy-Item -LiteralPath $portableExe -Destination $releasePortablePath -Force
    "$hash  $releasePortableName" | Out-File -FilePath ($releasePortablePath + '.sha256') -Encoding ascii

    foreach ($doc in @('LICENSE', 'README.md', 'THIRD_PARTY_NOTICES.md', 'SECURITY.md')) {
        $src = Join-Path $repoRoot $doc
        if (Test-Path -LiteralPath $src) {
            Copy-Item -LiteralPath $src -Destination (Join-Path $distPortable $doc) -Force
        }
    }

    Write-Host '==> [5/5] Publishing framework-dependent distribution (dist/framework-dependent)...' -ForegroundColor Cyan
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

    $slimZipName = "SysBrief-v$ReleaseVersion-Slim-win-x64.zip"
    $slimZipTemp = Join-Path $publishTempRoot $slimZipName
    $slimZip = Join-Path $distRoot $slimZipName
    Compress-Archive -Path (Join-Path $slimStage '*') -DestinationPath $slimZipTemp -CompressionLevel Optimal -Force
    Copy-Item -LiteralPath $slimZipTemp -Destination $slimZip -Force
    Copy-Item -Path (Join-Path $slimStage '*') -Destination $distFrameworkDep -Recurse -Force
    $slimHash = (Get-FileHash -LiteralPath $slimZip -Algorithm SHA256).Hash.ToLowerInvariant()
    "$slimHash  $slimZipName" | Out-File -FilePath ($slimZip + '.sha256') -Encoding ascii

    $sizeMb = [Math]::Round((Get-Item -LiteralPath $portableExe).Length / 1MB, 2)
    $slimSizeMb = [Math]::Round((Get-Item -LiteralPath $slimZip).Length / 1MB, 2)
    Write-Host ''
    Write-Host "Build & packaging complete!" -ForegroundColor Green
    Write-Host "  Portable EXE : $releasePortablePath ($sizeMb MB)"
    Write-Host "  SHA-256      : $hash"
    Write-Host "  Slim ZIP     : $slimZip ($slimSizeMb MB)"
    Write-Host "  Slim SHA-256 : $slimHash"
}
finally {
    if ($publishTempRoot -and (Test-Path -LiteralPath $publishTempRoot)) {
        Remove-Item -LiteralPath $publishTempRoot -Recurse -Force -ErrorAction SilentlyContinue
    }
    Pop-Location
}
