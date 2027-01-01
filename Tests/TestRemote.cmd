@echo off
setlocal
set "SBAB_FRAMEWORK=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319"
if not exist "%SBAB_FRAMEWORK%\csc.exe" set "SBAB_FRAMEWORK=%SystemRoot%\Microsoft.NET\Framework\v4.0.30319"
if not exist "%SBAB_FRAMEWORK%\csc.exe" exit /b 1
pushd "%~dp0"
"%SBAB_FRAMEWORK%\csc.exe" /nologo /warnaserror /target:exe /main:SBAB.TestRemote /platform:anycpu /r:System.Drawing.dll /r:System.Windows.Forms.dll /out:TestRemote.exe ..\Source\*.cs TestRemote.cs
if errorlevel 1 (
    popd
    exit /b 1
)
TestRemote.exe
set "SBAB_RESULT=%ERRORLEVEL%"
del /q TestRemote.exe
popd
exit /b %SBAB_RESULT%
