@echo off
setlocal
set "SRC=%~dp0src"
set "OUT=%~dp0out"
set "DEV=%~dp0tests"
set "TOOLS=%~dp0tools"
set "FROSTBEAT=%~dp0frostbeat"
set "ASSETS=%~dp0assets"
set "CSC=C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%OUT%" mkdir "%OUT%"

echo [1/5] compile self-test console...
"%CSC%" /nologo /target:exe /out:"%OUT%\LaneReader.SelfTest.exe" ^
  /r:System.dll /r:System.Core.dll ^
  "%SRC%\Note.cs" ^
  "%SRC%\FingeringPlanner.cs" "%SRC%\TimeResetPlanner.cs" ^
  "%SRC%\HandPlanner.cs" "%SRC%\DoublePressMerge.cs" ^
  "%SRC%\PlannerBridge.cs" "%DEV%\Selftest.cs" ^
  "%SRC%\MmfReader.cs" "%SRC%\MiniJson.cs" "%SRC%\AdofaiChart.cs" "%SRC%\SongClock.cs" ^
  "%SRC%\ChartPathScanner.cs" "%SRC%\LiveChart.cs"
if errorlevel 1 exit /b 1

echo [2/5] compile overlay EXE (winexe)...
set "ROS=C:\Program Files (x86)\Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\Roslyn\csc.exe"
set "REF=C:\Program Files (x86)\Reference Assemblies\Microsoft\Framework\.NETFramework\v4.8.1"
if not exist "%ROS%" set "ROS=%CSC%"
if exist "%REF%\mscorlib.dll" (
  "%ROS%" /nologo /langversion:latest /target:winexe /win32icon:"%ASSETS%\lanereader.ico" /out:"%OUT%\LaneReaderOverlay.exe" ^
    /reference:"%REF%\mscorlib.dll" /reference:"%REF%\System.dll" ^
    /reference:"%REF%\System.Core.dll" /reference:"%REF%\System.Drawing.dll" ^
    /reference:"%REF%\System.Windows.Forms.dll" /reference:"%REF%\System.IO.Compression.dll" ^
    /reference:"%REF%\System.Xml.dll" /reference:"%FROSTBEAT%\Mono.Cecil.dll" ^
    /resource:"%SRC%\assets\DefaultNoteBlue.png",LaneReader.DefaultNoteBlue.png ^
    /resource:"%SRC%\assets\DefaultNoteWhite.png",LaneReader.DefaultNoteWhite.png ^
    /resource:"%SRC%\assets\DefaultNoteBlueHold.png",LaneReader.DefaultNoteBlueHold.png ^
    /resource:"%SRC%\assets\DefaultNoteWhiteHold.png",LaneReader.DefaultNoteWhiteHold.png ^
    /resource:"%ASSETS%\lanereader.ico",LaneReader.lanereader.ico ^
    /resource:"%ASSETS%\icon.png",LaneReader.icon.png ^
    /resource:"%ASSETS%\logo.png",LaneReader.logo.png ^
    "%SRC%\Note.cs" "%SRC%\MmfReader.cs" "%SRC%\MiniJson.cs" "%SRC%\AdofaiChart.cs" "%SRC%\SongClock.cs" ^
    "%SRC%\ChartPathScanner.cs" "%SRC%\LiveChart.cs" ^
    "%SRC%\SettingsStore.cs" "%SRC%\SettingsUi.cs" "%SRC%\SettingRows.cs" "%SRC%\SkinImporter.cs" "%SRC%\OsuSkin.cs" "%SRC%\SettingsForm.cs" ^
    "%SRC%\FingeringPlanner.cs" "%SRC%\TimeResetPlanner.cs" ^
    "%SRC%\HandPlanner.cs" "%SRC%\DoublePressMerge.cs" ^
    "%SRC%\BridgePatcher.cs" ^
    "%SRC%\PlannerBridge.cs" "%SRC%\OverlayForm.cs" "%SRC%\Program.cs"
) else (
  "%CSC%" /nologo /langversion:5 /target:winexe /win32icon:"%ASSETS%\lanereader.ico" /out:"%OUT%\LaneReaderOverlay.exe" ^
  /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll ^
  /r:System.IO.Compression.dll ^
  /r:System.Xml.dll /r:"%FROSTBEAT%\Mono.Cecil.dll" ^
  /resource:"%SRC%\assets\DefaultNoteBlue.png",LaneReader.DefaultNoteBlue.png ^
  /resource:"%SRC%\assets\DefaultNoteWhite.png",LaneReader.DefaultNoteWhite.png ^
  /resource:"%SRC%\assets\DefaultNoteBlueHold.png",LaneReader.DefaultNoteBlueHold.png ^
  /resource:"%SRC%\assets\DefaultNoteWhiteHold.png",LaneReader.DefaultNoteWhiteHold.png ^
  /resource:"%ASSETS%\lanereader.ico",LaneReader.lanereader.ico ^
  /resource:"%ASSETS%\icon.png",LaneReader.icon.png ^
  /resource:"%ASSETS%\logo.png",LaneReader.logo.png ^
  "%SRC%\Note.cs" "%SRC%\MmfReader.cs" "%SRC%\MiniJson.cs" "%SRC%\AdofaiChart.cs" "%SRC%\SongClock.cs" ^
  "%SRC%\ChartPathScanner.cs" "%SRC%\LiveChart.cs" ^
  "%SRC%\SettingsStore.cs" "%SRC%\SettingsUi.cs" "%SRC%\SettingRows.cs" "%SRC%\SkinImporter.cs" "%SRC%\OsuSkin.cs" "%SRC%\SettingsForm.cs" ^
  "%SRC%\FingeringPlanner.cs" "%SRC%\TimeResetPlanner.cs" ^
  "%SRC%\HandPlanner.cs" "%SRC%\DoublePressMerge.cs" ^
  "%SRC%\BridgePatcher.cs" ^
  "%SRC%\PlannerBridge.cs" "%SRC%\OverlayForm.cs" "%SRC%\Program.cs"
)
if errorlevel 1 exit /b 1

echo [3/5] compile diagnostic consoles...
"%CSC%" /nologo /target:exe /out:"%OUT%\\LaneReader.Probe.exe" ^
  /r:System.dll /r:System.Core.dll ^
  "%SRC%\\Note.cs" "%SRC%\\MmfReader.cs" "%SRC%\\SongClock.cs" "%TOOLS%\\Probe.cs"
if errorlevel 1 exit /b 1
"%CSC%" /nologo /target:exe /out:"%OUT%\\LaneReader.PathProbe.exe" ^
  /r:System.dll /r:System.Core.dll ^
  "%SRC%\\MmfReader.cs" "%TOOLS%\\PathProbe.cs"
if errorlevel 1 exit /b 1
"%CSC%" /nologo /target:exe /out:"%OUT%\\LaneReader.ChartProbe.exe" ^
  /r:System.dll /r:System.Core.dll ^
  "%SRC%\\Note.cs" "%SRC%\\MmfReader.cs" "%SRC%\\MiniJson.cs" "%SRC%\\AdofaiChart.cs" ^
  "%SRC%\\ChartPathScanner.cs" ^
  "%SRC%\\FingeringPlanner.cs" "%SRC%\\TimeResetPlanner.cs" "%SRC%\\HandPlanner.cs" "%SRC%\\DoublePressMerge.cs" "%SRC%\\PlannerBridge.cs" "%TOOLS%\\ChartProbe.cs"
if errorlevel 1 exit /b 1
"%CSC%" /nologo /target:exe /out:"%OUT%\\MmfProbe.exe" ^
  /r:System.dll /r:System.Core.dll ^
  "%SRC%\\Note.cs" "%SRC%\\MmfReader.cs" "%TOOLS%\\MmfProbe.cs"
if errorlevel 1 exit /b 1
"%CSC%" /nologo /target:exe /out:"%OUT%\\LaneReader.ScanPath.exe" ^
  /r:System.dll /r:System.Core.dll ^
  "%SRC%\\MmfReader.cs" "%SRC%\\ChartPathScanner.cs" "%TOOLS%\\ScanPath.cs"
if errorlevel 1 exit /b 1

echo [4/5] compile UI regression tests...
"%CSC%" /nologo /target:exe /out:"%OUT%\LaneReader.LayoutTests.exe" ^
  /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll ^
  /r:"%OUT%\LaneReaderOverlay.exe" "%DEV%\LayoutTests.cs"
if errorlevel 1 exit /b 1
"%CSC%" /nologo /target:exe /out:"%OUT%\LaneReader.SkinImportTests.exe" ^
  /r:System.dll /r:System.Core.dll /r:System.Drawing.dll ^
  /r:System.IO.Compression.dll ^
  /r:"%OUT%\LaneReaderOverlay.exe" "%DEV%\SkinImportTests.cs"
if errorlevel 1 exit /b 1

"%CSC%" /nologo /target:exe /out:"%OUT%\LaneReader.MmfReaderTests.exe" ^
  /r:System.dll /r:System.Core.dll ^
  /r:"%OUT%\LaneReaderOverlay.exe" "%DEV%\MmfReaderTests.cs"
if errorlevel 1 exit /b 1
echo [5/5] done. artifacts in %OUT%
endlocal
