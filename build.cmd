@echo off
rem Builds dist\ScrollDesktops.exe with the C# compiler built into Windows.
setlocal
cd /d "%~dp0"
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist dist mkdir dist
"%CSC%" /nologo /codepage:65001 /target:winexe /optimize+ /out:dist\ScrollDesktops.exe ^
  /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll ^
  app\ScrollDesktops.cs
if errorlevel 1 exit /b 1
echo Built dist\ScrollDesktops.exe
