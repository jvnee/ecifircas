[CmdletBinding()]
param([Parameter(Mandatory)][string]$Packages)
$ErrorActionPreference='Stop'
$folder=(Resolve-Path $Packages).Path
$root=Join-Path (Split-Path -Parent $folder) ('verification-'+[guid]::NewGuid().ToString('N'))
Add-Type -AssemblyName System.IO.Compression.FileSystem
$portable=Join-Path $root 'portable'
$desktop=Join-Path $root 'desktop'
$installer=(Get-ChildItem $folder -Filter 'ecifircas-Setup-*.exe' -File | Select-Object -First 1).FullName
$archive=(Get-ChildItem $folder -Filter 'ecifircas-Portable-*.zip' -File | Select-Object -First 1).FullName
[IO.Compression.ZipFile]::ExtractToDirectory($archive,$portable)
$flags=[Reflection.BindingFlags]'Static,NonPublic'
function Invoke-PackageMethod($assembly,$method,$path) {
    $assembly.GetType('Package').GetMethod($method,$flags).Invoke($null,[object[]]@([string]$path))
}
$exe=[Reflection.Assembly]::LoadFile($installer)
$start=[Reflection.Assembly]::LoadFile("$portable\Start.exe")
Invoke-PackageMethod $exe Extract $desktop
Invoke-PackageMethod $start Verify $portable
$languages=$exe.GetType('SetupLanguage')
$names=$languages.GetField('Names',$flags).GetValue($null)
if($names.Count -lt 10){throw 'Missing setup languages'}
for($i=1;$i -lt $names.Count;$i++){
    $languages.GetField('Index',$flags).SetValue($null,$i)
    if($languages.GetMethod('Translate',$flags).Invoke($null,@('Check Windows')) -eq 'Check Windows'){throw "Untranslated setup page in $($names[$i])"}
}
$usb=[Reflection.Assembly]::LoadFile("$portable\usb\ecifircas.exe")
$usb.GetType('AppLanguages').GetMethod('Validate',$flags).Invoke($null,$null)
$capture=$usb.GetType('Dashboard').GetMethod('CaptureReport',$flags)
$samples=[string[]]@('ECIFIRCAS_CONTROLLER 0123456789ab','ECIFIRCAS_LINK weak','ECIFIRCAS_RSSI -4',('ECIFIRCAS_AFH '+('1'*79)),'ECIFIRCAS_STREAM AAC 48000 Stereo 256 256 16 157','ECIFIRCAS_LINK good confidential','ECIFIRCAS_STREAM private')
$flow=[string[]]@('12 native-check','10 confidential')
$snapshot=$capture.Invoke($null,[object[]]@($flow,$samples,1))
if($snapshot -match '0123456789ab|confidential|private' -or $snapshot -notmatch '21 active channels' -or $snapshot -notmatch '157 kbps' -or $snapshot -notmatch 'native check' -or $snapshot -notmatch 'weak'){throw "Unexpected snapshot: $snapshot"}
foreach($file in 'native\ecifircas-native.exe','usb\ecifircas.exe','usb\controllers.csv'){
    if((Get-FileHash "$desktop\$file").Hash -ne (Get-FileHash "$portable\$file").Hash){throw "Different $file"}
}
Add-Content "$desktop\usb\controllers.csv" 'invalid'
$rejected=$false
try{Invoke-PackageMethod $exe Verify $desktop}catch{if($_.Exception.ToString() -match 'Missing or changed file'){$rejected=$true}else{throw}}
if(!$rejected){throw 'Damage went undetected'}
Invoke-PackageMethod $exe Extract $desktop
Invoke-PackageMethod $exe Extract $desktop
Move-Item -LiteralPath "$portable\usb\ecifircas.exe" -Destination "$portable\usb\missing.exe"
$rejected=$false
try{Invoke-PackageMethod $start Verify $portable}catch{if($_.Exception.ToString() -match 'Missing or changed file'){$rejected=$true}else{throw}}
if(!$rejected){throw 'Missing portable app not detected'}
Move-Item -LiteralPath "$portable\usb\missing.exe" -Destination "$portable\usb\ecifircas.exe"
Invoke-PackageMethod $start Verify $portable
$check=$exe.GetType('Checks')
$c=[Activator]::CreateInstance($check,$true)
$instance=[Reflection.BindingFlags]'Instance,NonPublic'
function Set-Flag($name,$value){$check.GetField($name,$instance).SetValue($c,$value.PSObject.BaseObject)}
function Assert-Flag($name,$expected){if($check.GetProperty($name,$instance).GetValue($c) -ne $expected){throw "Unexpected $name"}}
$headsets=[Array]::CreateInstance($exe.GetType('EcifircasDeviceSetup+Headset'),1)
Set-Flag Headsets $headsets
Set-Flag Platform $true
Assert-Flag CanInstall $false
Assert-Flag CanEnableTest $false
Set-Flag SecureKnown $true
Assert-Flag CanEnableTest $true
Set-Flag Secure $true
Assert-Flag CanEnableTest $false
Set-Flag Test $true
Set-Flag Secure $true
Assert-Flag CanInstall $false
Set-Flag Secure $false
Assert-Flag CanInstall $true
Assert-Flag CanRepairTrust $true
Assert-Flag CanDisableTest $true
Set-Flag Service $true
Assert-Flag CanDisableTest $false
Assert-Flag NeedsHandoff $false
Assert-Flag CanInstall $false
Assert-Flag CanRepairTrust $true
foreach($field in 'Root','Publisher','Running','Render','Bound','Output'){Set-Flag $field $true}
Assert-Flag Healthy $true
Assert-Flag NeedsHandoff $true
Assert-Flag CanRepairTrust $false
foreach($field in 'Root','Publisher','Running','Render','Bound','Output','Test','Platform','Service','SecureKnown'){
    Set-Flag $field $false
    Assert-Flag Healthy $false
    Set-Flag $field $true
}
$ids=[Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
[void]$ids.Add('USB\VID_13D3&PID_3558')
function Test-Radio([string]$id,[string]$service,[int]$problem,[bool]$expected) {
    $radio=$check.GetMethod('Identify',$flags).Invoke($null,[object[]]@($ids,$id,'Radio',$service,'Bluetooth',$problem))
    if(!$radio -or $radio.GetType().GetField('Enabled',$instance).GetValue($radio) -ne $expected){throw "Wrong eligibility for $id"}
}
Test-Radio 'USB\VID_13D3&PID_3558\test' BTHUSB 0 $true
Test-Radio 'USB\VID_13D3&PID_3558\test' WinUSB 0 $false
Test-Radio 'USB\VID_13D3&PID_3558\test' BTHUSB 10 $false
Test-Radio 'USB\VID_13D3&PID_3558&MI_01\test' BTHUSB 0 $false
Test-Radio 'USB\VID_0000&PID_0000\test' BTHUSB 0 $false
'Verified both packages, repair, repeat extraction, boot and trust eligibility and USB adapter filtering.'
$root
