@echo off
rem Builds bin\BawsaqOffline.dll from src\BawsaqOffline.cs with the .NET Framework 4 C# compiler
rem that ships with Windows. These are the same compiler and options used for the released DLL.
rem
rem Usage: build.bat "C:\Path\To\Folder\That\Contains\ScriptHookVDotNet3.dll"
rem        (for example your Grand Theft Auto V folder, or an extracted Script Hook V .NET release)
setlocal
if "%~1"=="" goto usage
if not exist "%~1\ScriptHookVDotNet3.dll" (
  echo ScriptHookVDotNet3.dll not found in "%~1"
  exit /b 1
)
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" (
  echo C# compiler not found: %CSC%
  echo Install or enable Microsoft .NET Framework 4.8.
  exit /b 1
)
cd /d "%~dp0"
if not exist bin mkdir bin
"%CSC%" -nologo -target:library -optimize+ -platform:x64 -langversion:5 -warn:4 ^
  -r:"%~1\ScriptHookVDotNet3.dll" -r:System.Windows.Forms.dll -r:System.Drawing.dll ^
  -out:bin\BawsaqOffline.dll src\BawsaqOffline.cs
if errorlevel 1 exit /b 1
echo Built: %~dp0bin\BawsaqOffline.dll
exit /b 0

:usage
echo Usage: build.bat "C:\Path\To\Folder\That\Contains\ScriptHookVDotNet3.dll"
exit /b 1
