[CmdletBinding()]
param([Parameter(Mandatory)][string]$NativeInstaller,[Parameter(Mandatory)][string]$UsbDirectory,[Parameter(Mandatory)][string]$OutputDirectory)
$ErrorActionPreference='Stop'
$native=(Resolve-Path -LiteralPath $NativeInstaller).Path
$usb=(Resolve-Path -LiteralPath $UsbDirectory).Path
if(-not(Test-Path -LiteralPath (Join-Path $usb 'ecifircas.exe')) -or -not(Test-Path -LiteralPath (Join-Path $usb 'runtime-hashes.txt'))){throw 'Choose the complete USB app folder.'}
if((Get-Item -LiteralPath $native -Force).Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'Choose an ordinary native installer file.'}
if(@(Get-ChildItem -LiteralPath $usb -Recurse -Force | Where-Object {$_.Attributes -band [IO.FileAttributes]::ReparsePoint}).Count){throw 'The USB bundle contains a linked path.'}
$output=[IO.Path]::GetFullPath($OutputDirectory,$PWD.ProviderPath)
if((Test-Path -LiteralPath $output) -and @(Get-ChildItem -LiteralPath $output -Force).Count){throw 'Choose an empty bundle output folder to avoid including stale files.'}
$nativeOut=New-Item -ItemType Directory -Force -Path (Join-Path $output 'native')
$usbOut=New-Item -ItemType Directory -Force -Path (Join-Path $output 'usb')
Copy-Item -LiteralPath $native -Destination (Join-Path $nativeOut 'ecifircas-native.exe')
Get-ChildItem -LiteralPath $usb -Force | ForEach-Object {Copy-Item -LiteralPath $_.FullName -Destination $usbOut -Recurse}
$guide=Get-Content -LiteralPath (Join-Path (Split-Path -Parent $PSScriptRoot) 'docs/USB_SETUP.md') -Raw
$guide=$guide.Replace('(USB_FALLBACK.md)','(https://github.com/jvnee/ecifircas/blob/main/docs/USB_FALLBACK.md)').Replace('(TROUBLESHOOTING.md)','(https://github.com/jvnee/ecifircas/blob/main/docs/TROUBLESHOOTING.md)')
[IO.File]::WriteAllText((Join-Path $output 'START-HERE.md'),$guide,[Text.UTF8Encoding]::new($false))
foreach($name in 'SETUP.md','UPGRADING.md','HFP_GUARD.md'){
    Copy-Item -LiteralPath (Join-Path (Split-Path -Parent $PSScriptRoot) ('docs/'+$name)) -Destination (Join-Path $output $name)
}
Get-ChildItem -LiteralPath $output -Recurse -File | Sort-Object FullName | ForEach-Object { '{0}  {1}' -f (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant(),$_.FullName.Substring($output.Length+1).Replace('\','/') } | Set-Content -LiteralPath (Join-Path $output 'SHA256SUMS.txt') -Encoding ASCII
Get-Item -LiteralPath $output
