$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$output=Join-Path $root 'target/telephony-guard-check'
New-Item -ItemType Directory -Force -Path $output|Out-Null
$exe=Join-Path $output 'guard-check.exe'
$compiler=Join-Path $env:windir 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
& $compiler /nologo /optimize+ /platform:x64 "/out:$exe" (Join-Path $root 'app\native\TelephonyGuard.cs') (Join-Path $root 'app\HeadphoneBattery.cs') (Join-Path $PSScriptRoot 'check-telephony-guard.cs')
if($LASTEXITCODE){throw 'Could not compile the guard checks.'}
& $exe
if($LASTEXITCODE){throw 'HFP Guard recovery checks failed.'}
