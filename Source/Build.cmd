@echo off
setlocal
set "SBAB_FRAMEWORK=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319"
if not exist "%SBAB_FRAMEWORK%\csc.exe" set "SBAB_FRAMEWORK=%SystemRoot%\Microsoft.NET\Framework\v4.0.30319"
if not exist "%SBAB_FRAMEWORK%\csc.exe" (
    echo The .NET Framework C# compiler was not found.
    exit /b 1
)
pushd "%~dp0"
"%SBAB_FRAMEWORK%\csc.exe" /nologo /warnaserror /target:winexe /platform:anycpu /optimize+ /win32manifest:SBAB.manifest /win32icon:SBAB.ico /resource:SBAB.ico,SBAB.ico /resource:PhoneReceiver.html,SBAB.PhoneReceiver.html /resource:UserGuide.txt,SBAB.UserGuide.txt /resource:..\LICENSE_NOTICE.txt,SBAB.LicenseNotice.txt /resource:..\THIRD_PARTY_NOTICES.txt,SBAB.ThirdPartyNotices.txt /resource:..\PRIVACY.txt,SBAB.Privacy.txt /resource:..\DISCLAIMER.txt,SBAB.Disclaimer.txt /resource:..\GPL-2.0-COPYING.txt,SBAB.GPL2.txt /r:System.Drawing.dll /r:System.Windows.Forms.dll /out:..\SBAB.exe *.cs
set "SBAB_RESULT=%ERRORLEVEL%"
if not "%SBAB_RESULT%"=="0" goto done
if not exist "..\Effects_Addon\SBABSpace19.dll" (
    echo Building the optional expanded-effects plug-in...
    call "..\Effects_Addon\Build.cmd"
    if errorlevel 1 echo SBAB.exe built successfully; build the new effects DLL separately when C++ tools are available.
)
:done
popd
exit /b %SBAB_RESULT%
