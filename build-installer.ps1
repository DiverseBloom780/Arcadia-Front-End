# Arcadia installer build script
# Publishes Arcadia as a single-file Windows app, embeds it in the per-user setup executable
# and writes the SHA-256 checksum file used by the in-app updater.

param(
    [string]$Version = "",
    [string]$OutputPath = (Join-Path $PSScriptRoot "dist"),
    [string]$WorkPath = (Join-Path $PSScriptRoot "artifacts\installer"),
    [switch]$SkipTests
)

$ErrorActionPreference = "Stop"

function Invoke-DotNet {
    param([string[]]$Arguments)
    & dotnet @Arguments
    if ($LASTEXITCODE -ne 0) { throw "dotnet failed with exit code $LASTEXITCODE : dotnet $($Arguments -join ' ')" }
}

if ([string]::IsNullOrWhiteSpace($Version)) {
    [xml]$props = Get-Content (Join-Path $PSScriptRoot "Directory.Build.props")
    $Version = [string]$props.Project.PropertyGroup.Version
}
$Version = $Version.Trim()
if ($Version.StartsWith("v") -or $Version.StartsWith("V")) { $Version = $Version.Substring(1) }
if ($Version -notmatch '^\d+\.\d+\.\d+$') { throw "Version must contain three numbers, for example 1.1.0." }

Write-Host "Building Arcadia installer $Version"
if (Test-Path $WorkPath) { Remove-Item -Path $WorkPath -Recurse -Force }
$publishPath = Join-Path $WorkPath "publish"
$installerPath = Join-Path $WorkPath "installer"
$payloadPath = Join-Path $WorkPath "payload.zip"
New-Item -ItemType Directory -Path $publishPath -Force | Out-Null
New-Item -ItemType Directory -Path $installerPath -Force | Out-Null

if (-not $SkipTests) {
    Write-Host "Running tests..."
    Invoke-DotNet @("test", (Join-Path $PSScriptRoot "Tests\Arcadia.Tests\Arcadia.Tests.csproj"), "-c", "Release", "-p:Platform=x64", "-p:Version=$Version", "-v:q")
}

Write-Host "Publishing Arcadia.exe..."
Invoke-DotNet @("publish", (Join-Path $PSScriptRoot "Source\Arcadia.UI\Arcadia.UI.csproj"), "-c", "Release", "-r", "win-x64", "--self-contained", "true", "-p:Platform=x64", "-p:Version=$Version", "-p:PublishSingleFile=true", "-p:IncludeNativeLibrariesForSelfExtract=true", "-p:EnableCompressionInSingleFile=true", "-p:DebugType=None", "-p:DebugSymbols=false", "-o", $publishPath, "-v:q")
if (-not (Test-Path (Join-Path $publishPath "Arcadia.exe"))) { throw "Arcadia.exe was not published." }

Compress-Archive -Path (Join-Path $publishPath "*") -DestinationPath $payloadPath -CompressionLevel Optimal -Force

Write-Host "Building setup executable..."
Invoke-DotNet @("publish", (Join-Path $PSScriptRoot "Tools\Arcadia.Installer\Arcadia.Installer.csproj"), "-c", "Release", "-r", "win-x64", "--self-contained", "true", "-p:Platform=x64", "-p:Version=$Version", "-p:PayloadPath=$payloadPath", "-p:PublishSingleFile=true", "-p:IncludeNativeLibrariesForSelfExtract=true", "-p:EnableCompressionInSingleFile=true", "-p:DebugType=None", "-p:DebugSymbols=false", "-o", $installerPath, "-v:q")
$setupExe = Join-Path $installerPath "ArcadiaSetup.exe"
if (-not (Test-Path $setupExe)) { throw "ArcadiaSetup.exe was not published." }

New-Item -ItemType Directory -Path $OutputPath -Force | Out-Null
$setupName = "ArcadiaSetup-$Version.exe"
$setupTarget = Join-Path $OutputPath $setupName
Copy-Item -Path $setupExe -Destination $setupTarget -Force
$hash = (Get-FileHash -Path $setupTarget -Algorithm SHA256).Hash.ToLowerInvariant()
Set-Content -Path "$setupTarget.sha256" -Value "$hash  $setupName" -Encoding ascii

Write-Host ""
Write-Host "Installer: $setupTarget"
Write-Host "Checksum:  $setupTarget.sha256"
Write-Host "SHA-256:   $hash"
Write-Host ("Size:      {0:N1} MB" -f ((Get-Item $setupTarget).Length / 1MB))
