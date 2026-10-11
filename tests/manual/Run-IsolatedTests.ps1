# Runs repository tests on a private Windows desktop, never SwitchDesktop.
# Logs remain in ignored artifacts/test-isolated-*. Only its helper is removed.
# The suite's exit code is preserved; timeout 124, setup error 2, no matches 3.
# Captures result lines in UTF-8 even when native stdout uses another code page.
# ASCII only for Windows PowerShell 5.1.
param(
    [string[]]$Only,
    [ValidateRange(1, 86400)][int]$TimeoutSec = 3600,
    [switch]$IncludeCameraFixtures,
    [string]$CameraFixturesRoot
)
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
$artifacts = Join-Path $root 'artifacts'
if (Test-Path -LiteralPath $artifacts) {
    if (-not (Test-Path -LiteralPath $artifacts -PathType Container) -or
        ((Get-Item -LiteralPath $artifacts).Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) {
        throw 'artifacts must be a regular directory, not a link.'
    }
} else { [IO.Directory]::CreateDirectory($artifacts) | Out-Null }

$runName = 'test-isolated-' + [DateTime]::UtcNow.ToString('yyyyMMdd-HHmmss') + '-' + [Guid]::NewGuid().ToString('N').Substring(0, 8)
$runDirectory = [IO.Path]::GetFullPath((Join-Path $artifacts $runName))
$runPrefix = [IO.Path]::GetFullPath($artifacts).TrimEnd([IO.Path]::DirectorySeparatorChar) + [IO.Path]::DirectorySeparatorChar
if (-not $runDirectory.StartsWith($runPrefix, [StringComparison]::OrdinalIgnoreCase) -or
    [IO.Path]::GetFileName($runDirectory) -cne $runName -or (Test-Path -LiteralPath $runDirectory)) {
    throw 'Unsafe or existing isolated-test log directory.'
}
[IO.Directory]::CreateDirectory($runDirectory) | Out-Null
$helperName = 'helper-' + [Guid]::NewGuid().ToString('N')
$helperDirectory = [IO.Path]::GetFullPath((Join-Path $runDirectory $helperName))
$helperPrefix = $runDirectory.TrimEnd([IO.Path]::DirectorySeparatorChar) + [IO.Path]::DirectorySeparatorChar
[IO.Directory]::CreateDirectory($helperDirectory) | Out-Null
$stdoutPath = Join-Path $runDirectory 'stdout.log'
$stderrPath = Join-Path $runDirectory 'stderr.log'
$resultPath = Join-Path $runDirectory 'results-utf8.log'
$launcherPath = Join-Path $runDirectory 'launcher.log'
$compilePath = Join-Path $runDirectory 'compile.log'
$reportPath = Join-Path $runDirectory 'run.json'
$utf8 = New-Object Text.UTF8Encoding($false)
$savedContinue = [Environment]::GetEnvironmentVariable('MT_TESTE_CONTINUAR', 'Process')
$savedResults = [Environment]::GetEnvironmentVariable('MT_TESTE_RESULTADOS', 'Process')
$started = [DateTime]::UtcNow
$exitCode = 2
$runnerExitCode = $null
$status = 'setup-failed'
$failure = $null
$passed = 0; $failed = 0; $skipped = 0
try {
    $csc = Join-Path ([Environment]::GetFolderPath('Windows')) 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    if (-not (Test-Path -LiteralPath $csc -PathType Leaf)) {
        $csc = Join-Path ([Environment]::GetFolderPath('Windows')) 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
    }
    if (-not (Test-Path -LiteralPath $csc -PathType Leaf)) { throw '.NET Framework compiler csc.exe is missing.' }
    $powershell = Join-Path ([Environment]::SystemDirectory) 'WindowsPowerShell\v1.0\powershell.exe'
    if (-not (Test-Path -LiteralPath $powershell -PathType Leaf)) { throw 'Windows PowerShell is missing.' }
    $helper = Join-Path $helperDirectory 'HiddenRun.exe'
    $compilerArgs = @('/nologo', '/target:exe', '/platform:anycpu', '/optimize+', (('/out:{0}' -f $helper)), (Join-Path $PSScriptRoot 'HiddenRun.cs'))
    $previousPreference = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        $compilerOutput = @(& $csc @compilerArgs 2>&1)
        $compilerExitCode = $LASTEXITCODE
    } finally { $ErrorActionPreference = $previousPreference }
    [IO.File]::WriteAllText($compilePath, ($compilerOutput -join "`r`n"), $utf8)
    if ($compilerExitCode -ne 0) { throw ('Runner compilation failed: ' + $compilerExitCode + '; see compile.log') }

    $childArguments = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', (Join-Path $root 'test.ps1'))
    if ($IncludeCameraFixtures) { $childArguments += '-IncludeCameraFixtures' }
    if ($PSBoundParameters.ContainsKey('CameraFixturesRoot')) { $childArguments += @('-CameraFixturesRoot', $CameraFixturesRoot) }
    if ($Only) { $childArguments += $Only }
    $runnerArguments = @([string]$TimeoutSec, $stdoutPath, $stderrPath, $powershell) + $childArguments
    [Environment]::SetEnvironmentVariable('MT_TESTE_CONTINUAR', '1', 'Process')
    [Environment]::SetEnvironmentVariable('MT_TESTE_RESULTADOS', $resultPath, 'Process')
    $previousPreference = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        $launcherOutput = @(& $helper @runnerArguments 2>&1)
        $runnerExitCode = $LASTEXITCODE
    } finally { $ErrorActionPreference = $previousPreference }
    [IO.File]::WriteAllText($launcherPath, ($launcherOutput -join "`r`n"), $utf8)
    $exitCode = $runnerExitCode
    $status = if ($exitCode -eq 0) { 'passed' } elseif ($exitCode -eq 124) { 'timed-out' } else { 'failed' }
    if (Test-Path -LiteralPath $resultPath -PathType Leaf) {
        $resultLines = [IO.File]::ReadAllLines($resultPath, $utf8)
        $passed = @($resultLines | Where-Object { $_ -match '^  OK  ' }).Count
        $failed = @($resultLines | Where-Object { $_ -match '^  FALHOU  ' }).Count
        $skipped = @($resultLines | Where-Object { $_ -match '^  SKIP  ' }).Count
    }
    # Never advertise a no-match filter or an all-SKIP run as tests passed.
    if ($exitCode -eq 0 -and $failed -gt 0) { $exitCode = 1; $status = 'failed' }
    if ($exitCode -eq 0 -and $passed -eq 0) {
        if ($skipped -gt 0) { $status = 'skipped' }
        else { $exitCode = 3; $status = 'no-matching-tests' }
    }
}
catch {
    $failure = $_.Exception.Message
    $exitCode = 2
    $status = 'setup-failed'
    [Console]::Error.WriteLine($failure)
}
finally {
    [Environment]::SetEnvironmentVariable('MT_TESTE_CONTINUAR', $savedContinue, 'Process')
    [Environment]::SetEnvironmentVariable('MT_TESTE_RESULTADOS', $savedResults, 'Process')
    # Logs stay. Only this invocation's helper folder can be recursively removed.
    $resolvedHelper = [IO.Path]::GetFullPath($helperDirectory)
    if ($resolvedHelper.StartsWith($helperPrefix, [StringComparison]::OrdinalIgnoreCase) -and
        [IO.Path]::GetFileName($resolvedHelper) -ceq $helperName -and (Test-Path -LiteralPath $resolvedHelper)) {
        if (((Get-Item -LiteralPath $resolvedHelper).Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) {
            $failure = 'Helper directory changed into a link; cleanup refused.'
            $exitCode = 2
            $status = 'setup-failed'
        } else { Remove-Item -LiteralPath $resolvedHelper -Recurse -Force }
    }
    $report = [ordered]@{
        status = $status
        exitCode = $exitCode
        runnerExitCode = $runnerExitCode
        startedUtc = $started.ToString('o')
        finishedUtc = [DateTime]::UtcNow.ToString('o')
        timeoutSec = $TimeoutSec
        filters = @($Only)
        includeCameraFixtures = [bool]$IncludeCameraFixtures
        passed = $passed
        failed = $failed
        skipped = $skipped
        failure = $failure
        stdout = $stdoutPath
        stderr = $stderrPath
        resultsUtf8 = $resultPath
        launcher = $launcherPath
        compile = $compilePath
        limitation = 'Private desktop is never shown. Real-screen photo tests require a separate active-desktop run; their failures are not suppressed.'
    }
    [IO.File]::WriteAllText($reportPath, ($report | ConvertTo-Json -Depth 4), $utf8)
}
"status: $status; exit: $exitCode; passed: $passed; failed: $failed; skipped: $skipped"
"logs: $runDirectory"
"report: $reportPath"
exit $exitCode
