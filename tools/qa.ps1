<#
.SYNOPSIS
    Quality check for the Rhythia client: build, formatting, and in-game smoke tests.

.DESCRIPTION
    1. Builds the C# project (fails on compile errors)
    2. Runs the same formatting checks as CI (CSharpier + dotnet format)
    3. Starts the game with `-- --smoke-test`, which clicks through the real UI and plays maps
       (see scripts/tests/SmokeTestRunner.cs), and fails on any failed test or engine error.

    Tests use your normal user folder but restore every setting they change and delete files they create.
    Run times: build + format ~1 min, smoke tests ~1-2 min.

.PARAMETER Godot
    Path to the Godot .NET console executable. Defaults to $env:GODOT, then the Desktop install.

.PARAMETER Offline
    Skip tests that need rhythia.com.

.PARAMETER Headless
    Run the game without a window (rendering and audio are stubbed, so gameplay timing tests may be less reliable).

.PARAMETER SkipTests
    Only build and check formatting.

.EXAMPLE
    ./tools/qa.ps1
    ./tools/qa.ps1 -Offline -Headless
#>
param(
    [string]$Godot = $env:GODOT,
    [switch]$Offline,
    [switch]$Headless,
    [switch]$SkipTests,
    [int]$TimeoutSeconds = 600
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$failed = [System.Collections.Generic.List[string]]::new()

function Write-Step([string]$text) { Write-Host "`n== $text" -ForegroundColor Cyan }

Push-Location $root
try {
    Write-Step 'Build'
    $build = dotnet build Rhythia.csproj -nologo -v q 2>&1
    $errors = $build | Select-String -Pattern ': error '
    if ($LASTEXITCODE -ne 0 -or $errors) {
        $errors | Select-Object -Unique | ForEach-Object { Write-Host $_.Line -ForegroundColor Red }
        $failed.Add('build')
    } else {
        Write-Host 'OK' -ForegroundColor Green
    }

    Write-Step 'CSharpier'
    dotnet csharpier check . 2>&1 | Select-Object -Last 15 | ForEach-Object { Write-Host $_ }
    if ($LASTEXITCODE -ne 0) { $failed.Add('csharpier (fix: dotnet csharpier format .)') }

    Write-Step 'dotnet format'
    dotnet format Rhythia.csproj --verify-no-changes 2>&1 | Where-Object { $_ -notmatch 'Warnings were encountered' } | ForEach-Object { Write-Host $_ }
    if ($LASTEXITCODE -ne 0) { $failed.Add('dotnet format (fix: dotnet format Rhythia.csproj, then dotnet csharpier format .)') }

    if (-not $SkipTests -and -not $failed.Contains('build')) {
        Write-Step 'Smoke tests'

        if (-not $Godot) {
            $Godot = Get-ChildItem "$env:USERPROFILE\Desktop\Godot_v*_mono_win64" -Recurse -Filter 'Godot_v*_console.exe' -ErrorAction SilentlyContinue |
                Sort-Object FullName -Descending | Select-Object -First 1 -ExpandProperty FullName
        }
        if (-not $Godot -or -not (Test-Path $Godot)) {
            throw 'Godot console executable not found. Pass -Godot <path> or set $env:GODOT.'
        }

        $logDir = Join-Path ([System.IO.Path]::GetTempPath()) 'rhythia-qa'
        New-Item -ItemType Directory -Force $logDir | Out-Null
        $out = Join-Path $logDir 'smoke.out.log'
        $err = Join-Path $logDir 'smoke.err.log'

        $arguments = @('--path', "`"$root`"")
        if ($Headless) { $arguments += '--headless' }
        # Open the window off screen, so a real mouse moving over it cannot steal the simulated clicks
        else { $arguments += @('--position', '20000,20000') }
        $arguments += '--'
        $arguments += $(if ($Offline) { '--smoke-test-offline' } else { '--smoke-test' })

        $process = Start-Process -FilePath $Godot -ArgumentList $arguments -RedirectStandardOutput $out -RedirectStandardError $err -PassThru -NoNewWindow
        if (-not $process.WaitForExit($TimeoutSeconds * 1000)) {
            Stop-Process -Id $process.Id -Force
            $failed.Add("smoke tests (timed out after $TimeoutSeconds s)")
        }

        $output = @(Get-Content $out -ErrorAction SilentlyContinue) + @(Get-Content $err -ErrorAction SilentlyContinue)

        foreach ($line in $output | Where-Object { $_.Contains('[SMOKE]') }) {
            $color = if ($line -match 'FAIL') { 'Red' } elseif ($line -match 'SKIP') { 'Yellow' } elseif ($line -match 'PASS') { 'Green' } else { 'Gray' }
            Write-Host $line -ForegroundColor $color
        }

        # Engine/script errors fail the run even if every test passed
        # Godot reports renderer resources still alive at shutdown; that is exit noise, not a test failure
        $exitNoise = 'at exit|were never freed|PagedAllocator|Leaked instance|framebuffer cac'
        $engineErrors = $output | Where-Object { $_ -match '^\s*(ERROR|SCRIPT ERROR|USER ERROR):|Unhandled exception|System\.\w+Exception' -and $_ -notmatch $exitNoise } | Select-Object -Unique
        if ($engineErrors) {
            Write-Host "`nEngine errors:" -ForegroundColor Red
            $engineErrors | Select-Object -First 30 | ForEach-Object { Write-Host "  $_" -ForegroundColor Red }
            $failed.Add('engine errors during smoke tests')
        }

        $result = $output | Where-Object { $_.Contains('[SMOKE] RESULT') } | Select-Object -Last 1
        if (-not $result) {
            $failed.Add('smoke tests (no result, game crashed or never reached the tests)')
        } elseif ($result -notmatch 'failed=0') {
            $failed.Add('smoke tests')
        }

        Write-Host "`nFull log: $out"
    }
}
finally {
    Pop-Location
}

Write-Host ''
if ($failed.Count -gt 0) {
    Write-Host "QA FAILED: $($failed -join '; ')" -ForegroundColor Red
    exit 1
}

Write-Host 'QA PASSED' -ForegroundColor Green
exit 0
