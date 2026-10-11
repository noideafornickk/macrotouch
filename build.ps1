# Compiles MacroTouch.exe with the C# compiler that ships inside Windows
# (.NET Framework 4.8), so no SDK has to be installed anywhere.
#   .\build.ps1            -> MacroTouch.exe
#   .\build.ps1 -Check     -> full winexe check in a disposable output
#   .\build.ps1 -OutputDirectory C:\x -> isolated release files in C:\x
param([switch]$Check, [string]$OutputDirectory = "")

$ErrorActionPreference = "Stop"
$root = $PSScriptRoot
if ($Check -and $OutputDirectory) { throw "-Check e -OutputDirectory nao podem ser usados juntos." }
$releaseRoot = $root
if ($OutputDirectory) {
    $releaseRoot = [IO.Path]::GetFullPath($OutputDirectory)
    if (-not (Test-Path -LiteralPath $releaseRoot -PathType Container)) { throw "Diretorio de release ausente: $releaseRoot" }
    if ((Get-Item -LiteralPath $releaseRoot).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Diretorio de release e um link: $releaseRoot" }
}

$csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path $csc)) { $csc = "C:\Windows\Microsoft.NET\Framework\v4.0.30319\csc.exe" }
if (-not (Test-Path $csc)) { Write-Host "csc.exe nao encontrado (.NET Framework 4.x ausente?)" -ForegroundColor Red; exit 1 }

$sources = Get-ChildItem (Join-Path $root "src") -Filter *.cs -Recurse | ForEach-Object { $_.FullName }
$refs = @("System.dll", "System.Core.dll", "System.Drawing.dll", "System.Windows.Forms.dll", "System.Web.Extensions.dll") |
    ForEach-Object { "/reference:$_" }

# /codepage:65001 -> sources are UTF-8 (accented UI strings survive).
$common = @("/nologo", "/codepage:65001", "/warn:4", "/nowarn:1591")

# .NET Framework WinForms enables its dynamic per-monitor scaling through the
# adjacent application configuration file. Validate it on every build so a
# malformed/missing file never yields a release that silently loses DPI support.
$configPath = Join-Path $root "MacroTouch.exe.config"
if (-not (Test-Path -LiteralPath $configPath)) { throw "MacroTouch.exe.config ausente" }
try { [xml](Get-Content -LiteralPath $configPath -Raw -Encoding UTF8) | Out-Null }
catch { throw "MacroTouch.exe.config inválido: $($_.Exception.Message)" }

# The version is declared in two places (the exe's attributes and its Win32
# manifest). A release where only one was raised says two versions at once.
$programText = [IO.File]::ReadAllText((Join-Path $root "src\Program.cs"))
$manifestText = [IO.File]::ReadAllText((Join-Path $root "app.manifest"))
$asmVersion = [regex]::Match($programText, 'AssemblyVersion\("([0-9.]+)"\)').Groups[1].Value
$fileVersion = [regex]::Match($programText, 'AssemblyFileVersion\("([0-9.]+)"\)').Groups[1].Value
$manifestVersion = [regex]::Match($manifestText, '<assemblyIdentity version="([0-9.]+)"').Groups[1].Value
if (-not $fileVersion -or $fileVersion -ne $asmVersion -or $fileVersion -ne $manifestVersion) {
    Write-Host ("Versoes diferentes: AssemblyVersion '" + $asmVersion + "', AssemblyFileVersion '" + $fileVersion + "', app.manifest '" + $manifestVersion + "'") -ForegroundColor Red
    exit 1
}

if ($Check) {
    # Compile the exact release target (including icon and Win32 manifest), but
    # never touch the production executable during a validation-only run.
    $checkOutput = Join-Path $root (".MacroTouch-build-check-{0}-{1}.exe" -f $PID, [Guid]::NewGuid().ToString("N"))
    $output = $checkOutput
} else {
    $output = Join-Path $releaseRoot "MacroTouch.exe"
}

$opts = $common + @(
    "/target:winexe", "/platform:anycpu", "/optimize+",
    "/out:$output",
    "/resource:$root\macrotouch-logo.png,MacroTouch.Brand.Logo.png",
    "/win32icon:$root\macrotouch.ico",
    "/win32manifest:$root\app.manifest")

try {
    & $csc @opts @refs @sources
    $code = $LASTEXITCODE
}
finally {
    if ($Check -and $checkOutput -and (Test-Path -LiteralPath $checkOutput)) {
        Remove-Item -LiteralPath $checkOutput -Force -ErrorAction SilentlyContinue
    }
}
if ($code -ne 0) { Write-Host "BUILD FALHOU" -ForegroundColor Red; exit 1 }
if (-not $Check) {
    if ($releaseRoot -ne $root) {
        Copy-Item -LiteralPath $configPath -Destination (Join-Path $releaseRoot "MacroTouch.exe.config")
        Copy-Item -LiteralPath (Join-Path $root "LEIA-ME.txt") -Destination (Join-Path $releaseRoot "LEIA-ME.txt")
    }
    $hashLines = foreach ($name in @("MacroTouch.exe", "MacroTouch.exe.config", "LEIA-ME.txt")) {
        $path = Join-Path $releaseRoot $name
        if (-not (Test-Path -LiteralPath $path)) { throw "Arquivo de release ausente: $name" }
        $hash = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash
        "$hash  $name"
    }
    [System.IO.File]::WriteAllText((Join-Path $releaseRoot "MacroTouch.sha256.txt"), ($hashLines -join "`r`n") + "`r`n", [System.Text.Encoding]::ASCII)
}
Write-Host ("OK -> " + $(if ($Check) { "sem erros" } else { $output })) -ForegroundColor Green
