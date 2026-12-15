@echo off
setlocal EnableExtensions

set "SCRIPT_DIR=%~dp0"
for %%I in ("%SCRIPT_DIR%..") do set "REPO_ROOT=%%~fI"
set "PROPS_PATH=%REPO_ROOT%\Directory.Build.props"
set "SLN_PATH=%REPO_ROOT%\BrightMerge.sln"
set "APP_CSPROJ=%REPO_ROOT%\src\BrightMerge.App\BrightMerge.App.csproj"
set "ISS_PATH=%REPO_ROOT%\installer\BrightMerge.iss"
set "PUBLISH_DIR=%REPO_ROOT%\publish\win-x64"
set "DIST_DIR=%REPO_ROOT%\dist"

if not exist "%PROPS_PATH%" (
    echo [ERROR] Directory.Build.props not found: "%PROPS_PATH%"
    exit /b 1
)

set "BRIGHTMERGE_PROPS_PATH=%PROPS_PATH%"
set "VERSION="
for /f "usebackq delims=" %%V in (`powershell -NoProfile -Command "$x = [xml](Get-Content -LiteralPath $env:BRIGHTMERGE_PROPS_PATH -Encoding UTF8); ($x.Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1).Trim()"`) do (
    set "VERSION=%%V"
)

if not defined VERSION (
    echo [ERROR] Could not parse Version from Directory.Build.props.
    exit /b 1
)

echo ============================================================
echo BrightMerge Release Build (v%VERSION% / win-x64)
echo ============================================================

echo [1/5] Running unit tests...
dotnet test "%SLN_PATH%" -c Release
if errorlevel 1 (
    echo [ERROR] Unit tests failed.
    exit /b 1
)

echo [2/5] Publishing self-contained win-x64 single-file executable...
if exist "%PUBLISH_DIR%" (
    rmdir /s /q "%PUBLISH_DIR%"
    if errorlevel 1 (
        echo [ERROR] Failed to clean publish directory: "%PUBLISH_DIR%"
        exit /b 1
    )
)
if not exist "%DIST_DIR%" (
    mkdir "%DIST_DIR%"
    if errorlevel 1 (
        echo [ERROR] Failed to create dist directory: "%DIST_DIR%"
        exit /b 1
    )
)

dotnet publish "%APP_CSPROJ%" -c Release -p:PublishProfile=win-x64 -o "%PUBLISH_DIR%"
if errorlevel 1 (
    echo [ERROR] dotnet publish failed.
    exit /b 1
)

if exist "%REPO_ROOT%\README.txt" (
    copy /y "%REPO_ROOT%\README.txt" "%PUBLISH_DIR%\README.txt" >nul
)
if exist "%REPO_ROOT%\CHANGELOG.txt" (
    copy /y "%REPO_ROOT%\CHANGELOG.txt" "%PUBLISH_DIR%\CHANGELOG.txt" >nul
)

set "EXE_PATH=%PUBLISH_DIR%\BrightMerge.exe"
if not exist "%EXE_PATH%" (
    echo [ERROR] Expected executable not found: "%EXE_PATH%"
    exit /b 1
)

echo [3/5] Verifying executable VersionInfo...
set "BRIGHTMERGE_EXE_PATH=%EXE_PATH%"
set "BRIGHTMERGE_EXPECTED_VERSION=%VERSION%"
powershell -NoProfile -Command "$vi = (Get-Item -LiteralPath $env:BRIGHTMERGE_EXE_PATH).VersionInfo; Write-Host ('FileVersion: ' + $vi.FileVersion); Write-Host ('ProductVersion: ' + $vi.ProductVersion); if ($vi.ProductVersion -ne $env:BRIGHTMERGE_EXPECTED_VERSION) { throw ('ProductVersion mismatch: expected ' + $env:BRIGHTMERGE_EXPECTED_VERSION + ', actual ' + $vi.ProductVersion) }"
if errorlevel 1 (
    echo [ERROR] Executable VersionInfo verification failed.
    exit /b 1
)

echo [4/5] Creating portable ZIP package...
set "ZIP_PATH=%DIST_DIR%\BrightMerge_Portable_v%VERSION%_win-x64.zip"
if exist "%ZIP_PATH%" del /f /q "%ZIP_PATH%"
tar.exe -a -c -f "%ZIP_PATH%" -C "%PUBLISH_DIR%" .
if errorlevel 1 (
    echo [ERROR] Failed to create portable ZIP package.
    exit /b 1
)
if not exist "%ZIP_PATH%" (
    echo [ERROR] Portable ZIP package was not created: "%ZIP_PATH%"
    exit /b 1
)

echo [5/5] Building Inno Setup installer...
set "ISCC_EXE="
for /f "delims=" %%P in ('where iscc.exe 2^>nul') do if not defined ISCC_EXE set "ISCC_EXE=%%P"
if not defined ISCC_EXE if exist "%LOCALAPPDATA%\Programs\Inno Setup 6\ISCC.exe" set "ISCC_EXE=%LOCALAPPDATA%\Programs\Inno Setup 6\ISCC.exe"
if not defined ISCC_EXE if exist "C:\Program Files (x86)\Inno Setup 6\ISCC.exe" set "ISCC_EXE=C:\Program Files (x86)\Inno Setup 6\ISCC.exe"
if not defined ISCC_EXE if exist "C:\Program Files\Inno Setup 6\ISCC.exe" set "ISCC_EXE=C:\Program Files\Inno Setup 6\ISCC.exe"
if not defined ISCC_EXE (
    echo [ERROR] Inno Setup 6 compiler ISCC.exe not found. Install JRSoftware.InnoSetup.
    exit /b 1
)

"%ISCC_EXE%" "/DMyAppVersion=%VERSION%" "%ISS_PATH%"
if errorlevel 1 (
    echo [ERROR] Inno Setup build failed.
    exit /b 1
)

set "SETUP_PATH=%DIST_DIR%\BrightMerge_Setup_v%VERSION%_win-x64.exe"
if not exist "%SETUP_PATH%" (
    echo [ERROR] Expected installer not found: "%SETUP_PATH%"
    exit /b 1
)

echo ============================================================
echo Build complete!
echo - Portable ZIP : %ZIP_PATH%
echo - Setup EXE    : %SETUP_PATH%
echo ============================================================
exit /b 0
