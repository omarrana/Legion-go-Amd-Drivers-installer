@echo off
setlocal
cd /d "%~dp0"
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" (echo .NET Framework compiler not found: %CSC% & pause & exit /b 1)
echo Building the GUI, one moment ...
"%CSC%" /nologo /target:winexe /platform:x64 /optimize+ /out:eGPUDisplayFix.exe /win32manifest:eGPUDisplayFix.manifest /reference:System.dll /reference:System.Core.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll /reference:System.Management.dll eGPUDisplayFix.cs
if errorlevel 1 (echo eGPU helper build failed. & pause & exit /b 1)
"%CSC%" /nologo /target:winexe /platform:x64 /optimize+ /out:LegionGo2-Installer.exe /win32manifest:app.manifest /win32icon:app.ico /resource:Install-LegionGo2-From-Installer.ps1,Installer.ps1 /resource:eGPUDisplayFix.exe,EGpuDisplayFix.exe /resource:logo.png,ControlCenterLogo.png /reference:System.dll /reference:System.Core.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll /reference:System.Management.dll /reference:System.Web.Extensions.dll Program.cs AmdReleasePicker.cs Updates.cs AssemblyInfo.cs DisplayFixManager.cs
if errorlevel 1 (echo. & echo BUILD FAILED - send me the messages above. & pause & exit /b 1)
start "" "%~dp0LegionGo2-Installer.exe"
