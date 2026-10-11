# Compiles the production sources (except Program.cs) with a console test
# entry point and runs deterministic tests without sending real mouse/ADB input.
#   .\test.ps1                 -> portable groups; reports optional camera SKIPs
#   .\test.ps1 "abas" "ADB"    -> only the groups whose name contains one of them
#   .\test.ps1 -IncludeCameraFixtures -CameraFixturesRoot <external-project-root>
# Private game pictures and the experimental helper binary are never repository inputs.
# Import tests read a fresh release compiled inside .bin, never an installed copy.
param(
    [Parameter(Position = 0, ValueFromRemainingArguments = $true)][string[]]$Only,
    [switch]$IncludeCameraFixtures,
    [string]$CameraFixturesRoot
)
$ErrorActionPreference = "Stop"
$root = $PSScriptRoot
$testsRoot = Join-Path $root "tests"
$bin = [System.IO.Path]::GetFullPath((Join-Path $testsRoot ".bin"))
$safeRoot = [System.IO.Path]::GetFullPath($testsRoot).TrimEnd('\') + '\'
if (-not $bin.StartsWith($safeRoot, [System.StringComparison]::OrdinalIgnoreCase)) {
    throw "Diretório temporário fora de tests: $bin"
}

$csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path -LiteralPath $csc)) { $csc = "C:\Windows\Microsoft.NET\Framework\v4.0.30319\csc.exe" }
if (-not (Test-Path -LiteralPath $csc)) { throw "csc.exe não encontrado" }

if ($IncludeCameraFixtures) {
    if ([string]::IsNullOrWhiteSpace($CameraFixturesRoot) -or -not [System.IO.Path]::IsPathRooted($CameraFixturesRoot)) {
        throw "-IncludeCameraFixtures requer -CameraFixturesRoot com um caminho absoluto externo."
    }
    $resolvedCameraFixturesRoot = [System.IO.Path]::GetFullPath($CameraFixturesRoot)
    # IsPathRooted also accepts C:relative and \current-drive-relative on Windows.
    $suppliedCameraDrive = [System.IO.Path]::GetPathRoot($CameraFixturesRoot).Replace('/', '\')
    $resolvedCameraDrive = [System.IO.Path]::GetPathRoot($resolvedCameraFixturesRoot).Replace('/', '\')
    if (-not [string]::Equals($suppliedCameraDrive, $resolvedCameraDrive, [System.StringComparison]::OrdinalIgnoreCase)) {
        throw "-CameraFixturesRoot deve ser absoluto, sem depender da unidade ou pasta atual."
    }
    $CameraFixturesRoot = $resolvedCameraFixturesRoot
    if (-not (Test-Path -LiteralPath (Join-Path $CameraFixturesRoot 'tests\evidence\camera-probe') -PathType Container) -or
        -not (Test-Path -LiteralPath (Join-Path $CameraFixturesRoot 'tests\manual\camera-vision-helper\lib\CameraVisionHelper.exe') -PathType Leaf)) {
        throw "Fixtures de camera ou helper ausentes em -CameraFixturesRoot. Nenhum teste de camera foi aprovado."
    }
} elseif ($PSBoundParameters.ContainsKey('CameraFixturesRoot')) {
    throw "-CameraFixturesRoot so pode ser usado junto de -IncludeCameraFixtures."
}

$previousCameraFixtureFlag = [Environment]::GetEnvironmentVariable('MT_TESTE_CAMERA_FIXTURES', 'Process')
$previousCameraFixtureRoot = [Environment]::GetEnvironmentVariable('MT_TESTE_CAMERA_FIXTURES_ROOT', 'Process')
$previousReleaseRoot = [Environment]::GetEnvironmentVariable('MT_TESTE_RELEASE_ROOT', 'Process')

try {
    # Explicit switches override stale inherited values for this run only.
    [Environment]::SetEnvironmentVariable('MT_TESTE_CAMERA_FIXTURES', $(if ($IncludeCameraFixtures) { '1' } else { $null }), 'Process')
    [Environment]::SetEnvironmentVariable('MT_TESTE_CAMERA_FIXTURES_ROOT', $(if ($IncludeCameraFixtures) { $CameraFixturesRoot } else { $null }), 'Process')
    if (Test-Path -LiteralPath $bin) { [System.IO.Directory]::Delete($bin, $true) }
    [System.IO.Directory]::CreateDirectory($bin) | Out-Null
    $testReleaseRoot = Join-Path $bin ('release-' + [Guid]::NewGuid().ToString('N'))
    [System.IO.Directory]::CreateDirectory($testReleaseRoot) | Out-Null
    # Use the production build path: its real metadata, icon, manifest and
    # validated application configuration are required by the import tests.
    # This compiles the executable but never starts it.
    & (Join-Path $root 'build.ps1') -OutputDirectory $testReleaseRoot
    if ($LASTEXITCODE -ne 0 -or -not (Test-Path -LiteralPath (Join-Path $testReleaseRoot 'MacroTouch.exe') -PathType Leaf)) {
        throw "A compilacao isolada da release para os testes falhou."
    }
    [Environment]::SetEnvironmentVariable('MT_TESTE_RELEASE_ROOT', $testReleaseRoot, 'Process')
    $sources = Get-ChildItem (Join-Path $root "src") -Filter *.cs -Recurse |
        Where-Object { $_.Name -ne "Program.cs" } |
        ForEach-Object { $_.FullName }
    $sources += Get-ChildItem $testsRoot -Filter *.cs | ForEach-Object { $_.FullName }
    $refs = @("System.dll", "System.Core.dll", "System.Drawing.dll", "System.Windows.Forms.dll", "System.Web.Extensions.dll") |
        ForEach-Object { "/reference:$_" }
    $exe = Join-Path $bin "MacroTouch.Tests.exe"
    $opts = @(
        "/nologo", "/codepage:65001", "/warn:4", "/nowarn:1591",
        "/target:exe", "/platform:anycpu", "/optimize+",
        "/main:MacroTouch.Tests.RegressionTests", "/out:$exe",
        "/resource:$root\macrotouch-logo.png,MacroTouch.Brand.Logo.png"
    )
    & $csc @opts @refs @sources
    if ($LASTEXITCODE -ne 0) { throw "Compilação dos testes falhou" }
    if ($Only) { & $exe @Only } else { & $exe }
    if ($LASTEXITCODE -ne 0) { throw "Testes falharam" }
}
finally {
    [Environment]::SetEnvironmentVariable('MT_TESTE_CAMERA_FIXTURES', $previousCameraFixtureFlag, 'Process')
    [Environment]::SetEnvironmentVariable('MT_TESTE_CAMERA_FIXTURES_ROOT', $previousCameraFixtureRoot, 'Process')
    [Environment]::SetEnvironmentVariable('MT_TESTE_RELEASE_ROOT', $previousReleaseRoot, 'Process')
    if (Test-Path -LiteralPath $bin) { [System.IO.Directory]::Delete($bin, $true) }
}
