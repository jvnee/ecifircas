[CmdletBinding()]
param([Parameter(Mandatory)][string]$Dll,[Parameter(Mandatory)][string]$Ffmpeg,[string]$Cargo)
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$library=(Resolve-Path -LiteralPath $Dll).Path
$decoder=(Resolve-Path -LiteralPath $Ffmpeg).Path
if(-not $Cargo){
    $env:CARGO_HOME=Join-Path $root '.toolchain/cargo'
    $env:RUSTUP_HOME=Join-Path $root '.toolchain/rustup'
    $Cargo=Join-Path $env:CARGO_HOME 'bin/cargo.exe'
}
$output=Join-Path $root ('target/aac-mtu-transitions-'+[Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $output|Out-Null
Push-Location $root
try {
    & $Cargo build --locked --offline -p audio-io --example usb-aac-check
    if($LASTEXITCODE){throw 'AAC MTU transition fixture compilation failed.'}
    Copy-Item -LiteralPath (Join-Path $root 'target/debug/examples/usb-aac-check.exe') -Destination $output
    Copy-Item -LiteralPath $library -Destination (Join-Path $output 'ecifircas-aac.dll')
    & (Join-Path $output 'usb-aac-check.exe') $output --mtu-changes
    if($LASTEXITCODE){throw 'AAC encoder or transport transition failed.'}
    if(-not ('AacDecodedProbe' -as [type])){Add-Type -Path (Join-Path $PSScriptRoot 'check-aac-decoded-signal.cs')}
    $fixtures=@(Get-ChildItem -LiteralPath $output -Filter '*.loas')
    if($fixtures.Count -ne 4){throw 'Missing AAC MTU transition stage.'}
    foreach($file in $fixtures){
        $pcm=[IO.Path]::ChangeExtension($file.FullName,'pcm')
        & $decoder -nostdin -hide_banner -v error -xerror -y -i $file.FullName -c:a pcm_s16le -f s16le $pcm
        if($LASTEXITCODE){throw 'Independent decoder rejected an AAC transition fixture.'}
        $frames=[int](Get-Content -LiteralPath ([IO.Path]::ChangeExtension($file.FullName,'frames')))
        if($frames -ne 300 -or (Get-Item -LiteralPath $pcm).Length -ne $frames*1024*4){throw 'AAC transition lost or duplicated decoded samples.'}
        [AacDecodedProbe]::Check($pcm)
    }
    'AAC MTU changes passed: complete packets, RTP continuity, independent decoding, exact sample counts, signal levels and stereo separation. No Bluetooth device or audio output was used.'
}finally{Pop-Location}
