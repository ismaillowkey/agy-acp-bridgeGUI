@echo off
setlocal EnableExtensions

cd /d "%~dp0"
if errorlevel 1 goto :err_cd

REM --- Read version dynamically from src\AgyAcpBridge.csproj ---
set "APP_VERSION=0.0.0"
for /f "usebackq delims=" %%V in (`powershell -NoProfile -ExecutionPolicy Bypass -Command "([xml](Get-Content 'src\AgyAcpBridge.csproj')).Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1"`) do (
    set "APP_VERSION=%%V"
)

:menu
cls
echo ============================================================
echo   Antigravity ACP Bridge v%APP_VERSION% - Build ^& Launcher
echo ============================================================
echo.
echo   [1] Run     - Build and launch application
echo   [2] Publish - Build Release + create NSIS installer
echo                 ^(Output: publish\setupAgyAcpBridge_v%APP_VERSION%_x86.exe^)
echo   [3] Exit
echo.
set "CHOICE="
set /p "CHOICE=Select option [1/2/3]: "

if "%CHOICE%"=="1" goto :do_run
if "%CHOICE%"=="2" goto :do_publish
if "%CHOICE%"=="3" goto :end_ok

echo.
echo [ERROR] Invalid selection: "%CHOICE%"
pause
goto :menu

:do_run
call :ensure_assets
if errorlevel 1 goto :end_fail
echo.
echo [1/2] Building Release project at src\AgyAcpBridge.csproj...
dotnet build "src\AgyAcpBridge.csproj" -c Release
if errorlevel 1 goto :err_build

echo.
echo [2/2] Launching AgyAcpBridge.exe...
if not exist "src\bin\Release\net472\AgyAcpBridge.exe" goto :err_exe_missing
"src\bin\Release\net472\AgyAcpBridge.exe"
if errorlevel 1 goto :err_run
goto :end_ok

:do_publish
call :ensure_assets
if errorlevel 1 goto :end_fail
echo.
echo [1/3] Building Release project at src\AgyAcpBridge.csproj...
dotnet build "src\AgyAcpBridge.csproj" -c Release
if errorlevel 1 goto :err_build

echo.
echo [2/3] Preparing publish\ folder...
if not exist "publish" (
    mkdir "publish"
    if errorlevel 1 goto :err_mkdir_publish
)

echo.
echo [3/3] Locating NSIS ^(makensis.exe^) and building installer...
set "MAKENSIS="
where makensis >nul 2>&1
if errorlevel 1 goto :check_nsis_x86
for /f "delims=" %%A in ('where makensis 2^>nul') do (
    if not defined MAKENSIS set "MAKENSIS=%%A"
)
goto :run_nsis

:check_nsis_x86
if exist "C:\Program Files (x86)\NSIS\makensis.exe" (
    set "MAKENSIS=C:\Program Files (x86)\NSIS\makensis.exe"
    goto :run_nsis
)
if exist "C:\Program Files\NSIS\makensis.exe" (
    set "MAKENSIS=C:\Program Files\NSIS\makensis.exe"
    goto :run_nsis
)
goto :err_no_nsis

:run_nsis
echo [OK] Using NSIS: %MAKENSIS%
"%MAKENSIS%" /DPRODUCT_VERSION="%APP_VERSION%" "installer.nsi"
if errorlevel 1 goto :err_nsis

if not exist "publish\setupAgyAcpBridge_v%APP_VERSION%_x86.exe" goto :err_installer_missing

echo.
echo ============================================================
echo   PUBLISH SUCCEEDED!
echo   Installer: %~dp0publish\setupAgyAcpBridge_v%APP_VERSION%_x86.exe
echo ============================================================
goto :end_ok

:err_cd
echo [ERROR] Failed to change directory to "%~dp0".
goto :end_fail

:ensure_assets
if not exist "src\portable\python\python.exe" (
    echo [INFO] Portable Python missing, downloading Python 3.11.9 Embeddable...
    powershell -NoProfile -ExecutionPolicy Bypass -Command "$ProgressPreference='SilentlyContinue'; New-Item -ItemType Directory -Force 'src\portable\python' | Out-Null; $z=Join-Path $env:TEMP 'py-embed.zip'; Invoke-WebRequest -Uri 'https://www.python.org/ftp/python/3.11.9/python-3.11.9-embed-amd64.zip' -OutFile $z -UseBasicParsing; Expand-Archive -Path $z -DestinationPath 'src\portable\python' -Force; Remove-Item $z -Force -ErrorAction SilentlyContinue"
    if errorlevel 1 exit /b 1
)
if not exist "src\portable\git\cmd\git.exe" (
    echo [INFO] Portable Git missing, downloading latest MinGit...
    powershell -NoProfile -ExecutionPolicy Bypass -Command "$ProgressPreference='SilentlyContinue'; New-Item -ItemType Directory -Force 'src\portable\git' | Out-Null; $r=Invoke-RestMethod -Uri 'https://api.github.com/repos/git-for-windows/git/releases/latest' -Headers @{'User-Agent'='AgyAcpBridge'}; $a=$r.assets | Where-Object {$_.name -match '^MinGit-.*-64-bit\.zip$' -and $_.name -notmatch 'busybox'} | Select-Object -First 1; $z=Join-Path $env:TEMP $a.name; Invoke-WebRequest -Uri $a.browser_download_url -OutFile $z -UseBasicParsing; Expand-Archive -Path $z -DestinationPath 'src\portable\git' -Force; Remove-Item $z -Force -ErrorAction SilentlyContinue"
    if errorlevel 1 exit /b 1
)
if not exist "src\app\bridge.py" (
    echo [INFO] src\app missing, cloning rassyy/agy-acp-bridge...
    "src\portable\git\cmd\git.exe" clone https://github.com/rassyy/agy-acp-bridge "src\app"
    if errorlevel 1 exit /b 1
)
exit /b 0

:err_build
echo [ERROR] dotnet build failed. Check the error messages above.
goto :end_fail

:err_exe_missing
echo [ERROR] File "src\bin\Release\net472\AgyAcpBridge.exe" not found.
goto :end_fail

:err_run
echo [ERROR] Application exited with code %ERRORLEVEL%.
goto :end_fail

:err_mkdir_publish
echo [ERROR] Failed to create "publish" folder.
goto :end_fail

:err_no_nsis
echo [ERROR] NSIS ^(makensis.exe^) not found. Please install NSIS first.
goto :end_fail

:err_nsis
echo [ERROR] NSIS installer compilation failed.
goto :end_fail

:err_installer_missing
echo [ERROR] Output file "publish\setupAgyAcpBridge_v%APP_VERSION%_x86.exe" was not found after build.
goto :end_fail

:end_ok
echo.
pause
exit /b 0

:end_fail
echo.
echo ============================================================
echo   BUILD / EXECUTION FAILED
echo ============================================================
echo.
pause
exit /b 1
