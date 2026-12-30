[CmdletBinding()]
param([Parameter(Mandatory)][string]$NativeDirectory,[Parameter(Mandatory)][string]$UsbDirectory,
      [string]$OutputDirectory='target/guided/packages',[string]$Version='0.1.0-preview.7')
$ErrorActionPreference='Stop'
if($Version -notmatch '^\d+\.\d+\.\d+(-[a-z0-9.]+)?$'){throw 'Invalid version'}
$repo=(Resolve-Path "$PSScriptRoot/../..").Path
$n=(Resolve-Path $NativeDirectory).Path
$u=(Resolve-Path $UsbDirectory).Path
$out=[IO.Path]::GetFullPath($OutputDirectory,$PWD.Path)
$work=Join-Path (Split-Path -Parent $out) ('build-'+[guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $out -Force | Out-Null
$portable=Join-Path $work 'portable'
$native=Join-Path $n "ecifircas-Setup-$Version.exe"
foreach($dir in @($n,$u)){
    foreach($line in (Get-Content -LiteralPath "$dir/SHA256SUMS.txt")){
        if($line -notmatch '^([A-Fa-f0-9]{64})  (.+)$'){throw 'Invalid checksum file'}
        $hash=$Matches[1];$file=[IO.Path]::GetFullPath((Join-Path $dir $Matches[2]))
        if(!$file.StartsWith($dir+'\',[StringComparison]::OrdinalIgnoreCase) -or (Get-FileHash -LiteralPath $file).Hash -ne $hash){throw "Package mismatch: $file"}
    }
}
$zip=[IO.Compression.ZipFile]::OpenRead("$n/payload.zip")
try{
    $thumbs=foreach($entry in $zip.Entries | Where-Object Name -eq 'test.cer'){
        $s=$entry.Open();$buf=[IO.MemoryStream]::new()
        try{$s.CopyTo($buf);[Security.Cryptography.X509Certificates.X509Certificate2]::new($buf.ToArray()).Thumbprint}finally{$buf.Dispose();$s.Dispose()}
    }
    if($thumbs.Count -ne 2 -or $thumbs[0] -ne $thumbs[1]){throw 'Expected one shared test signer'}
}finally{$zip.Dispose()}
& "$repo/tools/package-desktop-modes.ps1" -NativeInstaller $native -UsbDirectory $u -OutputDirectory $portable | Out-Null
$manifest="$work/files.txt"
Copy-Item -LiteralPath "$portable/SHA256SUMS.txt" -Destination $manifest
Add-Content -LiteralPath $manifest -Value ("{0}  SHA256SUMS.txt" -f (Get-FileHash "$portable/SHA256SUMS.txt").Hash) -Encoding ASCII
$id=(Get-FileHash $manifest).Hash.Substring(0,16)
"internal static class Bundle {public const string Version=""$Version"", Certificate=""$($thumbs[0])"", Id=""$id"";}" | Set-Content "$work/Bundle.cs" -Encoding ASCII
[IO.Compression.ZipFile]::CreateFromDirectory($portable,"$work/desktop.zip")
$framework="$env:windir/Microsoft.NET/Framework64/v4.0.30319"
$refs=@('System.Xaml','System.ServiceProcess','System.IO.Compression','System.IO.Compression.FileSystem','System.Management','System.Security','Microsoft.CSharp') | ForEach-Object {"/reference:$framework/$_.dll"}
$refs+=@('WindowsBase','PresentationCore','PresentationFramework') | ForEach-Object {"/reference:$framework/WPF/$_.dll"}
$src=@("$PSScriptRoot/UsbFiles.cs","$PSScriptRoot/Guide.cs","$PSScriptRoot/SetupLanguage.cs","$PSScriptRoot/Package.cs","$PSScriptRoot/Checks.cs","$work/Bundle.cs","$repo/app/native/DeviceSetup.cs","$repo/app/native/SetupRunner.cs")
$resources=@("/resource:$u/runtime-hashes.txt,runtime-hashes.txt","/resource:$manifest,files.txt","/resource:$PSScriptRoot/Guide.xaml,Guide.xaml","/resource:$u/controllers.csv,controllers.csv","/resource:$n/payload.zip,payload.zip","/resource:$n/mode.zip,mode.zip")
$installer="$out/ecifircas-Setup-$Version.exe"
$archive="$out/ecifircas-Portable-$Version.zip"
$src=$src.Replace('/','\')
foreach($exe in @("$portable/Start.exe",$installer)){
    if($exe -eq $installer){$resources+="/resource:$work/desktop.zip,desktop.zip"}
    & "$framework/csc.exe" /nologo /codepage:65001 /target:winexe /platform:x64 /optimize+ @refs @resources "/win32icon:$repo/app/ecifircas.ico" "/out:$exe" @src
    if($LASTEXITCODE){throw 'Setup compilation failed'}
}
[IO.Compression.ZipFile]::CreateFromDirectory($portable,"$work/portable.zip")
Copy-Item -LiteralPath "$work/portable.zip" -Destination $archive -Force
Get-FileHash -LiteralPath $installer,$archive | ForEach-Object {'{0}  {1}' -f $_.Hash.ToLowerInvariant(),[IO.Path]::GetFileName($_.Path)} | Set-Content "$out/SHA256SUMS.txt" -Encoding ASCII
$work
