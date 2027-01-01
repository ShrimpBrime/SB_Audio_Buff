@echo off
setlocal
set "CSC=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%SystemRoot%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "%CSC%" exit /b 1
set "TESTEXE=%TEMP%\SBAB_StereoTest_%RANDOM%_%RANDOM%.exe"
pushd "%~dp0"
"%CSC%" /nologo /warnaserror /target:exe /out:"%TESTEXE%" TestStereo.cs ..\Source\ApoConfig.cs ..\Source\LimiterTelemetry.cs ..\Source\Profiles.cs ..\Source\OutputTunings.cs ..\Source\TuningHistory.cs
if errorlevel 1 (
    popd
    exit /b 1
)
"%TESTEXE%" %*
set "RESULT=%ERRORLEVEL%"
del "%TESTEXE%"
popd
exit /b %RESULT%
