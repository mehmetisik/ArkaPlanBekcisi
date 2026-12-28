@echo off
setlocal
cd /d "%~dp0"
set SURUM=2.43
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
set REFS=/r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Security.dll /r:System.ServiceProcess.dll /r:System.Management.dll /r:System.Web.Extensions.dll /r:Microsoft.CSharp.dll /r:System.IO.Compression.dll
rem Kilavuz ve kaynak kodu exe'nin icine gomulur (Hakkinda - Gelistirme)
set RES=/resource:AGENTS.md,AGENTS.md /resource:DERLE.bat,DERLE.bat /resource:test\Test.cs,test/Test.cs /resource:test\Test18.cs,test/Test18.cs /resource:test\Test19.cs,test/Test19.cs /resource:test\Test21.cs,test/Test21.cs /resource:test\Test22.cs,test/Test22.cs /resource:test\Test24.cs,test/Test24.cs /resource:test\Test25.cs,test/Test25.cs /resource:test\Test26.cs,test/Test26.cs /resource:test\Test27.cs,test/Test27.cs /resource:test\Test28.cs,test/Test28.cs /resource:test\Test29.cs,test/Test29.cs /resource:test\Test30.cs,test/Test30.cs /resource:test\Test31.cs,test/Test31.cs /resource:test\Test32.cs,test/Test32.cs /resource:test\Test33.cs,test/Test33.cs /resource:test\Test34.cs,test/Test34.cs /resource:test\Test35.cs,test/Test35.cs /resource:test\Test36.cs,test/Test36.cs /resource:test\Test37.cs,test/Test37.cs /resource:test\Test38.cs,test/Test38.cs /resource:test\Test39.cs,test/Test39.cs /resource:test\Test40.cs,test/Test40.cs /resource:test\Test41.cs,test/Test41.cs /resource:test\Test42.cs,test/Test42.cs /resource:test\Test43.cs,test/Test43.cs /resource:test\Test44.cs,test/Test44.cs /resource:test\Test45.cs,test/Test45.cs /resource:test\Test46.cs,test/Test46.cs /resource:test\Test47.cs,test/Test47.cs /resource:yayinci\Yayinci.cs,yayinci/Yayinci.cs /resource:src\simge.ico,src/simge.ico /resource:src\uretici.gz,src/uretici.gz /resource:src\telefon.zip,src/telefon.zip
for %%f in (src\*.cs) do call set RES=%%RES%% /resource:%%f,src/%%~nxf
if not exist Program mkdir Program
"%CSC%" /nologo /codepage:65001 /optimize+ /target:winexe /win32icon:src\simge.ico /platform:x64 %REFS% %RES% /out:Program\ArkaPlanBekcisi-%SURUM%.exe src\*.cs || exit /b 1
rem Bekci Yayinci: izlenecek bilgisayarda acilan kucuk program (yalnizca izleme, komut almaz)
"%CSC%" /nologo /codepage:65001 /optimize+ /target:winexe /win32icon:src\simge.ico /platform:x64 %REFS% /out:Program\BekciYayinci-%SURUM%.exe yayinci\*.cs src\Uzak.cs src\Olcum.cs src\Ag.cs src\DiskIzle.cs src\Toplam.cs src\Donanim.cs || exit /b 1
"%CSC%" /nologo /codepage:65001 /platform:x64 /main:Test %REFS% %RES% /out:test\Test.exe src\*.cs test\*.cs || exit /b 1
if "%~1"=="/testsiz" exit /b 0
set SHOT=%~1
if "%SHOT%"=="" set SHOT=%TEMP%\ArkaPlanBekcisi-ekran.png
test\Test.exe "%SHOT%" || exit /b 1
echo Hazir: Program\ArkaPlanBekcisi-%SURUM%.exe
