@echo off
setlocal
set "SBAB_FX_DIR=%~dp0"
set "SBAB_WORK=%TEMP%\SBABSpace19_%RANDOM%_%RANDOM%"
mkdir "%SBAB_WORK%" || exit /b 1
pushd "%SBAB_WORK%" || exit /b 1
if /i "%VSCMD_ARG_TGT_ARCH%"=="x64" goto msvc
set "VSWHERE=%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe"
set "VSROOT="
if exist "%VSWHERE%" for /f "usebackq delims=" %%I in (`"%VSWHERE%" -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath`) do set "VSROOT=%%I"
if not defined VSROOT goto try_zig
call "%VSROOT%\Common7\Tools\VsDevCmd.bat" -arch=x64 -host_arch=x64
if errorlevel 1 goto try_zig
:msvc
cd /d "%SBAB_WORK%"
where cl.exe >nul 2>&1
if errorlevel 1 goto try_zig
cl.exe /nologo /LD /MT /EHsc /std:c++17 /O2 /utf-8 "%SBAB_FX_DIR%Source\Plugin.cpp" /Fe:SBABSpace19.dll
if not errorlevel 1 goto good
echo Visual Studio build failed. Trying Zig if available.
:try_zig
cd /d "%SBAB_WORK%"
where zig.exe >nul 2>&1
if errorlevel 1 goto missing
zig.exe c++ -target x86_64-windows-gnu -std=c++17 -O3 -shared -s "%SBAB_FX_DIR%Source\Plugin.cpp" -o SBABSpace19.dll
if errorlevel 1 goto failed
:good
if not exist SBABSpace19.dll goto failed
copy /y SBABSpace19.dll "%SBAB_FX_DIR%SBABSpace19.dll" >nul
if errorlevel 1 goto failed
echo Built SBABSpace19.dll. Copy it into Equalizer APO\VSTPlugins alongside SBABSpace.dll.
set "RESULT=0"
goto cleanup
:missing
echo New effects require Visual Studio 2022 C++ x64 tools or Zig on PATH.
:failed
echo The expanded effects DLL could not be built. The original effects are unaffected.
set "RESULT=1"
:cleanup
popd
rmdir /s /q "%SBAB_WORK%"
exit /b %RESULT%
