# Builds and packages the portable MacroTouch release (3.x).
#
#   .\package.ps1                              -> artifacts\MacroTouch-<version>.zip
#   .\package.ps1 -Destination C:\x\name.zip   -> another place or name
#
# The stable ZIP holds exactly four main files, directly at the archive root.
# Never include Macros, settings.json, Lixeira or the paused camera prototype.
# Validate the manifest BEFORE packaging and every ZIP entry AFTER writing.
# No existing ZIP is overwritten; outputs are local, not on the Desktop.
# ASCII only in this file (Windows PowerShell 5.1 reads a BOM-less script as ANSI).
param([string]$Destination = "")

$ErrorActionPreference = "Stop"
$root = [IO.Path]::GetFullPath($PSScriptRoot)
$names = @("MacroTouch.exe", "MacroTouch.exe.config", "LEIA-ME.txt", "MacroTouch.sha256.txt")
$fixedTime = [DateTimeOffset]::Parse("2000-01-01T00:00:00Z")

# Explicit destinations fail before compiling or creating a staging directory.
if ($Destination) {
    $Destination = [IO.Path]::GetFullPath($Destination)
    if ([IO.Path]::GetExtension($Destination) -ine ".zip") { throw "O destino precisa terminar em .zip: $Destination" }
    if (Test-Path -LiteralPath $Destination) { throw "Ja existe $Destination (nao sobrescrevo)." }
    if (-not (Test-Path -LiteralPath ([IO.Path]::GetDirectoryName($Destination)) -PathType Container)) {
        throw "Diretorio de destino ausente: $Destination"
    }
}

$stage = [IO.Path]::GetFullPath((Join-Path $root (".package-stage-" + [Guid]::NewGuid().ToString("N"))))
$stagePrefix = [IO.Path]::GetFullPath($root).TrimEnd([IO.Path]::DirectorySeparatorChar) + [IO.Path]::DirectorySeparatorChar
if (-not $stage.StartsWith($stagePrefix, [StringComparison]::OrdinalIgnoreCase) -or
    -not ([IO.Path]::GetFileName($stage)).StartsWith(".package-stage-", [StringComparison]::Ordinal)) {
    throw "Unsafe package staging path."
}
if (Test-Path -LiteralPath $stage) { throw "Package staging path already exists." }
[IO.Directory]::CreateDirectory($stage) | Out-Null
try {
$windowsPowerShell = Join-Path $PSHOME "powershell.exe"
if (-not (Test-Path -LiteralPath $windowsPowerShell -PathType Leaf)) { $windowsPowerShell = "powershell.exe" }
& $windowsPowerShell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $root "build.ps1") -OutputDirectory $stage
if ($LASTEXITCODE -ne 0) { throw "O build de release falhou (codigo $LASTEXITCODE)." }

# The outputs and hashes the build wrote must match, exactly once per file.
foreach ($name in $names) {
    $source = Join-Path $stage $name
    if (-not (Test-Path -LiteralPath $source -PathType Leaf)) { throw "Arquivo de release ausente: $name" }
    if (((Get-Item -LiteralPath $source).Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) {
        throw "Arquivo de release e um link: $name"
    }
}
$shaPath = Join-Path $stage "MacroTouch.sha256.txt"
$expected = @{}
foreach ($line in [IO.File]::ReadAllLines($shaPath, [Text.Encoding]::ASCII)) {
    if ([string]::IsNullOrWhiteSpace($line)) { continue }
    if ($line -notmatch '^([0-9A-Fa-f]{64})  (MacroTouch\.exe|MacroTouch\.exe\.config|LEIA-ME\.txt)$') { throw "Linha inesperada em MacroTouch.sha256.txt: $line" }
    $name = $Matches[2]
    if ($expected.ContainsKey($name)) { throw "Hash duplicado para $name" }
    $expected[$name] = $Matches[1].ToUpperInvariant()
}
if ($expected.Count -ne 3) { throw "Manifesto de hashes incompleto." }
foreach ($name in @("MacroTouch.exe", "MacroTouch.exe.config", "LEIA-ME.txt")) {
    if (-not $expected.ContainsKey($name)) { throw "Sem hash para $name" }
    $actual = (Get-FileHash -LiteralPath (Join-Path $stage $name) -Algorithm SHA256).Hash
    if ($actual -ne $expected[$name]) { throw "Hash divergente: $name" }
}

$entries = @(
    foreach ($name in $names) {
        [PSCustomObject]@{ Source = (Join-Path $stage $name); Archive = $name }
    }
)

$v = [Version]((Get-Item -LiteralPath (Join-Path $stage "MacroTouch.exe")).VersionInfo.FileVersion)
$version = "{0}.{1}.{2}" -f $v.Major, $v.Minor, [Math]::Max(0, $v.Build)
if (-not $Destination) {
    $artifacts = Join-Path $root "artifacts"
    if (Test-Path -LiteralPath $artifacts) {
        if (-not (Test-Path -LiteralPath $artifacts -PathType Container) -or
            ((Get-Item -LiteralPath $artifacts).Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) {
            throw "Diretorio artifacts invalido ou e um link."
        }
    } else {
        [IO.Directory]::CreateDirectory($artifacts) | Out-Null
    }
    $Destination = Join-Path $artifacts ("MacroTouch-" + $version + ".zip")
}
$Destination = [IO.Path]::GetFullPath($Destination)
if ([IO.Path]::GetExtension($Destination) -ine ".zip") { throw "O destino precisa terminar em .zip: $Destination" }
if (Test-Path -LiteralPath $Destination) { throw "Ja existe $Destination (nao sobrescrevo)." }

Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem
$tmp = $Destination + "." + [Guid]::NewGuid().ToString("N") + ".tmp"
try {
    $stream = [IO.File]::Open($tmp, [IO.FileMode]::CreateNew)
    try {
        $zip = New-Object IO.Compression.ZipArchive($stream, [IO.Compression.ZipArchiveMode]::Create, $true)
        try {
            foreach ($item in $entries) {
                $entry = $zip.CreateEntry($item.Archive, [IO.Compression.CompressionLevel]::Optimal)
                $entry.LastWriteTime = $fixedTime
                $in = [IO.File]::OpenRead($item.Source)
                $out = $entry.Open()
                try { $in.CopyTo($out) } finally { $out.Dispose(); $in.Dispose() }
            }
        } finally { $zip.Dispose() }
    } finally { $stream.Dispose() }

    # Exact allowlist of entries, each byte-identical to its source.
    $check = [IO.Compression.ZipFile]::OpenRead($tmp)
    try {
        $got = @($check.Entries | ForEach-Object { $_.FullName } | Sort-Object)
        $want = @($entries | ForEach-Object { $_.Archive } | Sort-Object)
        if ($check.Entries.Count -ne $names.Count -or ($got -join "|") -cne ($want -join "|")) { throw "Entradas inesperadas no zip: $($got -join ', ')" }
        foreach ($item in $entries) {
            $sha = [Security.Cryptography.SHA256]::Create()
            $s = $check.GetEntry($item.Archive).Open()
            try { $h = ([BitConverter]::ToString($sha.ComputeHash($s))).Replace("-", "") } finally { $s.Dispose(); $sha.Dispose() }
            if ($h -ne (Get-FileHash -LiteralPath $item.Source -Algorithm SHA256).Hash) { throw "Conteudo divergente no zip: $($item.Archive)" }
        }
    } finally { $check.Dispose() }
    # Atomic publication on this volume; also refuses a destination created
    # by another process between the earlier check and this final step.
    [IO.File]::Move($tmp, $Destination)
}
finally {
    if (Test-Path -LiteralPath $tmp) { Remove-Item -LiteralPath $tmp -Force -ErrorAction SilentlyContinue }
}
"pacote: $Destination"
"versao: $version"
"SHA-256: " + (Get-FileHash -LiteralPath $Destination -Algorithm SHA256).Hash
}
finally {
    $resolvedStage = [IO.Path]::GetFullPath($stage)
    if ($resolvedStage.StartsWith($stagePrefix, [StringComparison]::OrdinalIgnoreCase) -and
        ([IO.Path]::GetFileName($resolvedStage)).StartsWith(".package-stage-", [StringComparison]::Ordinal) -and
        (Test-Path -LiteralPath $resolvedStage)) {
        if (((Get-Item -LiteralPath $resolvedStage).Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) {
            throw "Package staging changed into a link; refusing cleanup."
        }
        Remove-Item -LiteralPath $resolvedStage -Recurse -Force
    }
}
