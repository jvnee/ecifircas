[CmdletBinding()]
param([Parameter(Mandatory)][string]$BundleDirectory,[ValidatePattern('^\d+\.\d+\.\d+(-[a-z0-9.]+)?$')][string]$Version='0.1.0-preview.5')
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$bundle=(Resolve-Path -LiteralPath $BundleDirectory).Path
if((Get-Item -LiteralPath $bundle -Force).Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'Choose an ordinary build folder.'}
$framework = Join-Path $env:windir 'Microsoft.NET/Framework64/v4.0.30319'
$compiler = Join-Path $framework 'csc.exe'
$references = @('System.Xaml.dll', 'System.Management.dll', 'System.Web.Extensions.dll','System.Windows.Forms.dll','System.Drawing.dll') | ForEach-Object { "/reference:$(Join-Path $framework $_)" }
$references += @('WindowsBase.dll', 'PresentationCore.dll', 'PresentationFramework.dll') | ForEach-Object { "/reference:$(Join-Path $framework "WPF/$_")" }
$output = Join-Path $bundle 'ecifircas.exe'
$xaml = Join-Path $PSScriptRoot 'Main.xaml'
& (Join-Path $root 'tools/compose-usb-layout.ps1') -Output $xaml
$source = Join-Path $PSScriptRoot 'Ecifircas.cs'
$bluetooth = Join-Path $PSScriptRoot 'WindowsBluetooth.cs'
$playbackRuntime = Join-Path $PSScriptRoot 'PlaybackRuntime.cs'
$installer = Join-Path $PSScriptRoot 'InstallRuntime.ps1'
$startup = Join-Path $PSScriptRoot 'ConfigureStartup.ps1'
$manifest = Join-Path $PSScriptRoot 'ecifircas.manifest'
$icon = Join-Path $PSScriptRoot 'ecifircas.ico'
$backgroundSource = Join-Path $PSScriptRoot 'BackgroundPlayback.cs'
$background = Join-Path $bundle 'EcifircasBackground.exe'
& $compiler /nologo /target:winexe /platform:x64 /optimize+ "/out:$background" $backgroundSource
if ($LASTEXITCODE) { throw 'The ecifircas background launcher build failed.' }
Copy-Item -LiteralPath "$root/target/release/examples/probe-winusb.exe" -Destination "$bundle/ecifircas-engine.exe"
Copy-Item -LiteralPath "$PSScriptRoot/Session.ps1", "$PSScriptRoot/BarrotBinding.cs" -Destination $bundle
& $compiler /nologo /target:library /platform:x64 /optimize+ "/out:$bundle/ecifircas-binding.dll" (Join-Path $PSScriptRoot 'BarrotBinding.cs')
if($LASTEXITCODE){throw 'The adapter helper build failed.'}
Copy-Item -LiteralPath (Join-Path $root 'crates/bt-hci/controllers.csv') -Destination $bundle -Force
$runtimeHashes = Join-Path $bundle 'runtime-hashes.txt'
$runtimeFiles = @('Session.ps1','BarrotBinding.cs','ecifircas-binding.dll','controllers.csv','EcifircasBackground.exe','ecifircas-engine.exe','ecifircas-sbc.dll','ecifircas-aptx.dll','ecifircas-opus.dll','ecifircas-lhdc-v5.dll','ecifircas-sony-ldac.dll','ecifircas-aac.dll')
$runtimeFiles | ForEach-Object {
    $file = Join-Path $bundle $_
    if (Test-Path -LiteralPath $file) { $_ + ' ' + (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash }
} | Set-Content -LiteralPath $runtimeHashes -Encoding ASCII
. (Join-Path $PSScriptRoot 'UsbSources.ps1')
$desktopSources=@(Get-EcifircasUsbSources $PSScriptRoot)
$versionSource=Join-Path $bundle 'ReleaseVersion.cs'
[IO.File]::WriteAllText($versionSource,('internal static class ReleaseVersion {{ internal const string Value="{0}"; }}' -f $Version))
$markup=& (Join-Path $root 'tools/compile-desktop-markup.ps1') -Xaml $xaml -AssemblyName 'ecifircas'
& $compiler /nologo /target:winexe /platform:x64 /optimize+ @references "/out:$output" "/resource:$markup,ecifircas.g.resources" "/resource:$xaml,Main.xaml" "/resource:$icon,ecifircas.ico" "/resource:$installer,InstallRuntime.ps1" "/resource:$startup,ConfigureStartup.ps1" "/resource:$runtimeHashes,runtime-hashes.txt" "/resource:$root/crates/bt-hci/controllers.csv,controllers.csv" "/win32icon:$icon" "/win32manifest:$manifest" @desktopSources $versionSource
if ($LASTEXITCODE) { throw 'The ecifircas app build failed.' }
foreach($name in 'ecifircas.lib','freeaptx.lib','opus.lib','lhdcv5_math.lib','ldaclib.lib','aac_ram.lib','ReleaseVersion.cs'){
    $importLibrary=Join-Path $bundle $name
    if(Test-Path -LiteralPath $importLibrary -PathType Leaf){Remove-Item -LiteralPath $importLibrary -Force}
}
Copy-Item -LiteralPath (Join-Path $root 'LICENSE') -Destination $bundle -Force
Copy-Item -LiteralPath (Join-Path $root 'release/THIRD_PARTY_NOTICES.txt') -Destination $bundle -Force
$checksumFile=Join-Path $bundle 'SHA256SUMS.txt'
Get-ChildItem -LiteralPath $bundle -Recurse -File | Where-Object { $_.FullName -ne $checksumFile } | Sort-Object FullName | ForEach-Object {
    $relative=$_.FullName.Substring($bundle.Length+1).Replace('\','/')
    (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant()+'  '+$relative
} | Set-Content -LiteralPath $checksumFile -Encoding ASCII
Get-Item -LiteralPath "$bundle/ecifircas.exe"
