<#
.SYNOPSIS
  Developer shortcuts for Dealership Tycoon.

.EXAMPLE
  ./tools/dev.ps1 editor   # open the project in the Godot editor
  ./tools/dev.ps1 run      # build and play the game
  ./tools/dev.ps1 test     # run the sim unit tests
  ./tools/dev.ps1 check    # build everything, run tests, then run the game headless for 10 seconds
  ./tools/dev.ps1 shot     # render 2 seconds of gameplay to PNG frames in ./build/frames

  Godot is found in .tools/ (see README) or through the GODOT environment variable.
#>
param(
    [ValidateSet('editor', 'run', 'build', 'test', 'check', 'shot')]
    [string]$Task = 'run'
)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$gameDir = Join-Path $root 'game'

function Find-Godot([switch]$Console) {
    if ($env:GODOT -and -not $Console) { return $env:GODOT }
    $pattern = if ($Console) { 'Godot_v*_mono_win64_console.exe' } else { 'Godot_v*_mono_win64.exe' }
    $exe = Get-ChildItem (Join-Path $root '.tools') -Recurse -Filter $pattern -ErrorAction SilentlyContinue | Select-Object -First 1
    if (-not $exe) { throw "Godot (.NET build) not found in .tools/. See README.md > Setup." }
    return $exe.FullName
}

function Invoke-Build {
    dotnet build (Join-Path $root 'DealershipTycoon.sln') -nologo -v q
    if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }
}

switch ($Task) {
    'editor' { & (Find-Godot) --path $gameDir -e }
    'run' { Invoke-Build; & (Find-Godot) --path $gameDir }
    'build' { Invoke-Build }
    'test' {
        dotnet test (Join-Path $root 'tests/DealershipTycoon.Sim.Tests') -nologo
        if ($LASTEXITCODE -ne 0) { throw 'Tests failed.' }
    }
    'check' {
        Invoke-Build
        dotnet test (Join-Path $root 'tests/DealershipTycoon.Sim.Tests') -nologo --no-build
        if ($LASTEXITCODE -ne 0) { throw 'Tests failed.' }
        # Godot writes warnings to stderr; capture them as text instead of letting PowerShell throw.
        $ErrorActionPreference = 'Continue'
        $output = & (Find-Godot -Console) --headless --path $gameDir --quit-after 600 -- --demo --fast 2>&1 | ForEach-Object { "$_" } | Out-String
        $ErrorActionPreference = 'Stop'
        Write-Host $output
        if ($output -match 'leaked') { Write-Host 'Warning: Godot reported leaked objects at exit.' -ForegroundColor Yellow }
        if ($output -match 'ERROR|SCRIPT ERROR|Unhandled exception') { throw 'The game logged errors during the headless run.' }
        Write-Host 'Check passed.' -ForegroundColor Green
    }
    'shot' {
        Invoke-Build
        $out = Join-Path $root 'build/frames'
        New-Item -ItemType Directory -Force $out | Out-Null
        & (Find-Godot -Console) --path $gameDir --write-movie (Join-Path $out 'frame.png') --quit-after 120
        Write-Host "Frames written to $out"
    }
}
