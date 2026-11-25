@echo off
rem Builds the game and launches it.
rem Double-click to play, or pass game flags from a command prompt, e.g.:
rem   "Play Dealership Tycoon.bat" --demo --fast
setlocal
cd /d "%~dp0"

where dotnet >nul 2>nul
if errorlevel 1 (
    echo The .NET SDK was not found. Install it from https://dotnet.microsoft.com/download
    pause
    exit /b 1
)

rem Use the GODOT environment variable if set, otherwise the copy in .tools\
set "GODOT_EXE=%GODOT%"
if not defined GODOT_EXE (
    for /r ".tools" %%F in (Godot_v*_mono_win64.exe) do if not defined GODOT_EXE set "GODOT_EXE=%%F"
)
if not defined GODOT_EXE (
    echo Godot ^(.NET build^) was not found in .tools\. See README.md ^> Setup.
    pause
    exit /b 1
)

echo Building Dealership Tycoon...
dotnet build DealershipTycoon.sln -nologo -v q
if errorlevel 1 (
    echo.
    echo Build failed. See the errors above.
    pause
    exit /b 1
)

echo Starting the game...
start "" "%GODOT_EXE%" --path game -- %*
endlocal
