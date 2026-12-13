param(
    [Parameter(Mandatory)][ValidateSet('play','pair','restore')][string] $Action,
    [Parameter(Mandatory)][string] $Instance,
    [Parameter(Mandatory)][ValidatePattern('^[a-f0-9]{32}$')][string] $Session,
    [ValidatePattern('^[A-Fa-f0-9]{12}$')][string] $Address,
    [ValidateSet(330,660,990)][int] $Bitrate = 990,
    [ValidateSet('auto','ldac','aac','sbc','sbc-xq','aptx','aptx-hd','opus','opus-pipewire','lhdc-v5')][string] $Codec = 'auto',
    [int] $Owner,
    [long] $OwnerStarted,
    [switch] $AtLogon,
    [Parameter(Mandatory)][ValidatePattern('^S-[0-9-]+$')][string] $OwnerSid
)

$ErrorActionPreference = 'Stop'
if ([Security.Principal.WindowsIdentity]::GetCurrent().User.Value -ne $OwnerSid) { exit 13 }
$env:PSModulePath = Join-Path $PSHOME 'Modules'
$installRoot = Join-Path ([Environment]::GetFolderPath('ProgramFiles')) 'Ecifircas'
if ((Split-Path -Parent $PSScriptRoot) -ne $installRoot -or (Split-Path -Leaf $PSScriptRoot) -notmatch '^runtime-[a-f0-9]{32}$') { exit 16 }
$root = Join-Path $installRoot "state/$OwnerSid"
$local = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'Ecifircas'
$run = Join-Path $root "sessions/$Session"
$control = Join-Path $local "sessions/$Session"
$journal = Join-Path $root 'adapter.json'
$status = Join-Path $run 'status.txt'
$stop = Join-Path $control 'stop'
if ($AtLogon) { $stop = Join-Path $run 'stop' }
$streamStop = Join-Path $run 'stream-stop'
$reconnectRequest = Join-Path $control 'reconnect'
$engine = Join-Path $PSScriptRoot 'ecifircas-engine.exe'
$interfaceGuid = '{f6a2782c-9474-47ff-9798-df1d9e95a6b7}'
$bluetoothClass = [guid]'e0cbf06c-cd8b-4647-bb8a-263b43f0f974'
$usbClass = [guid]'88bae032-5a81-49f0-bc3d-a4ff138216d6'
$windows = [Environment]::GetFolderPath('Windows')
$pnp = Join-Path ([Environment]::SystemDirectory) 'pnputil.exe'
$infRoot = Join-Path $windows 'INF'
$winusb = Join-Path $infRoot 'winusb.inf'
$mutex = [Threading.Mutex]::new($false, 'Global\Ecifircas-UsbDriver')
$locked = $false
$restore = $false
$errorMessage = $null
$player = $null
$pendingReconnectToken = $null
$sessionOwner = $null
$stateReady = $false
$setupClock = [Diagnostics.Stopwatch]::StartNew()

function Write-State([string]$phase, [string]$detail) {
    [IO.File]::WriteAllText($status, "$phase`n$detail")
}

function Read-StreamPhase([string]$path) {
    try {
        $file=[IO.FileStream]::new($path,[IO.FileMode]::Open,[IO.FileAccess]::Read,([IO.FileShare]::ReadWrite -bor [IO.FileShare]::Delete))
        try {
            $partial=$file.Length -gt 8192
            if($partial){[void]$file.Seek(-8192,[IO.SeekOrigin]::End)}
            $reader=[IO.StreamReader]::new($file)
            try {
                if($partial){[void]$reader.ReadLine()}
                $lines=$reader.ReadToEnd() -split "`r?`n"
                for($i=$lines.Length-1;$i -ge 0;$i--){
                    if($lines[$i] -eq 'ECIFIRCAS_PAUSED'){return 'paused'}
                    if($lines[$i] -match '^ECIFIRCAS_STREAM [A-Za-z0-9 ()-]+ [0-9]+ (Stereo|Dual|Joint|Mono)[A-Za-z ]* [0-9]+ [0-9]+ [0-9]+(?: [0-9]+)?$'){return 'streaming'}
                }
            }finally{$reader.Dispose()}
        }finally{$file.Dispose()}
    }catch [IO.IOException] {} catch [UnauthorizedAccessException] {}
    return $null
}

function Write-SetupStep([string]$step, [string]$detail) {
    Write-State 'preparing' $detail
    [IO.File]::AppendAllText((Join-Path $run 'setup-timing.log'), ($setupClock.ElapsedMilliseconds.ToString() + ' ' + $step + [Environment]::NewLine))
}

function Session-Open {
    $null -ne $sessionOwner -and -not $sessionOwner.HasExited -and -not (Test-Path -LiteralPath $stop)
}

function Write-EngineOutcome([int]$code, [bool]$restart) {
    # Preserve the cause before the next process truncates its redirected logs.
    # Store only fixed classifications and codes, never raw device/error text.
    $reason = if ($restart) { 'settings-reconnect' } elseif ($code -eq 0) { 'completed' } else { 'engine-error' }
    $last = if (Test-Path -LiteralPath $errorLog) { Get-Content -LiteralPath $errorLog -Tail 1 } else { '' }
    if (-not $restart -and $code -ne 0) {
        if ($last -match 'Classic link disconnected \(reason 0x([a-fA-F0-9]{2})\)') { $reason = 'link-disconnected-'+$Matches[1].ToLowerInvariant() }
        elseif ($last -match 'controller ACL transmit credit') { $reason = 'acl-credit-timeout' }
        elseif ($last -eq 'Create BR/EDR ACL link: timed out waiting for controller response') { $reason = 'controller-connect-timeout' }
    }
    $file = Join-Path $run 'engine-outcomes.log'
    $previous = if (Test-Path -LiteralPath $file) { @(Get-Content -LiteralPath $file -Tail 15) } else { @() }
    $line = [DateTime]::UtcNow.ToString('O')+' exit='+$code+' reason='+$reason
    [IO.File]::WriteAllLines($file, [string[]](@($previous)+$line))
}

$script:deviceSnapshot=$null
$script:deviceSnapshotAt=[DateTime]::MinValue
function Property([string]$name) {
    if(-not $script:deviceSnapshot -or ([DateTime]::UtcNow-$script:deviceSnapshotAt).TotalMilliseconds -ge 100){
        $values=@{}
        foreach($entry in [BarrotBinding]::Properties($Instance).GetEnumerator()){$values['DEVPKEY_Device_'+$entry.Key]=$entry.Value}
        $script:deviceSnapshot=$values
        $script:deviceSnapshotAt=[DateTime]::UtcNow
    }
    $key='DEVPKEY_Device_'+$name
    if(-not $script:deviceSnapshot.ContainsKey($key)){throw 'Windows did not return the required adapter metadata.'}
    $script:deviceSnapshot[$key]
}

function Test-Driver([string]$inf, [string]$service) {
    $script:deviceSnapshot=$null
    try { return (Property DriverInfPath) -eq $inf -and (Property Service) -eq $service -and (Property ProblemCode) -eq 0 }
    catch { return $false }
}

function Wait-Driver([string]$inf, [string]$service) {
    $deadline = [DateTime]::UtcNow.AddSeconds(12)
    do {
        if (Test-Driver $inf $service) { return }
        Start-Sleep -Milliseconds 300
    } while ([DateTime]::UtcNow -lt $deadline)
    throw "Windows did not start the adapter with $inf."
}

function Find-WinUsbInterface {
    $deadline = [DateTime]::UtcNow.AddSeconds(12)
    do {
        if (-not (Session-Open)) { return $null }
        $activePath = [BarrotBinding]::ActiveInterface($Instance, [guid]$interfaceGuid)
        if ($activePath) { return $activePath }
        Start-Sleep -Milliseconds 150
    } while ([DateTime]::UtcNow -lt $deadline)
    return $null
}

function Update-StreamStop {
    $reconnect = [IO.File]::Exists($reconnectRequest)
    if ($reconnect) {
        try {
            $token = [IO.File]::ReadAllText($reconnectRequest).Trim()
            $script:pendingReconnectToken = if ($token -match '^[a-fA-F0-9]{32}$') { $token } else { $null }
        } catch { $script:pendingReconnectToken = $null }
        [IO.File]::Delete($reconnectRequest)
    }
    $open = Session-Open
    if (($reconnect -or -not $open) -and -not [IO.File]::Exists($streamStop)) {
        [IO.File]::WriteAllText($streamStop, '')
    }
    return $reconnect -and $open
}

function Install-Model($inf, $description, $class) {
    $result = [BarrotBinding]::Select($Instance, (Join-Path $infRoot $inf), $description, $class, $true)
    $script:deviceSnapshot=$null
    if (-not $result) { throw "Windows could not select the driver model in $inf." }
    $service = if ($inf -eq 'winusb.inf') { 'WinUSB' } else { 'BTHUSB' }
    if ($result -match 'restart=True$' -and -not (Test-Driver $inf $service)) {
        & $pnp /restart-device $Instance | Out-Null
    }
    Wait-Driver $inf $service
}

function Assert-ProtectedDirectory([string]$path) {
    $entry = Get-Item -LiteralPath $path -Force
    $admins = [Security.Principal.SecurityIdentifier]::new('S-1-5-32-544')
    $system = [Security.Principal.SecurityIdentifier]::new('S-1-5-18')
    if (-not $entry.PSIsContainer -or ($entry.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw 'ecifircas state must be stored in an ordinary directory.'
    }
    $acl = Get-Acl -LiteralPath $entry.FullName
    if ($acl.GetOwner([Security.Principal.SecurityIdentifier]) -notin @($admins, $system)) {
        throw 'ecifircas state is not owned by Windows administrators.'
    }
    $readOnly = [int][Security.AccessControl.FileSystemRights]::ReadAndExecute -bor [int][Security.AccessControl.FileSystemRights]::Synchronize
    foreach ($rule in $acl.GetAccessRules($true, $true, [Security.Principal.SecurityIdentifier])) {
        if ($rule.AccessControlType -eq 'Allow' -and $rule.IdentityReference -notin @($admins, $system) -and
            ([int]$rule.FileSystemRights -band (-bnot $readOnly))) {
            throw 'ecifircas state has unexpected write permissions.'
        }
    }
}

function Initialize-State {
    Assert-ProtectedDirectory $installRoot
    Assert-ProtectedDirectory $PSScriptRoot
    $parent = Split-Path -Parent $root
    [IO.Directory]::CreateDirectory($parent) | Out-Null
    Assert-ProtectedDirectory $parent
    if (-not [IO.Directory]::Exists($root)) {
        $admins = [Security.Principal.SecurityIdentifier]::new('S-1-5-32-544')
        $acl = [Security.AccessControl.DirectorySecurity]::new()
        $acl.SetOwner($admins)
        $acl.SetAccessRuleProtection($true, $false)
        foreach ($rule in @(@('S-1-5-32-544','FullControl'), @('S-1-5-18','FullControl'), @($OwnerSid,'ReadAndExecute'), @('S-1-3-4','ReadAndExecute'))) {
            $sid = [Security.Principal.SecurityIdentifier]::new($rule[0])
            $acl.AddAccessRule([Security.AccessControl.FileSystemAccessRule]::new($sid, $rule[1], 'ContainerInherit,ObjectInherit', 'None', 'Allow'))
        }
        [IO.Directory]::CreateDirectory($root, $acl) | Out-Null
    }
    Assert-ProtectedDirectory $root
    $scratch = Join-Path $root 'compiler'
    $sessions = Split-Path -Parent $run
    $bonds = Join-Path $root 'bonds'
    foreach ($directory in @($scratch, $bonds, $sessions, $run)) {
        [IO.Directory]::CreateDirectory($directory) | Out-Null
        Assert-ProtectedDirectory $directory
    }
    $env:TEMP = $env:TMP = $scratch
    $env:ECIFIRCAS_BOND_ROOT = $bonds
    $env:ECIFIRCAS_LEGACY_BONDS = Join-Path $local 'bonds'
}

function Open-DeviceParameters {
    $path = "SYSTEM\CurrentControlSet\Enum\$Instance\Device Parameters"
    $key = [Microsoft.Win32.Registry]::LocalMachine.OpenSubKey($path, $true)
    if (-not $key) { throw 'Windows did not expose the adapter interface registry key.' }
    return $key
}

function Restore-Adapter($saved) {
    # Select the original driver before changing the interface registration. If selecting
    # the package fails, the WinUSB interface remains available for recovery.
    $publishedPath = Join-Path $infRoot $saved.Inf
    $recordedInf = @($saved.BackupFiles | Where-Object { $_.Path -like '*.inf' })
    if ($saved.BackupFiles -and $recordedInf.Count -ne 1) { throw 'The recovery record must identify exactly one original driver INF.' }
    $publishedMatches = Test-Path -LiteralPath $publishedPath
    if ($publishedMatches -and $recordedInf.Count -eq 1) {
        $publishedMatches = (Get-FileHash -LiteralPath $publishedPath -Algorithm SHA256).Hash -eq $recordedInf[0].Hash
    }
    if (-not $publishedMatches -or (Property Service) -ne 'BTHUSB' -or (Property DriverInfPath) -ne $saved.Inf) {
        if ($publishedMatches) {
            Install-Model $saved.Inf $saved.Description $bluetoothClass
        } else {
            if (-not $saved.BackupFiles) { throw 'The original driver package is missing and this recovery record has no verified backup.' }
            $backupDirectory = $saved.Inf
            if ($saved.BackupDirectory) {
                if ($saved.BackupDirectory -notmatch '^oem[0-9]+\.inf-[a-f0-9]{32}$') { throw 'Invalid original driver backup directory.' }
                $backupDirectory = $saved.BackupDirectory
            }
            $backup = Join-Path $root ('driver-backup/' + $backupDirectory)
            Assert-ProtectedDirectory $backup
            $backupPrefix = [IO.Path]::GetFullPath($backup) + [IO.Path]::DirectorySeparatorChar
            foreach ($file in $saved.BackupFiles) {
                $path = [IO.Path]::GetFullPath((Join-Path $backup $file.Path))
                if (-not $path.StartsWith($backupPrefix,[StringComparison]::OrdinalIgnoreCase) -or
                    (Get-Item -LiteralPath $path -Force).Attributes -band [IO.FileAttributes]::ReparsePoint -or
                    (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -ne $file.Hash) {
                    throw 'The Bluetooth driver backup failed verification.'
                }
            }
            $driver = @($saved.BackupFiles | Where-Object { $_.Path -like '*.inf' })
            if ($driver.Count -ne 1) { throw 'The backup must contain exactly one original INF.' }
            $driverPath = Join-Path $backup $driver[0].Path
            & $pnp /add-driver $driverPath | Out-Null
            if ($LASTEXITCODE) { throw 'Windows could not stage the verified Bluetooth backup.' }
            $result = [BarrotBinding]::Select($Instance,$driverPath,$saved.Description,$bluetoothClass,$true)
            if (-not $result) {
                throw 'Windows could not bind the verified Bluetooth backup.'
            }
            if ($result -match 'restart=True$') { & $pnp /restart-device $Instance | Out-Null }
            $deadline = [DateTime]::UtcNow.AddSeconds(12)
            do {
                $published = Property DriverInfPath
                if ($published -match '^oem[0-9]+\.inf$' -and (Property Service) -eq 'BTHUSB') { break }
                Start-Sleep -Milliseconds 300
            } while ([DateTime]::UtcNow -lt $deadline)
            if ($published -notmatch '^oem[0-9]+\.inf$' -or
                (Get-FileHash -LiteralPath (Join-Path $infRoot $published) -Algorithm SHA256).Hash -ne $driver[0].Hash) {
                throw 'Windows did not publish the expected Bluetooth driver.'
            }
            Wait-Driver $published 'BTHUSB'
        }
    }
    else { Wait-Driver $saved.Inf 'BTHUSB' }
    $key = Open-DeviceParameters
    try {
        if ($saved.Legacy) {
            $remaining = @($key.GetValue('DeviceInterfaceGUIDs', [string[]]@()) | Where-Object { $_ -ne $interfaceGuid })
            if ($remaining.Count) { $key.SetValue('DeviceInterfaceGUIDs', [string[]]$remaining, [Microsoft.Win32.RegistryValueKind]::MultiString) }
            else { $key.DeleteValue('DeviceInterfaceGUIDs', $false) }
        } elseif ($saved.HadInterfaces) {
            $key.SetValue('DeviceInterfaceGUIDs', [string[]]@($saved.Interfaces), [Microsoft.Win32.RegistryValueKind]::MultiString)
        } else {
            $key.DeleteValue('DeviceInterfaceGUIDs', $false)
        }
    } finally { $key.Dispose() }
    [IO.File]::Delete($journal)
}

try {
    Initialize-State
    $stateReady = $true
    Write-SetupStep 'session-ready' 'Checking playback ownership.'
    $catalogPath=Join-Path $PSScriptRoot 'controllers.csv'
    if((Get-Item -LiteralPath $catalogPath).Length -gt 16384){throw 'Invalid controller catalog.'}
    $catalog=@(Import-Csv -LiteralPath $catalogPath)
    if($catalog.Count -eq 0 -or $catalog.Count -gt 128){throw 'Invalid controller catalog.'}
    $ids=@($catalog|ForEach-Object {if($_.vendor -notmatch '^[0-9a-f]{4}$' -or $_.product -notmatch '^[0-9a-f]{4}$'){throw 'Invalid controller catalog.'};'VID_'+$_.vendor+'&PID_'+$_.product})
    $pattern='\AUSB\\(?:'+(($ids|ForEach-Object {[regex]::Escape($_)}) -join '|')+')\\[A-Za-z0-9&_.-]+\z'
    if ($Instance -notmatch $pattern) {
        throw 'Select a supported Bluetooth USB adapter.'
    }
    try { $locked = $mutex.WaitOne(0) }
    catch [Threading.AbandonedMutexException] { $locked = $true }
    if (-not $locked) { throw 'Another ecifircas session is using the adapter.' }
    if ($AtLogon -and $Action -ne 'play') {
        throw 'Background playback requires its own scheduled process.'
    }
    $binding=Join-Path $PSScriptRoot 'ecifircas-binding.dll'
    if(Test-Path -LiteralPath $binding){[void][Reflection.Assembly]::LoadFrom($binding)}
    else {Add-Type -Path (Join-Path $PSScriptRoot 'BarrotBinding.cs')}
    if ($Action -ne 'restore') {
        $nativeService=Get-Service -Name 'EcifircasNativeLab' -ErrorAction SilentlyContinue
        if ($nativeService -and ($nativeService.Status -ne 'Stopped' -or $nativeService.StartType -eq 'Automatic')) {
            throw 'Switch to USB in ecifircas Connection settings first. Native playback must release the headphones before USB can take the adapter.'
        }
        Write-SetupStep 'native-check' 'Checking that Windows playback has released the headphones.'
        $nativeBound = [BarrotBinding]::HasNativeHeadsetBinding()
        if ($nativeBound) { throw 'The native headphone driver is still bound. Finish the playback mode switch in Connection settings and restart Windows if setup requests it. Pairing again will not fix this.' }
        # The hidden scheduled launcher supplies its own lifetime. Older direct
        # scheduled PowerShell actions keep running until the protected stop file.
        if ($AtLogon -and $Owner -eq 0 -and $OwnerStarted -eq 0) {
            $Owner = $PID
            $OwnerStarted = (Get-Process -Id $PID).StartTime.ToFileTimeUtc()
        }
        if ($Owner -le 0 -or $OwnerStarted -le 0) { throw 'ecifircas playback requires the launching app.' }
        $sessionOwner = [Diagnostics.Process]::GetProcessById($Owner)
        # Keep the native handle so an unrelated process cannot inherit the session on PID reuse.
        [void]$sessionOwner.Handle
        if ($sessionOwner.StartTime.ToFileTimeUtc() -ne $OwnerStarted -or -not (Session-Open)) {
            throw 'The ecifircas session closed before the adapter was prepared.'
        }
    }
    $deadline = [DateTime]::UtcNow.AddSeconds(12)
    while (-not [BarrotBinding]::IsPresent($Instance)) {
        if ($Action -ne 'restore' -and -not (Session-Open)) { return }
        if ([DateTime]::UtcNow -ge $deadline) {
            throw 'Windows could not find the selected USB Bluetooth adapter. Check that it is plugged into the same port.'
        }
        Start-Sleep -Milliseconds 400
    }


    $saved = $null
    Write-SetupStep 'adapter-present' 'Checking the adapter recovery record.'
    if (Test-Path -LiteralPath $journal) {
        $saved = Get-Content -LiteralPath $journal -Raw | ConvertFrom-Json
        if ($saved.Instance -ne $Instance -or $saved.Inf -notmatch '^(?:oem[0-9]+|bth)\.inf$' -or -not $saved.Description) {
            throw 'The saved adapter recovery record belongs to another device or is invalid.'
        }
    }
    $orphanBarrot=$Action -eq 'restore' -and $Instance -match '^USB\\VID_33FA&PID_001[02]\\' -and (Property Service) -eq 'WinUSB'
    if(-not $saved -and -not $orphanBarrot -and [guid](Property ClassGuid) -ne $bluetoothClass){
        throw 'The selected interface is not a Windows Bluetooth radio. Wi-Fi and other interfaces must remain on their existing drivers.'
    }
    if ($Action -eq 'restore') {
        if (-not $saved -and $Instance -match '^USB\\VID_33FA&PID_001[02]\\' -and
            (Property Service) -eq 'WinUSB') {
            $package = Get-WindowsDriver -Online | Where-Object {
                $_.Driver -match '^oem[0-9]+\.inf$' -and $_.ClassName -eq 'Bluetooth' -and
                [IO.Path]::GetFileName($_.OriginalFileName) -eq 'brbtusb_54.inf' -and
                $_.ProviderName -like 'Barrot Technology*'
            } | Sort-Object Date, Version -Descending | Select-Object -First 1
            if ($package) {
                $saved = @{ Inf = $package.Driver; Description = 'BARROT Bluetooth 5.4 Adapter'; Legacy = $true }
            }
        }
        if (-not $saved) { throw 'There is no ecifircas driver installation to restore.' }
        $restore = $true
    } else {
        if (-not $Address -or -not (Test-Path -LiteralPath $engine)) {
            throw 'Select headphones and rebuild the application bundle if the audio engine is missing.'
        }
        if ($Action -in @('play','pair')) {
            if($Codec -eq 'aac' -and -not(Test-Path -LiteralPath (Join-Path $PSScriptRoot 'ecifircas-aac.dll'))){throw 'This bundle does not contain AAC. Rebuild with -IncludeAac.'}
            if($Codec -eq 'lhdc-v5' -and -not(Test-Path -LiteralPath (Join-Path $PSScriptRoot 'ecifircas-lhdc-v5.dll'))){throw 'This bundle does not contain LHDC V5. Rebuild with -IncludeLhdc.'}
            if ($Codec -in @('opus','opus-pipewire') -and -not (Test-Path -LiteralPath (Join-Path $PSScriptRoot 'ecifircas-opus.dll'))) {
                throw 'This bundle does not contain the Opus encoder. Rebuild with -IncludeOpus.'
            }
            if ($Codec -in @('sbc','sbc-xq') -and -not (Test-Path -LiteralPath (Join-Path $PSScriptRoot 'ecifircas-sbc.dll'))) {
                throw 'The Windows bundle is missing the SBC encoder.'
            }
            if ($Codec -in @('aptx','aptx-hd') -and -not (Test-Path -LiteralPath (Join-Path $PSScriptRoot 'ecifircas-aptx.dll'))) {
                throw 'The Windows bundle is missing the aptX encoder.'
            }
            $mix = & $engine --audio-format
            if ($LASTEXITCODE -or $mix -notlike '*supported (*') {
                throw 'Choose a 48 kHz stereo output in Windows Sound settings before starting playback.'
            }
        }
        Write-State 'preparing' 'Preparing the selected Bluetooth adapter…'
        if ($saved -and (Test-Driver $saved.Inf 'BTHUSB')) {
            # A previous session can leave its journal when Windows has already rebound the stock driver.
            $restore = $true
            Restore-Adapter $saved
            $restore = $false
            $saved = $null
        }
        if (-not $saved) {
            $originalInf = Property DriverInfPath
            $description = Property DriverDesc
            if ($originalInf -notmatch '^(?:oem[0-9]+|bth)\.inf$' -or (Property Service) -ne 'BTHUSB') {
                throw 'The adapter needs a restorable Windows Bluetooth driver before ecifircas can use it.'
            }
            if ((Get-AuthenticodeSignature (Join-Path $windows 'System32/drivers/winusb.sys')).Status -ne 'Valid' -or
                -not [BarrotBinding]::Select($Instance, (Join-Path $infRoot $originalInf), $description, $bluetoothClass, $false)) {
                throw 'Windows could not verify the driver and its restore model.'
            }
            if ($originalInf -ne 'bth.inf') {
                Write-SetupStep 'driver-backup' 'Saving the Windows Bluetooth driver for recovery.'
                $backupRoot = Join-Path $root 'driver-backup'
                [IO.Directory]::CreateDirectory($backupRoot) | Out-Null
                Assert-ProtectedDirectory $backupRoot
                # OEM INF numbers can be reused after package removal. Keep each
                # transaction's export separate from earlier retained backups.
                $backupDirectory = $originalInf + '-' + $Session
                $backup = Join-Path $backupRoot $backupDirectory
                [IO.Directory]::CreateDirectory($backup) | Out-Null
                Assert-ProtectedDirectory $backup
                & $pnp /export-driver $originalInf $backup | Out-Null
                if ($LASTEXITCODE -or -not (Get-ChildItem -LiteralPath $backup -Filter '*.inf' -Recurse -File)) {
                    throw 'Windows could not back up the original Bluetooth driver.'
                }
            }
            $key = Open-DeviceParameters
            try {
                $hadInterfaces = $key.GetValueNames() -contains 'DeviceInterfaceGUIDs'
                if ($hadInterfaces -and $key.GetValueKind('DeviceInterfaceGUIDs') -ne 'MultiString') {
                    throw 'The adapter has an unexpected interface registry format.'
                }
                $before = @($key.GetValue('DeviceInterfaceGUIDs', [string[]]@()))
                $backupFiles = @()
                if ($originalInf -ne 'bth.inf') {
                    $backupFiles = @(Get-ChildItem -LiteralPath $backup -Recurse -File | ForEach-Object {
                        @{ Path = $_.FullName.Substring($backup.Length + 1); Hash = (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash }
                    })
                }
                $saved = @{ Instance = $Instance; Inf = $originalInf; Description = $description; HadInterfaces = $hadInterfaces; Interfaces = $before; BackupFiles = $backupFiles; BackupDirectory = $backupDirectory }
                $temp = "$journal.$Session.tmp"
                [IO.File]::WriteAllText($temp, ($saved | ConvertTo-Json -Compress))
                [IO.File]::Move($temp, $journal)
                $restore = $true
                $key.SetValue('DeviceInterfaceGUIDs', [string[]]@($before + $interfaceGuid | Select-Object -Unique), [Microsoft.Win32.RegistryValueKind]::MultiString)
            } finally { $key.Dispose() }
            Write-SetupStep 'binding-winusb' 'Preparing the adapter for USB playback.'
            try { Install-Model 'winusb.inf' 'WinUsb Device' $usbClass }
            catch { throw "Windows could not switch the adapter to ecifircas. Disconnect Bluetooth audio devices in Windows and try again. $($_.Exception.Message)" }
        } else {
            $restore = $true
            Wait-Driver 'winusb.inf' 'WINUSB'
        }
        $path = Find-WinUsbInterface
        if (-not $path) { throw 'Windows has not activated the USB playback interface. Restore Windows Bluetooth and restart Windows if requested.' }
        Write-SetupStep 'interface-active' 'The adapter is ready. Opening the headphone audio connection.'
        $quote = { param($s) '"' + $s + '"' }
        $options = @('--loopback', $Bitrate, '--codec', $Codec, '--diag', '--stop-file', (&$quote $streamStop), '--bitrate-file', (&$quote (Join-Path $control 'bitrate')))
        $arguments = if ($Action -eq 'pair') { @('--pair',$Address,'--yes','--replace-bond') } else { @('--avdtp',$Address) }
        $audioLog = Join-Path $run 'audio.log'
        $errorLog = Join-Path $run 'error.log'
        $keepWaiting = $Action -eq 'play'
        $pairRetryUntil = $null
        $usbRetries = 0
        Write-State 'connecting' 'Connecting to the selected headphones…'
        while (Session-Open) {
            [IO.File]::Delete($streamStop)
            $restartStream = $false
            $player = Start-Process -FilePath $engine -WorkingDirectory $PSScriptRoot -ArgumentList (@((&$quote $path)) + $arguments + $options) -WindowStyle Hidden -PassThru -RedirectStandardOutput $audioLog -RedirectStandardError $errorLog
            # Windows PowerShell can lose the exit code unless the handle is opened before waiting.
            [void]$player.Handle
            if ($script:pendingReconnectToken) {
                try {
                    $acknowledgement = Join-Path $control 'reconnect-ack'
                    $acknowledgementTemp = $acknowledgement + '.tmp'
                    [IO.File]::WriteAllText($acknowledgementTemp, $script:pendingReconnectToken, [Text.Encoding]::ASCII)
                    if ([IO.File]::Exists($acknowledgement)) { [IO.File]::Replace($acknowledgementTemp, $acknowledgement, $null) }
                    else { [IO.File]::Move($acknowledgementTemp, $acknowledgement) }
                    $script:pendingReconnectToken = $null
                } catch { Write-Warning 'The audio reconnect could not be acknowledged.' }
            }
            $stopAt = $null
            $streamPhase=$null
            $nextStreamRead=[DateTime]::MinValue
            while (-not $player.WaitForExit(250)) {
                if (Update-StreamStop) {
                    $restartStream = $true
                    Write-State 'reconnecting' 'Reopening audio with the new settings. The USB adapter remains with ecifircas.'
                }
                if(-not $restartStream -and (Session-Open) -and [DateTime]::UtcNow -ge $nextStreamRead){
                    $nextStreamRead=[DateTime]::UtcNow.AddSeconds(1)
                    $phase=Read-StreamPhase $audioLog
                    if($phase -and $phase -ne $streamPhase){
                        $streamPhase=$phase
                        if($phase -eq 'streaming'){Write-State 'streaming' 'USB audio is playing.'}
                        else{Write-State 'paused' 'Headphone playback is paused.'}
                    }
                }
                if ($restartStream -or -not (Session-Open)) {
                    if (-not $stopAt) {
                        $seconds = if ($restartStream -or (Test-Path -LiteralPath $stop)) { 35 } else { 3 }
                        $stopAt = [DateTime]::UtcNow.AddSeconds($seconds)
                    }
                    if ([DateTime]::UtcNow -ge $stopAt) { $player.Kill(); $player.WaitForExit(); break }
                }
            }
            $engineExit = $player.ExitCode
            try { Write-EngineOutcome $engineExit $restartStream } catch { Write-Warning 'Could not retain the playback exit summary.' }
            $identityLine = Select-String -LiteralPath $audioLog -Pattern '^ECIFIRCAS_CONTROLLER ([a-fA-F0-9]{12})$' | Select-Object -Last 1
            if ($identityLine) {
                $identityPath = Join-Path $root 'controllers.json'
                $identities = @{}
                if (Test-Path -LiteralPath $identityPath) {
                    $record = Get-Content -LiteralPath $identityPath -Raw | ConvertFrom-Json
                    foreach ($property in $record.PSObject.Properties) { $identities[$property.Name] = $property.Value }
                }
                $identities[$Instance] = $identityLine.Matches[0].Groups[1].Value.ToLowerInvariant()
                $identityTemp = Join-Path $root ('controllers-' + $Session + '.tmp')
                [IO.File]::WriteAllText($identityTemp, ($identities | ConvertTo-Json -Compress))
                if ([IO.File]::Exists($identityPath)) { [IO.File]::Replace($identityTemp,$identityPath,[NullString]::Value) }
                else { [IO.File]::Move($identityTemp,$identityPath) }
            }
            $player.Dispose()
            $player = $null
            if (-not $keepWaiting -and
                (Select-String -LiteralPath $audioLog -Pattern '^ECIFIRCAS_BOND_SAVED$' -Quiet)) {
                $keepWaiting = $true
                $arguments = @('--avdtp',$Address)
            }
            if (-not (Session-Open)) { break }
            if ($restartStream -and $engineExit -eq 0) {
                $arguments = @('--avdtp',$Address)
                $keepWaiting = $true
                Write-State 'connecting' 'Reconnecting audio without returning the adapter to Windows.'
                continue
            }
            if (-not $engineExit) { break }
            $message = Get-Content -LiteralPath $errorLog -Tail 1
            $headsetUnavailable = Select-String -LiteralPath $audioLog -Pattern '^ECIFIRCAS_HEADSET_UNAVAILABLE$' -Quiet
            $adapterUnavailable = Select-String -LiteralPath $audioLog -Pattern '^ECIFIRCAS_ADAPTER_UNAVAILABLE$' -Quiet
            $adapterUnavailable = $adapterUnavailable -or ($keepWaiting -and
                $message -eq 'Create BR/EDR ACL link: timed out waiting for controller response')
            if (Select-String -LiteralPath $audioLog -Pattern '^ECIFIRCAS_(HEADSET_UNAVAILABLE$|STREAM )' -Quiet) { $usbRetries = 0 }
            $linkLost = $message -match 'Classic link disconnected \(reason 0x(?:08|13|14|15|16|22)\)|controller ACL transmit credit'
            $pairRejected = -not $keepWaiting -and $message -match '^Classic Bluetooth pairing: Controller\([56]\)$'
            if ($pairRejected -and -not $pairRetryUntil) { $pairRetryUntil = [DateTime]::UtcNow.AddSeconds(90) }
            $retryPair = $pairRejected -and [DateTime]::UtcNow -lt $pairRetryUntil
            $retryAdapter = $adapterUnavailable -and $usbRetries -lt 3
            if (-not ($headsetUnavailable -or ($keepWaiting -and $linkLost) -or $retryPair -or $retryAdapter)) {
                if ($message) { throw $message }
                throw "The audio engine stopped with error $engineExit."
            }
            Clear-Content -LiteralPath $audioLog
            $detail = if ($retryAdapter) { 'Reopening the Bluetooth adapter…' }
                elseif ($keepWaiting) { 'ecifircas will connect when your headphones are on and in range.' }
                else { 'Put your headphones in pairing mode. ecifircas will connect when they are ready.' }
            Write-State 'waiting' $detail
            for ($pause = 0; $pause -lt 8 -and (Session-Open); $pause++) { Start-Sleep -Milliseconds 250 }
            if ($retryAdapter -and (Session-Open)) {
                $usbRetries += 1
                if ($usbRetries -eq 2 -and (Test-Driver 'winusb.inf' 'WinUSB')) {
                    & $pnp /restart-device $Instance | Out-Null
                }
                $currentPath = Find-WinUsbInterface
                if (-not $currentPath) { throw 'The USB playback interface is no longer active. Restore Windows Bluetooth before retrying.' }
                $path = $currentPath
            }
        }
    }
} catch {
    $errorMessage = $_.Exception.Message
} finally {
    try {
        if ($null -ne $player) {
            try {
                if (-not $player.HasExited) {
                    $player.Kill()
                    $player.WaitForExit()
                }
            } finally { $player.Dispose() }
        }
    } catch {
        $errorMessage = "The audio engine did not stop cleanly. $($_.Exception.Message)"
    } finally {
        if ($restore -and $saved) {
            try { Write-State 'restoring' 'Restoring Windows Bluetooth…' } catch {}
            try { Restore-Adapter $saved }
            catch {
                $recoveryError = "Windows Bluetooth needs recovery. $($_.Exception.Message)"
                $errorMessage = if ($errorMessage) { "$errorMessage $recoveryError" } else { $recoveryError }
            }
        }
        try {
            if ($stateReady) {
                if ($errorMessage) { Write-State 'error' $errorMessage }
                else { Write-State 'stopped' 'Windows Bluetooth is ready.' }
            }
        } finally {
            if ($null -ne $sessionOwner) { $sessionOwner.Dispose() }
            if ($locked) { $mutex.ReleaseMutex() }
            $mutex.Dispose()
        }
    }
}
if ($errorMessage) {
    if (-not $stateReady) { exit 17 }
    exit 1
}
