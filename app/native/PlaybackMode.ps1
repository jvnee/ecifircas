# Invoked inside verified setup, under its protected recovery journal and mutex.
param([ValidateSet('SuspendNative','ResumeNative')][string]$Action)
$ErrorActionPreference='Stop'
if (-not $existing -or -not $recoveryPath) { throw 'Install native playback before switching its mode.' }
$mode=$trustRecord.UsbMode
$windowsInf=Join-Path $env:windir 'INF'
$stockInf=Join-Path $windowsInf 'microsoft_bluetooth_a2dp_src.inf'
function Confirm-ModeBinding($instance,$inf) {
    $deadline=[DateTime]::UtcNow.AddSeconds(12)
    do {
        $actual=$null;$problem=$null;$boundService=$null
        try {
            $actual=(Get-PnpDeviceProperty -InstanceId $instance -KeyName DEVPKEY_Device_DriverInfPath -ErrorAction Stop).Data
            $problem=(Get-PnpDeviceProperty -InstanceId $instance -KeyName DEVPKEY_Device_ProblemCode -ErrorAction Stop).Data
            $boundService=(Get-PnpDeviceProperty -InstanceId $instance -KeyName DEVPKEY_Device_Service -ErrorAction Stop).Data
        }catch{
            # A successful driver change can briefly remove its device node.
            # It is never accepted until every property is available again.
        }
        $expectedService=if($inf -ieq 'microsoft_bluetooth_a2dp_src.inf'){'BthA2dp'}else{'EcifircasProfileProbe'}
        if($actual -ieq $inf -and $problem -eq 0 -and $boundService -ieq $expectedService){return}
        if($problem -eq 14){throw 'Windows requires a restart before this playback driver can run.'}
        Start-Sleep -Milliseconds 250
    }while([DateTime]::UtcNow -lt $deadline)
    throw 'Windows has not confirmed the playback driver change. Restart Windows and retry the switch.'
}
function Restore-ModeService($record) {
    $startup=@{Auto='Automatic';Manual='Manual';Disabled='Disabled'}[$record.StartMode]
    if (-not $startup) { throw 'Invalid recorded native startup setting.' }
    Set-Service -Name $serviceName -StartupType $startup
    if ($record.WasRunning) { Start-Service -Name $serviceName -ErrorAction Stop }
}
if ($Action -eq 'SuspendNative' -and -not $mode) {
    $bound=@($profiles | Where-Object { (Get-PnpDeviceProperty -InstanceId $_.InstanceId -KeyName DEVPKEY_Device_Service -ErrorAction Stop).Data -eq 'EcifircasProfileProbe' })
    if ($bound.Count -ne 1 -or ($trustRecord.Instance -and $bound[0].InstanceId -ine $trustRecord.Instance) -or $available.Instance -notcontains $bound[0].InstanceId) { throw 'Reconnect the configured headphones and adapter before switching modes.' }
    $inf=(Get-PnpDeviceProperty -InstanceId $bound[0].InstanceId -KeyName DEVPKEY_Device_DriverInfPath).Data
    if ($inf -notmatch '^oem[0-9]+\.inf$') { throw 'The installed native profile needs recovery before switching.' }
    $configuration=Get-CimInstance Win32_Service -Filter "Name='EcifircasNativeLab'"
    $mode=@{Instance=$bound[0].InstanceId;NativeInf=$inf;NativeHash=(Get-FileHash -LiteralPath (Join-Path $windowsInf $inf) -Algorithm SHA256).Hash;StartMode=$configuration.StartMode;WasRunning=($existing.Status -eq 'Running');Phase='PreparingUsb'}
    # Check that both device models are selectable before stopping music.
    [void][EcifircasDeviceSetup]::InspectHeadsetDriver($mode.Instance,$stockInf)
    [void][EcifircasDeviceSetup]::InspectHeadsetDriver($mode.Instance,(Join-Path $windowsInf $inf))
    # Older manual installations have no installer journal. Adopt only the single
    # live, compatible native binding; never guess among devices or INF packages.
    if (-not $trustRecord.Instance) { $trustRecord.Instance=$mode.Instance }
    $trustRecord.UsbMode=$mode;Save-NativeRecovery
}
if (-not $mode -and $Action -eq 'ResumeNative') {
    if ($existing.Status -eq 'Stopped') {
        $image = Get-ItemPropertyValue -LiteralPath "HKLM:\SYSTEM\CurrentControlSet\Services\$serviceName" -Name ImagePath
        $binary = Join-Path ([Environment]::GetFolderPath('ProgramFiles')) 'Ecifircas Native Lab\profile-service.exe'
        if (-not $image.StartsWith(('"' + $binary + '" --service-lab-endpoint '),[StringComparison]::OrdinalIgnoreCase) -or
            -not [EcifircasDeviceSetup]::BoundHeadset() -or -not [EcifircasDeviceSetup]::HasRenderOutput()) {
            throw 'The installed playback service needs repair.'
        }
        Start-Service -Name $serviceName -ErrorAction Stop
    }
    'Native playback is already selected.';return
}
if ($mode.Instance -ine $trustRecord.Instance -or $mode.NativeInf -notmatch '^oem[0-9]+\.inf$' -or $mode.NativeHash -notmatch '^[a-fA-F0-9]{64}$' -or $mode.StartMode -notin 'Auto','Manual','Disabled' -or $mode.WasRunning -isnot [bool] -or $mode.Phase -notin 'PreparingUsb','Usb','RecoveryRequired') { throw 'The saved mode switch needs manual recovery.' }
$nativeInf=Join-Path $windowsInf $mode.NativeInf
if ((Get-FileHash -LiteralPath $nativeInf -Algorithm SHA256).Hash -ne $mode.NativeHash) { throw 'The installed native driver changed. Mode switching was stopped.' }
if ($available.Instance -notcontains $mode.Instance) { throw 'Restore Windows Bluetooth and reconnect the configured headphones before retrying.' }
if ($Action -eq 'ResumeNative') {
    $current=(Get-PnpDeviceProperty -InstanceId $mode.Instance -KeyName DEVPKEY_Device_DriverInfPath -ErrorAction Stop).Data
    if ($current -ine $mode.NativeInf -and $current -ine 'microsoft_bluetooth_a2dp_src.inf') { throw 'The headphone driver was changed outside ecifircas. Restore it before switching.' }
    if ($current -ine $mode.NativeInf -and [EcifircasDeviceSetup]::BindHeadset($mode.Instance,$nativeInf)) { throw 'Windows requires a restart to resume native playback. The recovery record is retained.' }
    Confirm-ModeBinding $mode.Instance $mode.NativeInf
    Restore-ModeService $mode
    $trustRecord.Remove('UsbMode');Save-NativeRecovery
    'Native playback resumed.';return
}
try {
    Stop-Service -Name $serviceName -ErrorAction Stop
    (Get-Service -Name $serviceName).WaitForStatus('Stopped',[TimeSpan]::FromSeconds(15))
    Set-Service -Name $serviceName -StartupType Manual
    if ([EcifircasDeviceSetup]::BindHeadset($mode.Instance,$stockInf)) { throw 'Windows requires a restart to switch this headphone driver.' }
    Confirm-ModeBinding $mode.Instance 'microsoft_bluetooth_a2dp_src.inf'
    $mode.Phase='Usb';$trustRecord.UsbMode=$mode;Save-NativeRecovery
    'Native playback is paused. USB playback can now take the adapter.'
} catch {
    $failure=$_
    try {
        if ([EcifircasDeviceSetup]::BindHeadset($mode.Instance,$nativeInf)) { throw 'Native rollback requires a restart.' }
        Confirm-ModeBinding $mode.Instance $mode.NativeInf
        Restore-ModeService $mode
        $trustRecord.Remove('UsbMode');Save-NativeRecovery
    } catch { $mode.Phase='RecoveryRequired';$trustRecord.UsbMode=$mode;Save-NativeRecovery }
    throw $failure
}
