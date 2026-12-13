[CmdletBinding()]
param([string]$Bundle='target/ecifircas-fixed/usb')
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$source=(Resolve-Path -LiteralPath $Bundle).Path
$output=Join-Path $root 'target/runtime-install-acceptance'
New-Item -ItemType Directory -Force -Path $output|Out-Null
$exe=Join-Path $output 'check.exe'
& "$env:windir/Microsoft.NET/Framework64/v4.0.30319/csc.exe" /nologo /target:exe "/out:$exe" "/resource:$source/runtime-hashes.txt,runtime-hashes.txt" "/resource:$root/app/InstallRuntime.ps1,InstallRuntime.ps1" (Join-Path $root 'app/PlaybackRuntime.cs') (Join-Path $PSScriptRoot 'check-runtime-install.cs')
if($LASTEXITCODE){throw 'Runtime acceptance checks could not compile.'}
& $exe $source
if($LASTEXITCODE){throw 'Actual protected runtime installation did not pass acceptance.'}
