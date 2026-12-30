#Requires -Version 5.1
#Requires -RunAsAdministrator
[CmdletBinding(DefaultParameterSetName = 'Install')]
param(
    [Parameter(Mandatory, ParameterSetName = 'Install')]
    [ValidatePattern('^\{0\.0\.0\.00000000\}\.\{[0-9a-f]{8}-(?:[0-9a-f]{4}-){3}[0-9a-f]{12}\}$')]
    [string] $EndpointId,
    [Parameter(Mandatory, ParameterSetName = 'Remove')]
    [switch] $Remove
)

$ErrorActionPreference = 'Stop'
$serviceName = 'EcifircasNativeLab'
$programFiles = Get-Item -LiteralPath ([Environment]::GetFolderPath('ProgramFiles'))
if ($programFiles.Attributes -band [IO.FileAttributes]::ReparsePoint) {
    throw 'Program Files must be an ordinary directory for the lab service.'
}
$root = Join-Path $programFiles.FullName 'Ecifircas Native Lab'
$installed = Join-Path $root 'profile-service.exe'
$runtimeFiles = @(
    'profile-service.exe',
    'ecifircas-sbc.dll',
    'ecifircas-aptx.dll',
    'ecifircas-sony-ldac.dll',
    'ecifircas-aac.dll',
    'ecifircas-lhdc-v5.dll'
)
$service = Get-Service -Name $serviceName -ErrorAction SilentlyContinue

function Remove-ServiceFiles {
    if (-not (Test-Path -LiteralPath $root)) { return }
    $directory = Get-Item -LiteralPath $root -Force
    $acl = $directory.GetAccessControl()
    $admins = [Security.Principal.SecurityIdentifier]::new('S-1-5-32-544')
    $system = [Security.Principal.SecurityIdentifier]::new('S-1-5-18')
    if (($directory.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
        $acl.GetOwner([Security.Principal.SecurityIdentifier]) -notin @($admins,$system)) {
        throw 'The service directory needs manual review before cleanup.'
    }
    foreach ($name in $runtimeFiles) {
        [IO.File]::Delete((Join-Path $root $name))
    }
    if ([IO.Directory]::GetFileSystemEntries($root).Length -eq 0) {
        [IO.Directory]::Delete($root, $false)
    } else {
        Write-Warning 'The service runtime was removed. Unrecognized files were preserved in the service directory; review them before reinstalling.'
    }
}

if ($Remove) {
    if (-not $service) {
        Remove-ServiceFiles
        Write-Output 'The native lab service is already absent.'
        return
    }
    try {
        $key = "HKLM:\SYSTEM\CurrentControlSet\Services\$serviceName"
        $image = Get-ItemPropertyValue -LiteralPath $key -Name ImagePath
        $expected = '^' + [regex]::Escape('"' + $installed + '" --service-lab-endpoint ') +
            '"\{0\.0\.0\.00000000\}\.\{[0-9a-f]{8}-(?:[0-9a-f]{4}-){3}[0-9a-f]{12}\}"$'
        if ($image -notmatch $expected) {
            throw 'The service belongs to a different installation.'
        }
        if ($service.Status -ne 'Stopped') {
            if ($service.Status -ne 'StopPending') { $service.Stop() }
            $service.WaitForStatus('Stopped', [TimeSpan]::FromSeconds(30))
        }
    } finally {
        $service.Dispose()
    }
    & (Join-Path ([Environment]::SystemDirectory) 'sc.exe') delete $serviceName
    if ($LASTEXITCODE) { throw 'Windows did not remove the native lab service.' }
    Remove-ServiceFiles
    Write-Output 'The native lab service was removed.'
    return
}

if ($service) {
    $service.Dispose()
    throw 'The native lab service is already registered.'
}
# Check the installed endpoint's PnP identity before the service opens it at boot.
$endpoint = Get-PnpDevice -PresentOnly -Class AudioEndpoint -InstanceId "SWD\MMDEVAPI\$EndpointId"
if ($endpoint.Status -ne 'OK' -or $endpoint.FriendlyName -notmatch ' \((ecifircas|Ecifircas) Audio\)$') {
    throw 'Select the ecifircas Audio render endpoint on this test machine.'
}
function Preserve-ServiceArchive([string]$path) {
    $directory = Get-Item -LiteralPath $path -Force
    if (-not $directory.PSIsContainer -or ($directory.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw 'The old service folder is redirected. Review it before reinstalling.'
    }
    $acl = $directory.GetAccessControl()
    $trusted = @('S-1-5-32-544','S-1-5-18')
    if (-not $acl.AreAccessRulesProtected -or $acl.GetOwner([Security.Principal.SecurityIdentifier]).Value -notin $trusted) {
        throw 'The old service folder has unexpected permissions.'
    }
    foreach ($rule in $acl.GetAccessRules($true,$true,[Security.Principal.SecurityIdentifier])) {
        if ($rule.AccessControlType -eq 'Allow' -and $rule.IdentityReference.Value -notin $trusted) {
            throw 'The old service folder permits unexpected access.'
        }
    }
    foreach ($file in $directory.GetFileSystemInfos()) {
        if (($file.Attributes -band ([IO.FileAttributes]::Directory -bor [IO.FileAttributes]::ReparsePoint)) -or
            $file.Name -notmatch '^(?:capture-update-[a-f0-9]{32}\.(?:backup|json)|performance-[a-f0-9]{32}(?:\.\d+)?\.(?:accepted|candidate|rollback)(?:\.backup)?)$') {
            throw 'The service folder still contains other files. Finish removal before reinstalling.'
        }
    }
    $archive = $path + '.saved-' + [Guid]::NewGuid().ToString('N')
    [IO.Directory]::Move($path,$archive)
    Write-Output "Saved the previous service backups in $archive"
}
if (Test-Path -LiteralPath $root) { Preserve-ServiceArchive $root }

# The service runs as LocalSystem. Protect its image from changes by normal users.
$acl = [Security.AccessControl.DirectorySecurity]::new()
$admins = [Security.Principal.SecurityIdentifier]::new('S-1-5-32-544')
$system = [Security.Principal.SecurityIdentifier]::new('S-1-5-18')
$acl.SetOwner($admins)
$acl.SetAccessRuleProtection($true, $false)
foreach ($sid in @($admins, $system)) {
    $rule = [Security.AccessControl.FileSystemAccessRule]::new(
        $sid, 'FullControl', 'ContainerInherit,ObjectInherit', 'None', 'Allow')
    $acl.AddAccessRule($rule)
}

[IO.Directory]::CreateDirectory($root, $acl) | Out-Null
$directory = Get-Item -LiteralPath $root -Force
$installedAcl = $directory.GetAccessControl()
if (($directory.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
    -not $installedAcl.AreAccessRulesProtected -or
    $installedAcl.GetOwner([Security.Principal.SecurityIdentifier]) -ne $admins) {
    throw 'The native lab service directory could not be secured.'
}
foreach ($rule in $installedAcl.GetAccessRules($true, $true, [Security.Principal.SecurityIdentifier])) {
    if ($rule.AccessControlType -eq 'Allow' -and $rule.IdentityReference -notin @($admins, $system)) {
        throw 'An unprivileged account has access to the native lab service directory.'
    }
}
try {
    foreach ($name in $runtimeFiles) {
        $payload = Join-Path $PSScriptRoot $name
        if ($name -eq 'profile-service.exe' -or (Test-Path -LiteralPath $payload)) {
            [IO.File]::Copy($payload, (Join-Path $root $name), $false)
        }
    }
    $fileAcl = [IO.File]::GetAccessControl($installed)
    $fileAcl.SetOwner($admins)
    [IO.File]::SetAccessControl($installed, $fileAcl)
    & $installed --check-endpoint $EndpointId
    if ($LASTEXITCODE) { throw 'The ecifircas render preflight did not pass.' }
    $command = '"{0}" --service-lab-endpoint "{1}"' -f $installed, $EndpointId
    New-Service -Name $serviceName -BinaryPathName $command -StartupType Automatic `
        -DependsOn @('AudioEndpointBuilder', 'Audiosrv') -DisplayName 'ecifircas playback' | Out-Null
} catch {
    if (-not (Get-Service -Name $serviceName -ErrorAction SilentlyContinue)) {
        Remove-ServiceFiles
    }
    throw
}
Write-Output 'The service is registered to start at boot in this test installation.'
