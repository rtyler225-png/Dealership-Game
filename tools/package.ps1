# Export and package a Windows x86_64 playtest build of Dealership Tycoon.
# Usage:
#   powershell -ExecutionPolicy Bypass -File tools/package.ps1 -CheckOnly
#   powershell -ExecutionPolicy Bypass -File tools/package.ps1 -InstallTemplates
#   powershell -ExecutionPolicy Bypass -File tools/package.ps1 [-SkipTests] [-SkipSmokeTest]
param(
    [switch]$CheckOnly,
    [switch]$InstallTemplates,
    [switch]$SkipTests,
    [switch]$SkipSmokeTest
)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$gameDir = Join-Path $root 'game'

function Get-RegexValue([string]$Path, [string]$Pattern, [string]$Name) {
    $text = Get-Content $Path -Raw
    $match = [regex]::Match($text, $Pattern)
    if (-not $match.Success) { throw "Could not find $Name in $Path" }
    return $match.Groups[1].Value
}

$buildNum = Get-RegexValue (Join-Path $root 'src/DealershipTycoon.Sim/Core/GameVersion.cs') 'public const int Build = (\d+);' 'GameVersion.Build'
$saveVer = Get-RegexValue (Join-Path $root 'src/DealershipTycoon.Sim/Save/SaveData.cs') 'public const int CurrentVersion = (\d+);' 'SaveData.CurrentVersion'
$projectVer = Get-RegexValue (Join-Path $gameDir 'project.godot') 'config/version="([^"]+)"' 'config/version'

if ($projectVer -ne "0.$buildNum") {
    throw "project.godot config/version ($projectVer) does not match GameVersion.ProjectVersion (0.$buildNum)."
}

$presetPath = Join-Path $gameDir 'export_presets.cfg'
if (-not (Test-Path $presetPath)) { throw "Missing $presetPath" }
$presetText = Get-Content $presetPath -Raw
if ($presetText -notmatch 'include_filter="\*\.json"') {
    throw 'game/export_presets.cfg must set include_filter="*.json" so res://data/*.json files are packed into the .pck.'
}

foreach ($asset in @('icon.png', 'icon.ico', 'splash.png')) {
    $assetPath = Join-Path $gameDir "assets/$asset"
    if (-not (Test-Path $assetPath)) { throw "Missing branding asset: $assetPath (run python tools/generate_branding.py)" }
}

$godot = Get-ChildItem (Join-Path $root '.tools') -Filter 'Godot_v*_mono_win64_console.exe' -Recurse -ErrorAction SilentlyContinue |
    Select-Object -First 1
if (-not $godot) { throw 'Godot .NET console executable missing from .tools/.' }

$verRaw = (& $godot.FullName --version | Select-Object -First 1).ToString().Trim()
$verMatch = [regex]::Match($verRaw, '^(\d+\.\d+\.\d+\.\w+\.\w+)')
if (-not $verMatch.Success) { throw "Could not parse Godot version from '$verRaw'" }
$templateVer = $verMatch.Groups[1].Value
$templateDir = Join-Path $env:APPDATA "Godot\export_templates\$templateVer"
$winTemplate = Join-Path $templateDir 'windows_release_x86_64.exe'
$templatesInstalled = Test-Path $winTemplate
$rceditPath = Join-Path $root '.tools\rcedit-x64.exe'
$rceditReady = Test-Path $rceditPath

function Ensure-Rcedit {
    if (Test-Path $rceditPath) { return $rceditPath }
    $url = 'https://github.com/electron/rcedit/releases/download/v2.0.0/rcedit-x64.exe'
    New-Item -ItemType Directory -Force (Split-Path $rceditPath -Parent) | Out-Null
    Write-Host "Downloading $url ..." -ForegroundColor Cyan
    if (Get-Command curl.exe -ErrorAction SilentlyContinue) {
        & curl.exe -fL -sS --retry 2 -o $rceditPath $url
        if ($LASTEXITCODE -ne 0) { throw "curl.exe failed to download rcedit (exit=$LASTEXITCODE)" }
    }
    else {
        $prevProgress = $ProgressPreference
        try {
            $ProgressPreference = 'SilentlyContinue'
            Invoke-WebRequest -Uri $url -OutFile $rceditPath -UseBasicParsing
        }
        finally {
            $ProgressPreference = $prevProgress
        }
    }
    return $rceditPath
}

function Install-GodotTemplates {
    # Godot release tag uses dots for semver and hyphen before channel, e.g. 4.7.2-stable
    $semverChannel = $templateVer -replace '^(\d+\.\d+\.\d+)\.(\w+)\.mono$', '$1-$2'
    $tpzName = "Godot_v${semverChannel}_mono_export_templates.tpz"
    $url = "https://github.com/godotengine/godot/releases/download/$semverChannel/$tpzName"
    $buildDir = Join-Path $root 'build'
    New-Item -ItemType Directory -Force $buildDir | Out-Null
    $tpzPath = Join-Path $buildDir 'templates.zip'

    Write-Host "Downloading $url ..." -ForegroundColor Cyan
    if (Get-Command curl.exe -ErrorAction SilentlyContinue) {
        & curl.exe -fL -sS --retry 2 -o $tpzPath $url
        if ($LASTEXITCODE -ne 0) { throw "curl.exe failed to download $url (exit=$LASTEXITCODE)" }
    }
    else {
        $prevProgress = $ProgressPreference
        try {
            $ProgressPreference = 'SilentlyContinue'
            Invoke-WebRequest -Uri $url -OutFile $tpzPath -UseBasicParsing
        }
        finally {
            $ProgressPreference = $prevProgress
        }
    }

    $sumsPath = Join-Path $root '.tools/SHA512-SUMS.txt'
    if (Test-Path $sumsPath) {
        $sumLine = Select-String -Path $sumsPath -Pattern ([regex]::Escape($tpzName) + '$') | Select-Object -First 1
        if ($sumLine) {
            $expected = ($sumLine.Line -split '\s+')[0].ToLowerInvariant()
            $actual = (Get-FileHash -Path $tpzPath -Algorithm SHA512).Hash.ToLowerInvariant()
            if ($actual -ne $expected) {
                Remove-Item $tpzPath -Force -ErrorAction SilentlyContinue
                throw "SHA-512 mismatch for $tpzName! Expected $expected, got $actual."
            }
            Write-Host "SHA-512 verified for $tpzName." -ForegroundColor Green
        }
    }

    Write-Host "Extracting templates to $templateDir ..." -ForegroundColor Cyan
    $extractRoot = Join-Path $buildDir 'templates-extract'
    if (Test-Path $extractRoot) { Remove-Item $extractRoot -Recurse -Force }
    Expand-Archive -Path $tpzPath -DestinationPath $extractRoot -Force
    New-Item -ItemType Directory -Force $templateDir | Out-Null
    $innerTemplates = Join-Path $extractRoot 'templates'
    if (-not (Test-Path $innerTemplates)) { throw "Unexpected archive layout: missing 'templates/' inside $tpzName" }
    Get-ChildItem $innerTemplates | Move-Item -Destination $templateDir -Force
    Remove-Item $extractRoot -Recurse -Force -ErrorAction SilentlyContinue
    Remove-Item $tpzPath -Force -ErrorAction SilentlyContinue
    Write-Host "Installed export templates to $templateDir." -ForegroundColor Green
}

if ($InstallTemplates -and -not $templatesInstalled) {
    Install-GodotTemplates
    $templatesInstalled = Test-Path $winTemplate
}

if ($CheckOnly) {
    Write-Host "=== Dealership Tycoon Packaging Check ===" -ForegroundColor Cyan
    Write-Host "Build:             $buildNum (project.godot config/version=$projectVer)"
    Write-Host "Save format:       v$saveVer"
    Write-Host "Godot binary:      $($godot.FullName)"
    Write-Host "Template version:  $templateVer"
    Write-Host "Templates dir:     $templateDir"
    Write-Host "Templates ready:   $templatesInstalled"
    Write-Host "Rcedit ready:      $rceditReady ($rceditPath)"
    Write-Host "export_presets:    OK (include_filter=`"*.json`")"
    Write-Host "Branding assets:   OK (icon.png, icon.ico, splash.png)"
    exit 0
}

if (-not $templatesInstalled) {
    throw "Godot $templateVer export templates not installed at $templateDir.`nRun: powershell -ExecutionPolicy Bypass -File tools/package.ps1 -InstallTemplates"
}

Write-Host "Building solution..." -ForegroundColor Cyan
dotnet build (Join-Path $root 'DealershipTycoon.sln') -nologo -v q
if ($LASTEXITCODE -ne 0) { throw 'dotnet build failed.' }

if (-not $SkipTests) {
    Write-Host "Running non-soak sim tests..." -ForegroundColor Cyan
    dotnet test (Join-Path $root 'tests/DealershipTycoon.Sim.Tests') -nologo --no-build --filter 'FullyQualifiedName!~Soak'
    if ($LASTEXITCODE -ne 0) { throw 'Sim tests failed.' }
}

$bundleName = "DealershipTycoon-Build$buildNum-win64"
$outDir = Join-Path $root "exports\$bundleName"
$outExe = Join-Path $outDir 'DealershipTycoon.exe'
$zipPath = Join-Path $root "exports\$bundleName.zip"

if (Test-Path $outDir) { Remove-Item $outDir -Recurse -Force }
New-Item -ItemType Directory -Force $outDir | Out-Null

Write-Host "Exporting Windows Desktop release to $outExe ..." -ForegroundColor Cyan
$ErrorActionPreference = 'Continue'
$exportOutput = & $godot.FullName --headless --path $gameDir --export-release 'Windows Desktop' $outExe 2>&1 | ForEach-Object { "$_" } | Out-String
$exportExit = $LASTEXITCODE
$ErrorActionPreference = 'Stop'
Write-Host $exportOutput
if ($exportExit -ne 0) { throw "Godot export failed with exit code $exportExit." }

$pckPath = Join-Path $outDir 'DealershipTycoon.pck'
$dataDir = Join-Path $outDir 'data_DealershipTycoon_windows_x86_64'
foreach ($req in @($outExe, $pckPath, $dataDir)) {
    if (-not (Test-Path $req)) { throw "Expected export output missing: $req" }
}

Write-Host "Embedding icon and version info via rcedit..." -ForegroundColor Cyan
$rcedit = Ensure-Rcedit
$icoPath = Join-Path $gameDir 'assets/icon.ico'
$fileVer = "0.$buildNum.0.0"
$targets = @($outExe)
$consoleExe = Join-Path $outDir 'DealershipTycoon.console.exe'
if (Test-Path $consoleExe) { $targets += $consoleExe }
foreach ($exe in $targets) {
    $origName = Split-Path $exe -Leaf
    & $rcedit $exe `
        --set-icon $icoPath `
        --set-file-version $fileVer `
        --set-product-version $fileVer `
        --set-version-string ProductName "Dealership Tycoon" `
        --set-version-string FileDescription "Car Dealership Tycoon" `
        --set-version-string CompanyName "Dealership Tycoon" `
        --set-version-string OriginalFilename $origName
    if ($LASTEXITCODE -ne 0) { throw "rcedit failed on $exe (exit=$LASTEXITCODE)" }
}
$verInfo = (Get-Item $outExe).VersionInfo
if ($verInfo.ProductName -ne 'Dealership Tycoon' -or $verInfo.FileVersion -ne $fileVer) {
    throw "rcedit verification failed on $outExe (ProductName='$($verInfo.ProductName)', FileVersion='$($verInfo.FileVersion)')"
}
Write-Host "Embedded icon and version info ($fileVer) verified." -ForegroundColor Green

$readmeTemplate = Get-Content (Join-Path $PSScriptRoot 'README-PLAYTEST.txt') -Raw
$readmeStamped = $readmeTemplate.Replace('{{BUILD}}', $buildNum).Replace('{{SAVE_VERSION}}', $saveVer)
Set-Content -Path (Join-Path $outDir 'README-PLAYTEST.txt') -Value $readmeStamped -Encoding UTF8

if (-not $SkipSmokeTest) {
    Write-Host "Smoke testing exported .exe headless..." -ForegroundColor Cyan
    $consoleExe = Join-Path $outDir 'DealershipTycoon.console.exe'
    $smokeExe = if (Test-Path $consoleExe) { $consoleExe } else { $outExe }
    $previousAppData = $env:APPDATA
    try {
        $smokeDir = Join-Path $root "build/export-smoke/$([guid]::NewGuid())"
        $env:APPDATA = (New-Item -ItemType Directory -Force $smokeDir).FullName
        $smokeLog = Join-Path $smokeDir 'smoke.log'
        $ErrorActionPreference = 'Continue'
        $smokeOut = & $smokeExe --headless --quit-after 300 -- --demo --fast 2>&1 | ForEach-Object { "$_" } | Out-String
        $smokeExit = $LASTEXITCODE
        $ErrorActionPreference = 'Stop'
        Set-Content -Path $smokeLog -Value $smokeOut -Encoding UTF8
        if ($smokeExit -ne 0 -or $smokeOut -match 'ERROR:|SCRIPT ERROR|Unhandled exception|ContentLoadException') {
            throw "Export smoke test failed (exit=$smokeExit). See $smokeLog"
        }
        Write-Host "Export smoke test passed (log: $smokeLog)." -ForegroundColor Green
    }
    finally {
        $env:APPDATA = $previousAppData
    }
}

if (Test-Path $zipPath) { Remove-Item $zipPath -Force }
Compress-Archive -Path $outDir -DestinationPath $zipPath -CompressionLevel Optimal
Write-Host "Packaged successfully: $zipPath" -ForegroundColor Green
