$ErrorActionPreference = "Stop"

$repoRoot = Split-Path -Parent $PSScriptRoot
$propsPath = Join-Path $repoRoot "Directory.Build.props"
if (-not (Test-Path $propsPath)) {
    throw "Directory.Build.props not found at: $propsPath"
}

[xml]$propsXml = Get-Content -Path $propsPath -Encoding UTF8
$version = ($propsXml.Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1).Trim()
if ([string]::IsNullOrWhiteSpace($version)) {
    throw "Version property could not be parsed from Directory.Build.props"
}

$publishDir = Join-Path $repoRoot "publish\win-x64"
$distDir = Join-Path $repoRoot "dist"
$csprojPath = Join-Path $repoRoot "src\BrightMerge.App\BrightMerge.App.csproj"

if (Test-Path $publishDir) {
    Remove-Item -Path $publishDir -Recurse -Force
}
New-Item -ItemType Directory -Path $publishDir -Force | Out-Null
New-Item -ItemType Directory -Path $distDir -Force | Out-Null

Write-Host "Publishing BrightMerge v$version (win-x64 self-contained)..."
dotnet publish $csprojPath `
    -c Release `
    -r win-x64 `
    --self-contained true `
    -p:PublishSingleFile=true `
    -p:EnableCompressionInSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:DebugType=None `
    -p:DebugSymbols=false `
    -o $publishDir

if ($LASTEXITCODE -ne 0) {
    throw "dotnet publish failed with exit code $LASTEXITCODE"
}

$readmeSource = Join-Path $repoRoot "README.txt"
$changelogSource = Join-Path $repoRoot "CHANGELOG.txt"
if (Test-Path $readmeSource) {
    Copy-Item -Path $readmeSource -Destination (Join-Path $publishDir "README.txt") -Force
}
if (Test-Path $changelogSource) {
    Copy-Item -Path $changelogSource -Destination (Join-Path $publishDir "CHANGELOG.txt") -Force
}

$exePath = Join-Path $publishDir "BrightMerge.exe"
if (-not (Test-Path $exePath)) {
    throw "Expected executable not found at: $exePath"
}

$versionInfo = (Get-Item $exePath).VersionInfo
Write-Host "Executable: $exePath"
Write-Host "FileVersion: $($versionInfo.FileVersion)"
Write-Host "ProductVersion: $($versionInfo.ProductVersion)"

if ($versionInfo.ProductVersion -ne $version) {
    throw "ProductVersion mismatch. Expected '$version', actual '$($versionInfo.ProductVersion)'."
}

$rootExePath = Join-Path $repoRoot "BrightMerge.exe"
Copy-Item -Path $exePath -Destination $rootExePath -Force
$rootExeItem = Get-Item $rootExePath
$rootExeMB = [math]::Round($rootExeItem.Length / 1MB, 2)
Write-Host "Root executable updated: $rootExePath ($rootExeMB MB / $($rootExeItem.Length) bytes)"
if ($rootExeItem.Length -ge 104857600) {
    throw "Root BrightMerge.exe is $rootExeMB MB (>= 100 MB), which exceeds GitHub's 100 MB file size limit."
}

$zipName = "BrightMerge_v$($version)_win-x64.zip"
$zipPath = Join-Path $distDir $zipName
if (Test-Path $zipPath) {
    Remove-Item -Path $zipPath -Force
}

Compress-Archive -Path (Join-Path $publishDir "*") -DestinationPath $zipPath -Force
Write-Host "Created ZIP package: $zipPath"
