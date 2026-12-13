[CmdletBinding()]
param([string] $OutputDirectory = 'target/ecifircas', [switch] $IncludeOpus, [switch] $IncludeLhdc, [switch]$IncludeSony, [switch]$IncludeAac, [ValidatePattern('^\d+\.\d+\.\d+(-[a-z0-9.]+)?$')][string]$Version='0.1.0-preview.5')

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$bundle = if ([IO.Path]::IsPathRooted($OutputDirectory)) { $OutputDirectory } else { Join-Path $root $OutputDirectory }
New-Item -ItemType Directory -Path $bundle -Force | Out-Null
$optionalCodecs = @(
    @{ Name='Opus'; Include=$IncludeOpus; File='ecifircas-opus.dll'; Build='build-opus.ps1' },
    @{ Name='Lhdc'; Include=$IncludeLhdc; File='ecifircas-lhdc-v5.dll'; Build='build-lhdc-v5.ps1' },
    @{ Name='Sony'; Include=$IncludeSony; File='ecifircas-sony-ldac.dll'; Build='build-sony-ldac.ps1' },
    @{ Name='Aac'; Include=$IncludeAac; File='ecifircas-aac.dll'; Build='build-aac.ps1' }
)
foreach ($codec in $optionalCodecs) {
    if (-not $codec.Include -and (Test-Path -LiteralPath (Join-Path $bundle $codec.File))) {
        throw "This output contains $($codec.Name) from an earlier build. Use a fresh output directory or request Include$($codec.Name)."
    }
}

$cargo = Get-Command cargo.exe -ErrorAction SilentlyContinue
if ($cargo) {
    $cargoPath = $cargo.Source
} else {
    $env:RUSTUP_HOME = Join-Path $root '.toolchain/rustup'
    $env:CARGO_HOME = Join-Path $root '.toolchain/cargo'
    $cargoPath = Join-Path $env:CARGO_HOME 'bin/cargo.exe'
}

Push-Location $root
try {
    & (Join-Path $root 'tools/build-release-engine.ps1') -Engine usb -Cargo $cargoPath
    if ($LASTEXITCODE) { throw 'The ecifircas engine build failed.' }
} finally { Pop-Location }

$zig = if ($env:ECIFIRCAS_ZIG) { $env:ECIFIRCAS_ZIG } else { (Get-Command zig.exe -ErrorAction SilentlyContinue).Source }
if ($zig) {
    $sbc = Join-Path $root 'vendor/sbc'
    & $zig cc -target x86_64-windows-gnu -shared -O2 -s "-I$sbc" "$sbc/ecifircas.c" "$sbc/sbc.c" "$sbc/bits.c" -o "$bundle/ecifircas-sbc.dll"
    if ($LASTEXITCODE) { throw 'The SBC encoder build failed.' }
    Copy-Item -LiteralPath "$sbc/LICENSE" -Destination "$bundle/LICENSE-sbc.txt"
    $aptx = Join-Path $root 'vendor/aptx'
    & $zig cc -target x86_64-windows-gnu -shared -O2 -s "-I$aptx" "$aptx/freeaptx.c" "$aptx/exports.def" -o "$bundle/ecifircas-aptx.dll"
    if ($LASTEXITCODE) { throw 'The aptX encoder build failed.' }
    $aptxSource = Join-Path $bundle 'source/aptx'
    New-Item -ItemType Directory -Path $aptxSource -Force | Out-Null
    Copy-Item -LiteralPath "$aptx/COPYING", "$aptx/README.md", "$aptx/freeaptx.c", "$aptx/freeaptx.h", "$aptx/exports.def" -Destination $aptxSource
    foreach ($codec in $optionalCodecs) {
        if ($codec.Include) { & (Join-Path $root ('tools/' + $codec.Build)) -OutputDirectory $bundle -Zig $zig }
    }
} else {
    foreach ($codec in $optionalCodecs) {
        if ($codec.Include) { throw "Zig is required for the $($codec.Name) build." }
    }
    foreach ($name in 'ecifircas-sbc.dll','ecifircas-aptx.dll','ecifircas-opus.dll') {
        if (Test-Path -LiteralPath (Join-Path $bundle $name)) {
            throw 'This output contains codec DLLs that cannot be rebuilt without Zig. Select a fresh output directory or configure ECIFIRCAS_ZIG.'
        }
    }
    Write-Warning 'Install Zig to build the optional SBC and aptX encoders.'
}

& (Join-Path $PSScriptRoot 'BuildDesktop.ps1') -BundleDirectory $bundle -Version $Version
