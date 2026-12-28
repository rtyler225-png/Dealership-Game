# Run from PowerShell on Windows with the local Godot .NET console build.
param([switch]$Shop, [switch]$Bulk)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$godot = Get-ChildItem (Join-Path $root '.tools') -Filter 'Godot_v*_mono_win64_console.exe' -Recurse |
    Select-Object -First 1
if (!$godot) { throw 'Godot .NET console executable missing from .tools.' }

dotnet build (Join-Path $root 'game/DealershipTycoon.csproj') -m:1 -v:q
if ($LASTEXITCODE) { throw 'Game build failed.' }

$panels = 'desk','inventory','auction','recon','staff','catalog','market','finances',
          'analytics','policies','factory','settings','save','controls','menu','deal'
$flags = $panels | ForEach-Object { "--window=$_" }
$launch = if ($Bulk) { '--scenario=crossroads_mid','--seed=3','--window=market','--audit-bulk' } elseif ($Shop) { '--demo','--seed=3','--preview=shop','--shop-batch' } else { @('--preview=loans','--menu') + $flags }
$game = Join-Path $root 'game'
$script = Join-Path $PSScriptRoot 'ui_audit.gd'
$previous = $env:APPDATA
try {
    # Keep the test saves, column widths and settings separate from player data.
    $env:APPDATA = (New-Item -ItemType Directory -Force (Join-Path $root "build/ui-audit/$([guid]::NewGuid())")).FullName
    $log = Join-Path $env:APPDATA 'audit.log'
    & $godot.FullName --headless --quit-after 12000 --path $game --script $script -- @launch 2>&1 |
        Tee-Object -FilePath $log
    if ($LASTEXITCODE -or !(Select-String -Path $log -Pattern '^CHECKS [1-9]\d* failures 0$') -or
        (Select-String -Path $log -Pattern 'ERROR:|Unhandled exception')) {
        throw "UI audit failed or did not finish. See $log"
    }
}
finally {
    $env:APPDATA = $previous
}
