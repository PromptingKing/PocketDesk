@echo off
rem Compila PocketDesk.exe con el compilador incluido en Windows (sin instalar nada).
setlocal enabledelayedexpansion
cd /d "%~dp0"
set OUT=%~1
if "%OUT%"=="" set OUT=..\PocketDesk.exe
set SK=
for /d %%d in (src\skills\*) do set SK=!SK! /res:%%d\SKILL.md,skill.%%~nxd
"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:winexe /platform:x64 /optimize+ /codepage:65001 ^
 /out:"%OUT%" /win32icon:src\pocketdesk.ico /win32manifest:src\app.manifest ^
 /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Web.Extensions.dll ^
 /r:lib\Microsoft.Web.WebView2.Core.dll /r:lib\Microsoft.Web.WebView2.WinForms.dll ^
 /res:src\ui.html,ui.html /res:lib\Microsoft.Web.WebView2.Core.dll,Microsoft.Web.WebView2.Core.dll ^
 /res:lib\Microsoft.Web.WebView2.WinForms.dll,Microsoft.Web.WebView2.WinForms.dll /res:lib\WebView2Loader.dll,WebView2Loader.dll ^
 /res:src\skills\plugin.json,plugin.json %SK% ^
 src\Program.cs
