$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$fixture=Join-Path $root 'target/playback-mode-check'
New-Item -ItemType Directory -Force -Path (Join-Path $fixture 'INF')|Out-Null
[IO.File]::WriteAllText((Join-Path $fixture 'INF/oem7.inf'),'fixture-native-package')
[IO.File]::WriteAllText((Join-Path $fixture 'INF/microsoft_bluetooth_a2dp_src.inf'),'fixture-windows-package')
# Test process only: these replace every OS-facing operation used by the real script.
Add-Type @'
using System;
using System.IO;
public static class EcifircasDeviceSetup {
 public static string Binding="oem7.inf";
 public static bool FailStock,FailNative,RebootStock;
 public static int Calls;
 public static string InspectHeadsetDriver(string device,string inf){return "fixture";}
 public static bool BindHeadset(string device,string inf){Calls++;bool stock=Path.GetFileName(inf)=="microsoft_bluetooth_a2dp_src.inf";if(stock?FailStock:FailNative)throw new InvalidOperationException("fixture bind failure");Binding=Path.GetFileName(inf);return stock && RebootStock;}
}
'@
$savedWindows=$env:windir; $global:EcifircasModeFixture=@{}
function Assert($condition,$message){if(-not $condition){throw $message}}
function Save-NativeRecovery {$global:EcifircasModeFixture.Saves++}
function Get-PnpDeviceProperty {param($InstanceId,$KeyName,$ErrorAction) if([EcifircasDeviceSetup]::Binding -eq "microsoft_bluetooth_a2dp_src.inf" -and $global:EcifircasModeFixture.TransientReads -gt 0){$global:EcifircasModeFixture.TransientReads--;throw "fixture device temporarily absent"};[pscustomobject]@{Data=if($KeyName -eq 'DEVPKEY_Device_ProblemCode'){0}elseif($KeyName -eq 'DEVPKEY_Device_Service'){if([EcifircasDeviceSetup]::Binding -eq 'oem7.inf'){'EcifircasProfileProbe'}else{'BthA2dp'}}elseif([EcifircasDeviceSetup]::Binding -eq 'microsoft_bluetooth_a2dp_src.inf' -and $global:EcifircasModeFixture.StaleReads -gt 0){$global:EcifircasModeFixture.StaleReads--; 'oem7.inf'}else{[EcifircasDeviceSetup]::Binding}}}
function Get-CimInstance {param($ClassName,$Filter) [pscustomobject]@{StartMode=$global:EcifircasModeFixture.Startup}}
function Get-Service {param($Name) $global:EcifircasModeFixture.Service}
function Stop-Service {param($Name,$ErrorAction) $global:EcifircasModeFixture.Service.Status='Stopped'}
function Start-Service {param($Name,$ErrorAction) $global:EcifircasModeFixture.Service.Status='Running'}
function Set-Service {param($Name,$StartupType) $global:EcifircasModeFixture.Startup=@{Automatic='Auto';Manual='Manual';Disabled='Disabled'}[$StartupType]}
function Reset-Fixture {
 $script:serviceName='EcifircasNativeLab';$script:recoveryPath='fixture-only';$global:EcifircasModeFixture.Saves=0;$global:EcifircasModeFixture.Startup='Auto'
 $script:existing=[pscustomobject]@{Status='Running'};$global:EcifircasModeFixture.Service=$script:existing;$script:existing|Add-Member ScriptMethod WaitForStatus {param($state,$timeout)if($this.Status -ne $state){throw 'fixture status timeout'}}
 $script:trustRecord=@{Instance='BTHENUM\fixture'};$script:available=@([pscustomobject]@{Instance='BTHENUM\fixture'});$script:profiles=@([pscustomobject]@{InstanceId='BTHENUM\fixture'})
 [EcifircasDeviceSetup]::Binding='oem7.inf';[EcifircasDeviceSetup]::Calls=0;[EcifircasDeviceSetup]::FailStock=$false;[EcifircasDeviceSetup]::FailNative=$false;[EcifircasDeviceSetup]::RebootStock=$false
 $global:EcifircasModeFixture.StaleReads=0;$global:EcifircasModeFixture.TransientReads=0
}
function Run-Mode($action){& (Join-Path $root 'app/native/PlaybackMode.ps1') -Action $action | Out-Null}
function Fails($action){$failed=$false;try{Run-Mode $action}catch{$failed=$true};Assert $failed 'The unsafe transition unexpectedly succeeded.'}
try{
 $env:windir=$fixture
 Reset-Fixture;Run-Mode SuspendNative
 Assert ($existing.Status -eq 'Stopped' -and $global:EcifircasModeFixture.Startup -eq 'Manual' -and [EcifircasDeviceSetup]::Binding -eq 'microsoft_bluetooth_a2dp_src.inf' -and $trustRecord.UsbMode.Phase -eq 'Usb') 'USB handoff did not stop native and restore Windows first.'
 $trustRecord.UsbMode=$trustRecord.UsbMode|ConvertTo-Json|ConvertFrom-Json
 Run-Mode ResumeNative
 Reset-Fixture;$global:EcifircasModeFixture.StaleReads=1;Run-Mode SuspendNative
 Assert ($trustRecord.UsbMode.Phase -eq 'Usb' -and [EcifircasDeviceSetup]::Calls -eq 1) 'A stale driver-property read caused an unnecessary rollback.'
 Run-Mode ResumeNative
 Reset-Fixture;$script:trustRecord=@{};Run-Mode SuspendNative
 Assert ($trustRecord.Instance -eq 'BTHENUM\fixture' -and $trustRecord.UsbMode.Phase -eq 'Usb') 'A verified legacy native installation was not adopted.'
 Run-Mode ResumeNative
 Assert ($existing.Status -eq 'Running' -and $global:EcifircasModeFixture.Startup -eq 'Auto' -and [EcifircasDeviceSetup]::Binding -eq 'oem7.inf' -and -not $trustRecord.ContainsKey('UsbMode')) 'Native return failed to restore the previous service and driver.'
 Run-Mode ResumeNative
 Reset-Fixture;$global:EcifircasModeFixture.TransientReads=1;Run-Mode SuspendNative
 Assert ($trustRecord.UsbMode.Phase -eq 'Usb' -and [EcifircasDeviceSetup]::Calls -eq 1) 'A transiently missing device caused a partial handoff.'
 Run-Mode ResumeNative
 Reset-Fixture;[EcifircasDeviceSetup]::FailStock=$true;Fails SuspendNative
 Assert ($existing.Status -eq 'Running' -and $global:EcifircasModeFixture.Startup -eq 'Auto' -and [EcifircasDeviceSetup]::Binding -eq 'oem7.inf' -and -not $trustRecord.ContainsKey('UsbMode')) 'Failed USB handoff did not roll back.'
 Reset-Fixture;[EcifircasDeviceSetup]::RebootStock=$true;Fails SuspendNative
 Assert ($existing.Status -eq 'Running' -and [EcifircasDeviceSetup]::Binding -eq 'oem7.inf') 'A restart-required change was treated as an accepted handoff.'
 Reset-Fixture;[EcifircasDeviceSetup]::FailStock=$true;[EcifircasDeviceSetup]::FailNative=$true;Fails SuspendNative
 Assert ($trustRecord.UsbMode.Phase -eq 'RecoveryRequired' -and $existing.Status -eq 'Stopped') 'Failed rollback lost its recovery record.'
 Reset-Fixture;Run-Mode SuspendNative;$trustRecord.UsbMode.NativeHash='0'*64;$before=[EcifircasDeviceSetup]::Calls;Fails ResumeNative
 Assert ([EcifircasDeviceSetup]::Calls -eq $before) 'A changed driver package was used for restoration.'
 Reset-Fixture;$script:available=@();Fails SuspendNative
 Assert ([EcifircasDeviceSetup]::Calls -eq 0 -and $existing.Status -eq 'Running') 'Missing headphones caused a partial handoff.'
 'Mode handoff, native return, rollback, restart-required refusal, retained recovery and changed-package rejection passed. No real service or device was changed.'
}finally{$env:windir=$savedWindows;Remove-Variable EcifircasModeFixture -Scope Global -ErrorAction SilentlyContinue}
