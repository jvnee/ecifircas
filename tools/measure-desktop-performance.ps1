$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$framework=Join-Path $env:windir 'Microsoft.NET/Framework64/v4.0.30319'
$refs=@('System.Xaml.dll','System.IO.Compression.dll','System.IO.Compression.FileSystem.dll','System.ServiceProcess.dll','System.Windows.Forms.dll','System.Drawing.dll','System.Net.Http.dll','System.Web.Extensions.dll')|ForEach-Object{"/reference:$(Join-Path $framework $_)"}
$refs+=@('WindowsBase.dll','PresentationCore.dll','PresentationFramework.dll')|ForEach-Object{"/reference:$(Join-Path $framework "WPF/$_")"}
$output=Join-Path $root 'target/desktop-performance'
New-Item -ItemType Directory -Force -Path $output|Out-Null
$sources=@(Get-ChildItem (Join-Path $root 'app/native') -Filter '*.cs' -File|Select-Object -ExpandProperty FullName)
$sources+=@((Join-Path $root 'app/HeadphoneBattery.cs'),(Join-Path $root 'app/branding/BrandMotion.cs'),(Join-Path $PSScriptRoot 'measure-desktop-performance.cs'))
$exe=Join-Path $output 'measure.exe'
& (Join-Path $framework 'csc.exe') /nologo /optimize+ /platform:x64 /main:MeasureDesktopPerformance "/out:$exe" @refs @sources
if($LASTEXITCODE){throw 'Could not compile the performance measurement.'}
& $exe (Join-Path $root 'app/native/Setup.xaml') (Join-Path $output 'measurements.csv')
if($LASTEXITCODE){throw 'Performance measurement failed.'}
