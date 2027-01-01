@echo off
rem SPDX-License-Identifier: GPL-2.0-or-later
rem Build all three native add-ons in the clean release source snapshot.
setlocal
pushd "%~dp0" || exit /b 1
if /i "%VSCMD_ARG_TGT_ARCH%"=="x64" (
    where cl.exe >nul 2>&1
    if not errorlevel 1 goto build
)
set "VSWHERE=%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe"
set "VSROOT="
if not exist "%VSWHERE%" goto missing
for /f "usebackq delims=" %%I in (`"%VSWHERE%" -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath`) do set "VSROOT=%%I"
if not defined VSROOT goto missing
if not exist "%VSROOT%\Common7\Tools\VsDevCmd.bat" goto missing
call "%VSROOT%\Common7\Tools\VsDevCmd.bat" -arch=x64 -host_arch=x64
if errorlevel 1 goto failed
if /i not "%VSCMD_ARG_TGT_ARCH%"=="x64" goto missing
where cl.exe >nul 2>&1 || goto missing

:build
cd /d "%~dp0" || goto failed
echo Building original effects plug-in...
cl.exe /nologo /LD /MT /EHsc /std:c++17 /O2 /utf-8 Effects_Addon\Legacy_Source\Plugin.cpp /Fo:SBABSpace.obj /Fe:Effects_Addon\SBABSpace.dll /link /MACHINE:X64
if errorlevel 1 goto failed
echo Building expanded effects plug-in...
cl.exe /nologo /LD /MT /EHsc /std:c++17 /O2 /utf-8 Effects_Addon\Source\Plugin.cpp /Fo:SBABSpace19.obj /Fe:Effects_Addon\SBABSpace19.dll /link /MACHINE:X64
if errorlevel 1 goto failed
echo Building limiter plug-in...
cl.exe /nologo /LD /MT /EHsc /std:c++17 /O2 /utf-8 Limiter_Addon\Source\Plugin.cpp /Fo:SBABLimiter08.obj /Fe:Limiter_Addon\SBABLimiter08.dll /link /MACHINE:X64 advapi32.lib
if errorlevel 1 goto failed
if not exist "Effects_Addon\SBABSpace.dll" goto failed
if not exist "Effects_Addon\SBABSpace19.dll" goto failed
if not exist "Limiter_Addon\SBABLimiter08.dll" goto failed
>Native_Build_Info.txt echo MSVC x64, VCToolsVersion=%VCToolsVersion%, WindowsSDKVersion=%WindowsSDKVersion%
if errorlevel 1 goto failed
popd
exit /b 0

:missing
echo Neither Zig nor usable Visual Studio x64 C++ tools were found.
echo In Visual Studio Installer, install or modify Desktop development with C++.
echo Include the MSVC x64/x86 tools and Windows SDK, then run Build_Release.cmd again.
echo Alternatively run from the x64 Native Tools Command Prompt for VS.
goto failed

:failed
echo Native MSVC build failed. No finished portable release will be created.
popd
exit /b 1
