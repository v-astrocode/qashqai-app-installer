@echo off
setlocal
pushd "%~dp0" || exit /b 1
set "kit=%ProgramFiles(x86)%\Windows Kits\10\UnionMetadata"
if not defined ProgramFiles(x86) set "kit=%ProgramFiles%\Windows Kits\10\UnionMetadata"
set "metadata="
for /d %%V in ("%kit%\10.*") do if exist "%%~fV\Windows.winmd" set "metadata=%%~fV\Windows.winmd"
if not defined metadata (
  echo Windows 10 or 11 SDK required for building.
  exit /b 1
)
set "gac=%SystemRoot%\Microsoft.NET\assembly\GAC_MSIL"
for %%C in (System.Runtime System.Runtime.WindowsRuntime System.Runtime.InteropServices.WindowsRuntime System.Collections) do (
  for /d %%D in ("%gac%\%%C\v4.0_*") do set "%%C=%%~fD\%%C.dll"
)
set "res=/resource:assets\app.ico,Qashqai.app.ico /resource:assets\logo.png,Qashqai.logo.png"
set "res=%res% /resource:embedded/store/catalog.json,files/store/catalog.json /resource:embedded/store/apks/AdbEnabler.apk,files/store/apks/AdbEnabler.apk"
set "res=%res% /resource:embedded/store/certs/server.crt,files/store/certs/server.crt /resource:embedded/store/certs/server.key,files/store/certs/server.key"
set "res=%res% /resource:usb-certificates/Autoboot_VerityCert,files/usb/Autoboot_VerityCert"
set "res=%res% /resource:usb-certificates/cert/com.szlanyou.usercenter/stair.cer,files/usb/cert/com.szlanyou.usercenter/stair.cer"
set "res=%res% /resource:usb-certificates/cert/com.szlanyou.usercenter/second.cer,files/usb/cert/com.szlanyou.usercenter/second.cer"
set "res=%res% /resource:NaviBridge.apk,files/NaviBridge.apk /resource:embedded/swc/swc_bridge.sh,files/swc/swc_bridge.sh /resource:embedded/swc/listenshell.sh.orig,files/swc/listenshell.sh.orig"
for %%f in (adb.exe AdbWinApi.dll AdbWinUsbApi.dll libwinpthread-1.dll NOTICE.txt source.properties) do call set "res=%%res%% /resource:embedded/platform-tools/%%f,files/platform-tools/%%f"
set "target=/target:winexe /out:QashqaiAppInstaller.exe /win32icon:assets\app.ico /win32manifest:assets\app.manifest"
set "tests="
if /i "%~1"=="test" (
  set "target=/target:exe /main:Qashqai.Checks"
  set "tests=tests\Checks.cs"
  set "checkexe=%TEMP%\QashqaiChecks-%RANDOM%-%RANDOM%.exe"
)
if defined tests set target=%target% /out:"%checkexe%"
"%SystemRoot%\Microsoft.NET\Framework\v4.0.30319\csc.exe" /nologo %target% %res% /platform:anycpu /optimize+ /warnaserror+ /codepage:65001 /r:"%metadata%" /r:"%System.Runtime%" /r:"%System.Runtime.WindowsRuntime%" /r:"%System.Runtime.InteropServices.WindowsRuntime%" /r:"%System.Collections%" /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.IO.Compression.dll /r:System.ServiceProcess.dll /r:System.Security.dll src\*.cs %tests%
set "result=%errorlevel%"
if not defined tests goto finish
if not "%result%"=="0" goto finish
"%checkexe%"
set "result=%errorlevel%"
del "%checkexe%"
:finish
popd
exit /b %result%
