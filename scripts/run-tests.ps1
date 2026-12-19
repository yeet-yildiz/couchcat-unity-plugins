<#
.SYNOPSIS
  Runs the Unity EditMode and PlayMode tests locally, the same way CI does.

.DESCRIPTION
  Generates the CI project (CIProject/, git-ignored) with every package, or with -Only one package and
  its dependencies, then runs Unity in batch mode for each mode and prints the pass/fail counts.
  The Unity version comes from UNITY_VERSION in .github/workflows/ci.yml unless you pass one.
  Exit codes: 0 all passed, 1 tests failed, Unity reported an error, or no test ran at all (a bad -Filter,
  a missing testables entry or a test assembly that did not load; -AllowEmpty accepts it), 2 Unity or
  Python was not found.

.EXAMPLE
  scripts\run-tests.ps1
  scripts\run-tests.ps1 -Only com.couchcat.net -Mode EditMode -Filter LocalSpawner
#>
param(
    [ValidateSet('All', 'EditMode', 'PlayMode')] [string]$Mode = 'All',
    [string]$Only,
    [string]$UnityPath,
    [string]$UnityVersion,
    [string]$ProjectDir = 'CIProject',
    [string]$ResultsDir = 'TestResults',
    [string]$Filter,
    [switch]$AllowEmpty
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot

# Version: parameter, then environment, then ci.yml (the single source of truth).
if (-not $UnityVersion) { $UnityVersion = $env:UNITY_VERSION }
if (-not $UnityVersion) {
    $m = Select-String -Path (Join-Path $root '.github\workflows\ci.yml') -Pattern 'UNITY_VERSION:\s*(\S+)' | Select-Object -First 1
    if ($m) { $UnityVersion = $m.Matches[0].Groups[1].Value }
}
if (-not $UnityVersion) { Write-Error 'Could not work out the Unity version. Pass -UnityVersion.'; exit 2 }

# Editor: parameter, then UNITY_EDITOR, then the Unity Hub locations.
$tried = @()
$unity = $null
$candidates = @($UnityPath, $env:UNITY_EDITOR)
$candidates += Join-Path $env:ProgramFiles "Unity\Hub\Editor\$UnityVersion\Editor\Unity.exe"
$secondary = Join-Path $env:APPDATA 'UnityHub\secondaryInstallPath.json'
if (Test-Path $secondary) {
    $custom = (Get-Content $secondary -Raw).Trim().Trim('"')
    if ($custom) { $candidates += Join-Path $custom "$UnityVersion\Editor\Unity.exe" }
}
foreach ($c in $candidates) {
    if (-not $c) { continue }
    $tried += $c
    if (Test-Path $c) { $unity = $c; break }
}
if (-not $unity) {
    Write-Host "Unity $UnityVersion was not found. Looked at:"
    $tried | ForEach-Object { Write-Host "  $_" }
    Write-Host "Install it with Unity Hub, or pass -UnityPath, or set UNITY_EDITOR."
    exit 2
}

$python = (Get-Command python -ErrorAction SilentlyContinue)
if (-not $python) { Write-Host 'Python 3 was not found on PATH.'; exit 2 }

# Same project layout as CI. Library/ is reused between runs.
$gen = @((Join-Path $root '.github\scripts\make_ci_project.py'), $ProjectDir, $UnityVersion)
if ($Only) { $gen += @('--only', $Only) }
Push-Location $root
try { & $python.Source @gen; if ($LASTEXITCODE -ne 0) { exit 2 } } finally { Pop-Location }

$project = Join-Path $root $ProjectDir
$results = Join-Path $root $ResultsDir
New-Item -ItemType Directory -Force $results | Out-Null

$modes = if ($Mode -eq 'All') { @('EditMode', 'PlayMode') } else { @($Mode) }
$failed = $false
$total = 0
foreach ($m in $modes) {
    $xml = Join-Path $results "$m-results.xml"
    $log = Join-Path $results "$m.log"
    Remove-Item $xml -ErrorAction SilentlyContinue
    # -runTests exits by itself; do not pass -quit. Unity.exe is a GUI-subsystem program, so start it
    # explicitly and wait for that one process (not -Wait, which also waits for the compiler server
    # Unity leaves running). Windows PowerShell 5.1 does not quote ArgumentList for us.
    $argList = "-batchmode -nographics -projectPath `"$project`" -runTests -testPlatform $m -testResults `"$xml`" -logFile `"$log`""
    if ($Filter) { $argList += " -testFilter `"$Filter`"" }
    Write-Host "Running $m tests..."
    $proc = Start-Process -FilePath $unity -ArgumentList $argList -PassThru -NoNewWindow
    $null = $proc.Handle  # keep the handle, or Windows PowerShell 5.1 reports a null ExitCode
    $proc.WaitForExit()
    $code = $proc.ExitCode

    if (Test-Path $xml) {
        $run = ([xml](Get-Content $xml -Raw)).'test-run'
        Write-Host ("{0}: {1} passed, {2} failed, {3} skipped, of {4}" -f $m, $run.passed, $run.failed, $run.skipped, $run.total)
        $total += [int]$run.total
        if ([int]$run.failed -gt 0 -or $code -ne 0) { $failed = $true }
    } else {
        Write-Host "${m}: no results file (Unity exit code $code)."
        $failed = $true
    }
    if ($code -ne 0) {
        Write-Host "Unity exit code $code (2 = test failures, 3 = run or compile error). Log: $log"
        Select-String -Path $log -Pattern 'error CS|Exception|another Unity instance' -ErrorAction SilentlyContinue |
            Select-Object -First 10 | ForEach-Object { Write-Host "  $($_.Line.Trim())" }
        Write-Host 'If the project is open in the Unity Editor, close it first: only one instance can use it.'
    }
}
if ($failed) { exit 1 }
if ($total -eq 0 -and -not $AllowEmpty) {
    Write-Host "No tests ran (0 across $Mode). Check -Filter, the package's entry in testables, and that its test assembly loads. Pass -AllowEmpty to accept this."
    exit 1
}
Write-Host 'All tests passed.'
exit 0
