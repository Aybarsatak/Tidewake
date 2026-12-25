@echo off
rem Rebuilds Tidewake.exe from the source in this folder, using the C# compiler that comes with Windows.
cd /d "%~dp0"
"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /platform:x64 /target:winexe /win32icon:src\tidewake.ico /out:Tidewake.exe /r:System.Web.Extensions.dll /r:System.Security.dll /r:System.IO.Compression.dll /r:Microsoft.Web.WebView2.Core.dll /r:Microsoft.Web.WebView2.WinForms.dll src\Core.cs src\Overlay.cs src\Keys.cs src\Leave.cs src\Macros.cs src\Theme.cs src\FlagList.cs src\Update.cs src\ServerRegion.cs src\Tint.cs src\Version.cs src\Main.cs
if errorlevel 1 (echo Build failed.) else (echo Built Tidewake.exe)
pause
