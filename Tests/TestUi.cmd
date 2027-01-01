@echo off
setlocal
set "SBAB_FRAMEWORK=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319"
if not exist "%SBAB_FRAMEWORK%\csc.exe" set "SBAB_FRAMEWORK=%SystemRoot%\Microsoft.NET\Framework\v4.0.30319"
if not exist "%SBAB_FRAMEWORK%\csc.exe" (
    echo The .NET Framework C# compiler was not found.
    exit /b 1
)
pushd "%~dp0"
"%SBAB_FRAMEWORK%\csc.exe" /nologo /warnaserror /target:exe /main:SBAB.UiSmokeTest /platform:anycpu /r:System.Drawing.dll /r:System.Windows.Forms.dll /resource:..\Source\UserGuide.txt,SBAB.UserGuide.txt /resource:..\LICENSE_NOTICE.txt,SBAB.LicenseNotice.txt /resource:..\THIRD_PARTY_NOTICES.txt,SBAB.ThirdPartyNotices.txt /resource:..\PRIVACY.txt,SBAB.Privacy.txt /resource:..\DISCLAIMER.txt,SBAB.Disclaimer.txt /resource:..\GPL-2.0-COPYING.txt,SBAB.GPL2.txt /resource:..\Source\PhoneReceiver.html,SBAB.PhoneReceiver.html /out:TestUi.exe ..\Source\*.cs TestUi.cs
if errorlevel 1 (
    popd
    exit /b 1
)
TestUi.exe
set "SBAB_RESULT=%ERRORLEVEL%"
del /q TestUi.exe
popd
exit /b %SBAB_RESULT%
