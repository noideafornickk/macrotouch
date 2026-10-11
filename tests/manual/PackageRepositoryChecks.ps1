# Checks stable packaging in a disposable copy. Never launches MacroTouch.
# Usage: powershell -NoProfile -ExecutionPolicy Bypass -File .\tests\manual\PackageRepositoryChecks.ps1
# ASCII only for Windows PowerShell 5.1.
$ErrorActionPreference = "Stop"
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot "..\.."))
$artifacts = Join-Path $root "artifacts"
if (Test-Path -LiteralPath $artifacts) {
    if (-not (Test-Path -LiteralPath $artifacts -PathType Container) -or
        ((Get-Item -LiteralPath $artifacts).Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) {
        throw "artifacts must be a regular directory, not a link."
    }
} else {
    [IO.Directory]::CreateDirectory($artifacts) | Out-Null
}
$fixtureName = ".package-check-" + [Guid]::NewGuid().ToString("N")
$fixture = [IO.Path]::GetFullPath((Join-Path $artifacts $fixtureName))
$fixturePrefix = [IO.Path]::GetFullPath($artifacts).TrimEnd([IO.Path]::DirectorySeparatorChar) + [IO.Path]::DirectorySeparatorChar
if (-not $fixture.StartsWith($fixturePrefix, [StringComparison]::OrdinalIgnoreCase) -or
    [IO.Path]::GetFileName($fixture) -cne $fixtureName -or (Test-Path -LiteralPath $fixture)) {
    throw "Unsafe or existing fixture path."
}

function Assert-That([bool]$Condition, [string]$Message) {
    if (-not $Condition) { throw $Message }
}
function Hash-Bytes([byte[]]$Bytes) {
    $sha = [Security.Cryptography.SHA256]::Create()
    try { return ([BitConverter]::ToString($sha.ComputeHash($Bytes))).Replace("-", "") }
    finally { $sha.Dispose() }
}
function Run-Package([string]$WorkingRoot, [string]$Destination = "") {
    $windowsPowerShell = Join-Path $PSHOME "powershell.exe"
    if (-not (Test-Path -LiteralPath $windowsPowerShell -PathType Leaf)) { $windowsPowerShell = "powershell.exe" }
    $commandArgs = @("-NoProfile", "-ExecutionPolicy", "Bypass", "-File", (Join-Path $WorkingRoot "package.ps1"))
    if ($Destination) { $commandArgs += @("-Destination", $Destination) }
    # Keep expected native failure output without aborting on stderr itself.
    $savedPreference = $ErrorActionPreference
    $ErrorActionPreference = "Continue"
    try {
        $captured = @(& $windowsPowerShell @commandArgs 2>&1)
        $exitCode = $LASTEXITCODE
    } finally { $ErrorActionPreference = $savedPreference }
    return [PSCustomObject]@{ ExitCode = $exitCode; Output = ($captured -join "`n") }
}
function Assert-CleanStage([string]$WorkingRoot) {
    Assert-That (@(Get-ChildItem -LiteralPath $WorkingRoot -Force -Directory -Filter ".package-stage-*").Count -eq 0) "Package stage was left behind."
    Assert-That (@(Get-ChildItem -LiteralPath $WorkingRoot -Recurse -Force -File -Filter "*.tmp").Count -eq 0) "Temporary ZIP was left behind."
}

# Only build inputs are copied. Personal libraries are never read by these
# checks. Fixture-only sentinels prove their exclusion from the stable ZIP.
$inputNames = @("build.ps1", "package.ps1", "app.manifest", "MacroTouch.exe.config", "LEIA-ME.txt", "macrotouch.ico", "macrotouch-logo.png")
$inputPaths = @($inputNames | ForEach-Object { Join-Path $root $_ }) +
    @(Get-ChildItem -LiteralPath (Join-Path $root "src") -Recurse -File -Filter "*.cs" | ForEach-Object { $_.FullName })
$inputHashes = @{}
foreach ($path in $inputPaths) { $inputHashes[$path] = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash }
[IO.Directory]::CreateDirectory($fixture) | Out-Null
try {
    foreach ($name in $inputNames) { Copy-Item -LiteralPath (Join-Path $root $name) -Destination (Join-Path $fixture $name) }
    Copy-Item -LiteralPath (Join-Path $root "src") -Destination (Join-Path $fixture "src") -Recurse
    foreach ($folder in @("Macros", "Lixeira", "Gravacoes", "camera-vision")) {
        $sentinelDirectory = Join-Path $fixture $folder
        [IO.Directory]::CreateDirectory($sentinelDirectory) | Out-Null
        [IO.File]::WriteAllText((Join-Path $sentinelDirectory "fixture-only.txt"), "fixture only", [Text.Encoding]::ASCII)
    }
    [IO.File]::WriteAllText((Join-Path $fixture "settings.json"), '{"fixture":true}', [Text.Encoding]::ASCII)
    $programText = [IO.File]::ReadAllText((Join-Path $fixture "src\Program.cs"))
    $fullVersion = [Version]([regex]::Match($programText, 'AssemblyFileVersion\("([0-9.]+)"\)').Groups[1].Value)
    $version = "{0}.{1}.{2}" -f $fullVersion.Major, $fullVersion.Minor, [Math]::Max(0, $fullVersion.Build)
    $archivePath = Join-Path $fixture ("artifacts\MacroTouch-" + $version + ".zip")

    $positive = Run-Package $fixture
    Assert-That ($positive.ExitCode -eq 0) ("Stable package build failed: " + $positive.Output)
    Assert-That (Test-Path -LiteralPath $archivePath -PathType Leaf) "Default artifact path was not used."
    Add-Type -AssemblyName System.IO.Compression
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    Add-Type -AssemblyName System.Drawing
    $zip = [IO.Compression.ZipFile]::OpenRead($archivePath)
    $unpacked = Join-Path $fixture "unpacked"
    [IO.Directory]::CreateDirectory($unpacked) | Out-Null
    try {
        $expectedNames = @("MacroTouch.exe", "MacroTouch.exe.config", "LEIA-ME.txt", "MacroTouch.sha256.txt")
        $actualNames = @($zip.Entries | ForEach-Object { $_.FullName } | Sort-Object)
        Assert-That ($zip.Entries.Count -eq 4 -and ($actualNames -join "|") -ceq (($expectedNames | Sort-Object) -join "|")) "ZIP must contain exactly four root-level files, no camera or personal data."
        foreach ($name in $expectedNames) {
            [IO.Compression.ZipFileExtensions]::ExtractToFile($zip.GetEntry($name), (Join-Path $unpacked $name))
        }
    } finally { $zip.Dispose() }
    $manifest = @{}
    foreach ($line in [IO.File]::ReadAllLines((Join-Path $unpacked "MacroTouch.sha256.txt"))) {
        Assert-That ($line -match '^([0-9A-Fa-f]{64})  (MacroTouch\.exe|MacroTouch\.exe\.config|LEIA-ME\.txt)$') "Invalid release manifest line."
        Assert-That (-not $manifest.ContainsKey($Matches[2])) "Duplicate release manifest entry."
        $manifest[$Matches[2]] = $Matches[1]
    }
    Assert-That ($manifest.Count -eq 3) "Incomplete release manifest."
    foreach ($name in $manifest.Keys) {
        Assert-That ((Get-FileHash -LiteralPath (Join-Path $unpacked $name) -Algorithm SHA256).Hash -eq $manifest[$name]) ("Wrong ZIP hash for " + $name)
    }
    $exe = Join-Path $unpacked "MacroTouch.exe"
    Assert-That ([Version]((Get-Item -LiteralPath $exe).VersionInfo.FileVersion) -eq $fullVersion) "Wrong executable version."
    foreach ($name in @("MacroTouch.exe.config", "LEIA-ME.txt")) {
        Assert-That ((Get-FileHash -LiteralPath (Join-Path $unpacked $name)).Hash -eq (Get-FileHash -LiteralPath (Join-Path $root $name)).Hash) ("Packaged input changed: " + $name)
    }
    # Assembly.Load(bytes) reads resources but never calls Main or opens a UI.
    $assembly = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes($exe))
    $logoStream = $assembly.GetManifestResourceStream("MacroTouch.Brand.Logo.png")
    Assert-That ($null -ne $logoStream) "Embedded logo is missing."
    $memory = New-Object IO.MemoryStream
    try { $logoStream.CopyTo($memory); $logoHash = Hash-Bytes $memory.ToArray() }
    finally { $memory.Dispose(); $logoStream.Dispose() }
    Assert-That ($logoHash -eq (Get-FileHash -LiteralPath (Join-Path $root "macrotouch-logo.png")).Hash) "Embedded logo differs from source."
    $icon = [Drawing.Icon]::ExtractAssociatedIcon($exe)
    try { Assert-That ($null -ne $icon -and $icon.Width -gt 0 -and $icon.Height -gt 0) "Native executable icon is missing." }
    finally { if ($null -ne $icon) { $icon.Dispose() } }
    Assert-CleanStage $fixture
    "PASS stable ZIP: four root files, hashes, version, logo, icon, no camera/personal data."

    $archiveHash = (Get-FileHash -LiteralPath $archivePath).Hash
    $existing = Run-Package $fixture $archivePath
    Assert-That ($existing.ExitCode -ne 0) "Existing destination was unexpectedly accepted."
    Assert-That ($existing.Output -match 'nao sobrescrevo') "Existing-destination rejection did not explain no-overwrite."
    Assert-That ((Get-FileHash -LiteralPath $archivePath).Hash -eq $archiveHash) "Existing ZIP was overwritten."
    Assert-CleanStage $fixture
    "PASS existing destination: rejected without overwrite or stage residue."

    $badDestination = Join-Path $fixture "malformed-config.zip"
    [IO.File]::WriteAllText((Join-Path $fixture "MacroTouch.exe.config"), "<configuration><broken>", [Text.Encoding]::ASCII)
    $malformed = Run-Package $fixture $badDestination
    Assert-That ($malformed.ExitCode -ne 0) "Malformed config was unexpectedly accepted."
    Assert-That ($malformed.Output -match 'MacroTouch.exe.config') "Malformed-config error did not identify the configuration."
    Assert-That (-not (Test-Path -LiteralPath $badDestination)) "Malformed config produced a package."
    Assert-That ((Get-FileHash -LiteralPath $archivePath).Hash -eq $archiveHash) "Failure changed the valid ZIP."
    Assert-CleanStage $fixture
    "PASS malformed config: fails before publishing and cleans its stage."
}
finally {
    $resolvedFixture = [IO.Path]::GetFullPath($fixture)
    if ($resolvedFixture.StartsWith($fixturePrefix, [StringComparison]::OrdinalIgnoreCase) -and
        [IO.Path]::GetFileName($resolvedFixture) -ceq $fixtureName -and (Test-Path -LiteralPath $resolvedFixture)) {
        if (((Get-Item -LiteralPath $resolvedFixture).Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) {
            throw "Fixture changed into a link; refusing cleanup."
        }
        Remove-Item -LiteralPath $resolvedFixture -Recurse -Force
    }
    foreach ($path in $inputPaths) {
        Assert-That ((Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -eq $inputHashes[$path]) ("Repository input changed: " + $path)
    }
}
"PASS original repository inputs preserved; fixture removed."
