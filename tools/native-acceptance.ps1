param([Parameter(ValueFromRemainingArguments=$true)][string[]]$Options)
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$framework=Join-Path $env:windir 'Microsoft.NET/Framework64/v4.0.30319'
$output=Join-Path $root 'target/native-acceptance.exe'
$sources=@('tools/native-acceptance.cs','app/native/PlaybackControl.cs','app/native/DeviceSetup.cs','app/HeadphoneBattery.cs','app/native/PlaybackStatus.cs','app/native/EqualizerControlClient.cs','app/native/EqualizerPreset.cs') | ForEach-Object {Join-Path $root $_}
$newest=($sources|Get-Item|Sort-Object LastWriteTime -Descending|Select-Object -First 1).LastWriteTime
if(-not(Test-Path -LiteralPath $output) -or (Get-Item -LiteralPath $output).LastWriteTime -lt $newest){
    & (Join-Path $framework 'csc.exe') /nologo /target:exe /platform:x64 "/out:$output" "/reference:$framework/System.ServiceProcess.dll" "/reference:$framework/System.Web.Extensions.dll" @sources
    if($LASTEXITCODE){throw 'Acceptance controls did not compile.'}
}
& $output @Options
if($LASTEXITCODE){throw 'Acceptance command failed.'}
