<#
.SYNOPSIS
    Builds the AAXWarehouseDimensionLinkTests package and runs its tests on a development machine
    that has the application installed.

.DESCRIPTION
    The test package lives in this repository, under tests, but the X++ compiler and the runtime
    only see packages that sit directly in the packages folder. So this script first makes the
    package visible there through a directory junction - a link, not a copy, so there is one set of
    files - then compiles it and runs the tests with the SysTest console.

    Nothing is written to the database: every test runs in a transaction that is rolled back.

    In a unified developer environment there is no local runtime, so this script does not apply
    there. Create the same junction in your metadata folder, then build, deploy and run the tests
    from Test Explorer in Visual Studio. See README.md.

.PARAMETER Tests
    The test classes to run, comma separated. Defaults to every class in the package.

.PARAMETER PackagesPath
    The packages folder. Defaults to the one this repository sits in.

.PARAMETER Console
    The SysTest console to run the tests with. Defaults to the SysTestConsole*.exe in the bin folder
    whose configuration file was changed last, which on a machine with a console set up for the
    local database is that one.

.PARAMETER NoBuild
    Run the tests without compiling the package first.

.EXAMPLE
    powershell -File tests\Invoke-SysTests.ps1

.EXAMPLE
    powershell -File tests\Invoke-SysTests.ps1 -Tests AAX_WhsDimLinkCoreTest_USSI,AAX_WhsDimLinkLineTest_USSI
#>
[CmdletBinding()]
param(
    [string] $Tests,
    [string] $PackagesPath,
    [string] $Console,
    [switch] $NoBuild
)

$ErrorActionPreference = 'Stop'

$packageName = 'AAXWarehouseDimensionLinkTests'
$repoRoot    = Split-Path -Parent $PSScriptRoot
$source      = Join-Path $PSScriptRoot $packageName

if (-not $PackagesPath) { $PackagesPath = Split-Path -Parent $repoRoot }

$binPath = Join-Path $PackagesPath 'bin'
$link    = Join-Path $PackagesPath $packageName

if (-not (Test-Path (Join-Path $binPath 'xppc.exe'))) {
    throw "No X++ compiler in $binPath. Pass -PackagesPath, or use Test Explorer in a unified developer environment."
}

# ------------------------------------------------------------------ make the package visible
if (-not (Test-Path $link)) {
    New-Item -ItemType Junction -Path $link -Target $source | Out-Null
    Write-Host "Linked $link -> $source"
}
elseif (((Get-Item $link).Attributes -band [IO.FileAttributes]::ReparsePoint) -eq 0) {
    throw "$link exists and is not a link to this repository. Remove it, or build the package from there."
}

# ------------------------------------------------------------------------------------ build
if (-not $NoBuild) {
    $output = Join-Path $link 'bin'
    $log    = Join-Path $link 'BuildModelResult.log'

    New-Item -ItemType Directory -Force $output | Out-Null

    & (Join-Path $binPath 'xppc.exe') `
        "-metadata=$PackagesPath" `
        "-modelmodule=$packageName" `
        "-output=$output" `
        "-referenceFolder=$PackagesPath" `
        "-refPath=$output" `
        "-log=$log" `
        "-xmlLog=$(Join-Path $link 'BuildModelResult.xml')" | Out-Null

    $summary = (Get-Content $log | Select-Object -Last 2) -join '  '
    Write-Host "Build: $summary"

    if ($LASTEXITCODE -ne 0 -or $summary -notmatch 'Errors: 0') {
        Get-Content $log | Where-Object { $_ -notmatch '^=+$' } | Select-Object -First 60 | ForEach-Object { Write-Host $_ }
        exit 1
    }
}

# -------------------------------------------------------------------------------------- run
if (-not $Console) {
    $candidate = Get-ChildItem $binPath -Filter 'SysTestConsole*.exe.config' |
        Sort-Object LastWriteTime -Descending |
        Select-Object -First 1

    if (-not $candidate) { throw "No SysTestConsole*.exe in $binPath. Pass -Console." }

    $Console = $candidate.FullName -replace '\.config$', ''
}

if (-not $Tests) {
    $Tests = (Get-ChildItem (Join-Path $source "$packageName\AxClass") -Filter '*Test_*.xml' | ForEach-Object BaseName) -join ','
}

$resultFile = Join-Path ([IO.Path]::GetTempPath()) "$packageName.result.xml"
Remove-Item $resultFile -ErrorAction SilentlyContinue

Write-Host "Running with $(Split-Path -Leaf $Console) ..."

# The console resolves its assemblies from its own folder, and without /unattended it waits for a
# key press so that a debugger can be attached.
Push-Location $binPath
try     { & $Console "/test:$Tests" "/xml:$resultFile" '/unattended' 2>&1 | Out-Null }
finally { Pop-Location }

if (-not (Test-Path $resultFile)) { throw 'The SysTest console produced no result file.' }

[xml] $result = Get-Content -Raw $resultFile
$passed = 0
$failed = 0

foreach ($case in $result.SelectNodes('//test-case')) {
    if ($case.success -eq 'true') {
        $passed++
        Write-Host "PASS  $($case.name)"
        continue
    }

    $failed++
    $message = (@($case.SelectNodes('.//message') | ForEach-Object { $_.InnerText }) -join ' | ')
    $message = ($message -replace '(?s)\s+(Call stack:|at System\.Environment|at Microsoft\.Dynamics\.Ax\.MSIL).*', '') -replace '\s+', ' '

    Write-Host "FAIL  $($case.name)"
    Write-Host "        $message"
}

Write-Host ''
Write-Host "$passed passed, $failed failed. Full result: $resultFile"

if ($failed -gt 0) { exit 1 }
