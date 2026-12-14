@echo off
rem Compiles libzpaq and the diagnostic's bridge to it into a static library, zpaq.lib, which the diagnostic links in
rem (#4907). Usage: build.cmd <output folder>. Needs Visual Studio's C++ tools, found by vswhere.
rem No path is echoed inside parentheses: Program Files (x86) would close them.
setlocal
set "out=%~1"
if "%out%"=="" goto :usage
set "vswhere=%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe"
if not exist "%vswhere%" goto :novswhere
set "vs="
for /f "usebackq tokens=*" %%i in (`"%vswhere%" -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath`) do set "vs=%%i"
if not defined vs goto :novs
call "%vs%\VC\Auxiliary\Build\vcvars64.bat" >nul || exit /b 1
if not exist "%out%" mkdir "%out%" || exit /b 1
cl /nologo /c /O2 /EHsc /MT /DNDEBUG /W0 /Fo"%out%\\" "%~dp0libzpaq.cpp" "%~dp0ZpaqBridge.cpp" || exit /b 1
lib /nologo /out:"%out%\zpaq.lib" "%out%\libzpaq.obj" "%out%\ZpaqBridge.obj" || exit /b 1
exit /b 0

:usage
echo Usage: build.cmd ^<output folder^> 1>&2
exit /b 2

:novswhere
echo vswhere was not found: %vswhere% 1>&2
exit /b 1

:novs
echo No Visual Studio with the C++ tools was found. 1>&2
exit /b 1
