@echo off
setlocal
set "SBAB_FRAMEWORK=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319"
if not exist "%SBAB_FRAMEWORK%\csc.exe" set "SBAB_FRAMEWORK=%SystemRoot%\Microsoft.NET\Framework\v4.0.30319"
if not exist "%SBAB_FRAMEWORK%\csc.exe" (
    echo The .NET Framework C# compiler was not found.
    exit /b 1
)
pushd "%~dp0"
"%SBAB_FRAMEWORK%\csc.exe" /nologo /warnaserror /target:exe /main:SBAB.TestNanoFeatures /platform:anycpu /r:System.Drawing.dll /r:System.Windows.Forms.dll /out:TestNanoFeatures.exe ..\Source\*.cs TestNanoFeatures.cs
if errorlevel 1 (
    popd
    exit /b 1
)
TestNanoFeatures.exe %*
set "SBAB_RESULT=%ERRORLEVEL%"
del /q TestNanoFeatures.exe
popd
exit /b %SBAB_RESULT%
