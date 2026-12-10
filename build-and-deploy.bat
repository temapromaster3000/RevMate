@echo off
chcp 65001 >nul
setlocal enabledelayedexpansion
cd /d "%~dp0"

rem VS Code C# Dev Kit injects these variables into its terminal; they break dotnet build.
set "CustomAfterMicrosoftCommonTargets="
set "CustomAfterMicrosoftCommonCrossTargetingTargets="
set "EnableProjectDataOnBuild=false"
set "EnableProjectDataInProjectFolder=false"

echo ==========================================
echo RevMate - Build and Deploy
echo ==========================================
echo.

set "SOLUTION=build\RevMate.sln"
set "ADDIN_NAME=RevMate.addin"
set "DLL_NAME=RevMate.dll"
set "PLUGIN_DIR=%APPDATA%\RevMate"

rem Optional per-user .NET 10 SDK installed by dotnet-install.ps1.
set "DOTNET=dotnet"
if exist "%LOCALAPPDATA%\Microsoft\dotnet10\dotnet.exe" set "DOTNET=%LOCALAPPDATA%\Microsoft\dotnet10\dotnet.exe"

if not exist "%SOLUTION%" (
    echo [ERROR] Solution not found: %SOLUTION%
    pause
    exit /b 1
)

call :BuildVersion 2021 R21
call :BuildVersion 2022 R22
call :BuildVersion 2023 R23
call :BuildVersion 2024 R24
call :BuildVersion 2025 R25
call :BuildVersion 2026 R26
call :BuildVersion 2027 R27

call :PublishMcp
if errorlevel 1 exit /b 1

echo.
echo Deploying to installed Revit versions...
if not exist "%PLUGIN_DIR%" mkdir "%PLUGIN_DIR%"

call :DeployVersion 2021 R21
call :DeployVersion 2022 R22
call :DeployVersion 2023 R23
call :DeployVersion 2024 R24
call :DeployVersion 2025 R25
call :DeployVersion 2026 R26
call :DeployVersion 2027 R27

echo.
echo ==========================================
echo [SUCCESS] Build and deploy completed
echo ==========================================
echo.
echo Plugin files: %PLUGIN_DIR%
echo Addin manifests: %%APPDATA%%\Autodesk\Revit\Addins\{Year}
echo.
pause
exit /b 0

:BuildVersion
set "YEAR=%~1"
set "CONFIG=%~2"
set "ADDIN_DIR=%APPDATA%\Autodesk\Revit\Addins\%YEAR%"

if not exist "%ADDIN_DIR%" (
    echo [SKIP] Revit %YEAR% is not installed
    goto :eof
)

if "%CONFIG%"=="R27" (
    "%DOTNET%" --list-sdks 2>nul | findstr /B /R "10\." >nul
    if errorlevel 1 (
        echo [SKIP] .NET SDK 10 is required for Revit 2027. Install it and run again.
        goto :eof
    )
)

echo [BUILD] Revit %YEAR% (Debug.%CONFIG%)...
"%DOTNET%" build "%SOLUTION%" -c Debug.%CONFIG% --verbosity quiet
if errorlevel 1 (
    echo [ERROR] Build for Revit %YEAR% failed!
    pause
    exit /b 1
)
echo [OK] Revit %YEAR% build successful
echo.
goto :eof

:PublishMcp
set "MCP_TEMP=%TEMP%\RevMate.McpPublish"
set "MCP_TARGET=%LOCALAPPDATA%\RevMate\Mcp"

echo [PUBLISH] MCP server (self-contained win-x64, one file)...
if exist "%MCP_TEMP%" rd /s /q "%MCP_TEMP%"
"%DOTNET%" publish "src\RevMate.McpServer\RevMate.McpServer.csproj" -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=None -o "%MCP_TEMP%" --verbosity quiet
if errorlevel 1 (
    echo [ERROR] MCP server publish failed!
    pause
    exit /b 1
)

if not exist "%MCP_TARGET%" mkdir "%MCP_TARGET%"
copy /Y "%MCP_TEMP%\RevMate.McpServer.exe" "%MCP_TARGET%\RevMate.McpServer.exe" >nul 2>nul
if errorlevel 1 (
    rem Запущенный MCP-клиент держит exe; переименовать его можно, удалить — нет.
    if exist "%MCP_TARGET%\RevMate.McpServer.exe" (
        if exist "%MCP_TARGET%\RevMate.McpServer.exe.old" del /f /q "%MCP_TARGET%\RevMate.McpServer.exe.old" >nul 2>nul
        move /Y "%MCP_TARGET%\RevMate.McpServer.exe" "%MCP_TARGET%\RevMate.McpServer.exe.old" >nul
        copy /Y "%MCP_TEMP%\RevMate.McpServer.exe" "%MCP_TARGET%\RevMate.McpServer.exe" >nul
    )
)
if errorlevel 1 (
    echo [ERROR] Could not copy MCP server to %MCP_TARGET%
    echo Close MCP clients and run build-and-deploy.bat again.
    pause
    exit /b 1
)
del /f /q "%MCP_TARGET%\RevMate.McpServer.exe.old" >nul 2>nul
rd /s /q "%MCP_TEMP%"
echo [OK] MCP server deployed to %MCP_TARGET%
echo Restart MCP clients so they start the new server.
echo.
goto :eof

:DeployVersion
set "YEAR=%~1"
set "CONFIG=%~2"
set "SOURCE_DIR=bin\Debug.%CONFIG%\%YEAR%"
set "TARGET_DIR=%PLUGIN_DIR%\%YEAR%"
set "ADDIN_DIR=%APPDATA%\Autodesk\Revit\Addins\%YEAR%"

if not exist "%ADDIN_DIR%" (
    echo [SKIP] Revit %YEAR% is not installed
    goto :eof
)

if not exist "%SOURCE_DIR%\%DLL_NAME%" (
    echo [SKIP] Build output not found: %SOURCE_DIR%
    goto :eof
)

if not exist "%TARGET_DIR%" mkdir "%TARGET_DIR%"
copy /Y "%SOURCE_DIR%\*.dll" "%TARGET_DIR%\" >nul
copy /Y "%SOURCE_DIR%\*.pdb" "%TARGET_DIR%\" >nul 2>nul

call :WriteAddin "%ADDIN_DIR%\%ADDIN_NAME%" "%TARGET_DIR%\%DLL_NAME%"
echo [OK] Revit %YEAR% deployed to %TARGET_DIR%
goto :eof

:WriteAddin
echo ^<?xml version="1.0" encoding="utf-8"?^> > "%~1"
echo ^<RevitAddIns^> >> "%~1"
echo ^<AddIn Type="Application"^> >> "%~1"
echo ^<Name^>RevMate^</Name^> >> "%~1"
echo ^<Assembly^>%~2^</Assembly^> >> "%~1"
echo ^<AddInId^>86E4FB1A-79AD-4796-B597-9299AED5D923^</AddInId^> >> "%~1"
echo ^<FullClassName^>RevMate.Revit.App^</FullClassName^> >> "%~1"
echo ^<VendorId^>TEMAPROMASTER3000^</VendorId^> >> "%~1"
echo ^<VendorDescription^>Tema Revitchik^</VendorDescription^> >> "%~1"
echo ^</AddIn^> >> "%~1"
echo ^</RevitAddIns^> >> "%~1"
goto :eof
