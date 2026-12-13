$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$framework = Join-Path $env:windir 'Microsoft.NET/Framework64/v4.0.30319'
$references = @('System.Xaml.dll','System.IO.Compression.dll','System.IO.Compression.FileSystem.dll','System.ServiceProcess.dll','System.Windows.Forms.dll','System.Drawing.dll','System.Net.Http.dll','System.Web.Extensions.dll') | ForEach-Object { "/reference:$(Join-Path $framework $_)" }
$references += @('WindowsBase.dll','PresentationCore.dll','PresentationFramework.dll') | ForEach-Object { "/reference:$(Join-Path $framework "WPF/$_")" }
$output = Join-Path $root 'target/check-desktop-companion.exe'
$sources=@(Get-ChildItem -LiteralPath (Join-Path $root 'app/native') -File -Filter '*.cs' | Sort-Object Name | Select-Object -ExpandProperty FullName)
$sources+=@('HeadphoneBattery.cs','branding/BrandMotion.cs')|ForEach-Object{Join-Path $root ('app/'+$_)}
$sources+=@('check-desktop-companion.cs','check-desktop-options.cs','check-stability-tuner.cs')|ForEach-Object{Join-Path $PSScriptRoot $_}
& (Join-Path $framework 'csc.exe') /nologo /target:exe /platform:x64 /main:CheckDesktopCompanion "/out:$output" @references @sources
if ($LASTEXITCODE) { throw 'Companion checks could not compile.' }
& $output (Join-Path $root 'app/native/Setup.xaml')
if ($LASTEXITCODE) { throw 'Companion checks failed.' }
