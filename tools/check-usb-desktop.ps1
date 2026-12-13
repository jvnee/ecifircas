param([string]$RenderDirectory)
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$output=Join-Path $root 'target/usb-desktop-check'
New-Item -ItemType Directory -Force -Path $output | Out-Null
$framework=Join-Path $env:windir 'Microsoft.NET/Framework64/v4.0.30319'
$refs=@('System.Xaml','System.Management','System.Web.Extensions','System.Windows.Forms','System.Drawing')|ForEach-Object{"/reference:$framework/$_.dll"}
$refs+=@('WindowsBase','PresentationCore','PresentationFramework')|ForEach-Object{"/reference:$framework/WPF/$_.dll"}
. (Join-Path $root 'app/UsbSources.ps1')
& (Join-Path $root 'tools/compose-usb-layout.ps1')
$sources=@(Get-EcifircasUsbSources (Join-Path $root 'app'))
$version=Join-Path $output 'ReleaseVersion.cs'
[IO.File]::WriteAllText($version,'internal static class ReleaseVersion { internal const string Value="USB preview"; }')
$sources+=$version
$manifest=Join-Path $output 'runtime-hashes.txt'
[IO.File]::WriteAllText($manifest,'')
& "$framework/csc.exe" /nologo /target:exe /platform:x64 /main:CheckUsbDesktop "/out:$output/check.exe" @refs "/resource:$root/app/Main.xaml,Main.xaml" "/resource:$root/app/ecifircas.ico,ecifircas.ico" "/resource:$manifest,runtime-hashes.txt" "/resource:$root/crates/bt-hci/controllers.csv,controllers.csv" @sources (Join-Path $PSScriptRoot 'check-usb-desktop.cs')
if($LASTEXITCODE){throw 'USB desktop checks did not compile.'}
if($RenderDirectory){& "$output/check.exe" ([IO.Path]::GetFullPath($RenderDirectory))}else{& "$output/check.exe"}
if($LASTEXITCODE){throw 'USB desktop checks failed.'}
