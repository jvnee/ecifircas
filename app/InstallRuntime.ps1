$ErrorActionPreference = 'Stop'
if(Get-Service -Name 'OpenLDACNativeLab' -ErrorAction SilentlyContinue) {
    exit 24
}
$env:PSModulePath = Join-Path $PSHOME 'Modules'
$root = Join-Path ([Environment]::GetFolderPath('ProgramFiles')) 'Ecifircas'
$administrators = [Security.Principal.SecurityIdentifier]::new('S-1-5-32-544')
$system = [Security.Principal.SecurityIdentifier]::new('S-1-5-18')
$users = [Security.Principal.SecurityIdentifier]::new('S-1-5-32-545')
$ownerRights = [Security.Principal.SecurityIdentifier]::new('S-1-3-4')

function Assert-ProtectedDirectory([string]$path) {
    $directory = Get-Item -LiteralPath $path -Force
    if (-not $directory.PSIsContainer -or ($directory.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw 'ecifircas runtime path must be an ordinary directory.'
    }
    $acl = $directory.GetAccessControl()
    if (-not $acl.AreAccessRulesProtected -or $acl.GetOwner([Security.Principal.SecurityIdentifier]) -ne $administrators) {
        throw 'An existing ecifircas directory has unexpected permissions.'
    }
    $allowedRead = [int][Security.AccessControl.FileSystemRights]::ReadAndExecute -bor [int][Security.AccessControl.FileSystemRights]::Synchronize
    foreach ($rule in $acl.GetAccessRules($true, $true, [Security.Principal.SecurityIdentifier])) {
        if ($rule.AccessControlType -eq 'Allow' -and $rule.IdentityReference -notin @($administrators, $system) -and
            ([int]$rule.FileSystemRights -band (-bnot $allowedRead))) {
            throw 'An existing account can change the ecifircas runtime.'
        }
    }
}

function New-ProtectedDirectory([string]$path) {
    $acl = [Security.AccessControl.DirectorySecurity]::new()
    $acl.SetOwner($administrators)
    $acl.SetAccessRuleProtection($true, $false)
    foreach ($sid in @($administrators, $system, $users, $ownerRights)) {
        $rights = if ($sid -in @($users, $ownerRights)) { 'ReadAndExecute' } else { 'FullControl' }
        $acl.AddAccessRule([Security.AccessControl.FileSystemAccessRule]::new($sid, $rights, 'ContainerInherit,ObjectInherit', 'None', 'Allow'))
    }
    [IO.Directory]::CreateDirectory($path, $acl) | Out-Null
}

$failureCode=20
try {
    if ($runtimeId -notmatch '^runtime-[a-f0-9]{32}$' -or -not $expected.ContainsKey('Session.ps1') -or
        -not $expected.ContainsKey('BarrotBinding.cs') -or -not $expected.ContainsKey('ecifircas-engine.exe')) { exit 2 }
    foreach($name in $expected.Keys){
        if($name -notmatch '^[A-Za-z0-9][A-Za-z0-9._-]{0,95}$' -or $expected[$name] -notmatch '^[A-Fa-f0-9]{64}$'){exit 2}
    }
    if (-not [IO.Directory]::Exists($root)) { New-ProtectedDirectory $root }
    Assert-ProtectedDirectory $root
    $runtime = Join-Path $root $runtimeId
    $previous = $null
    if ([IO.Directory]::Exists($runtime)) {
        Assert-ProtectedDirectory $runtime
        $valid = $true
        foreach ($name in $expected.Keys) {
            $file = Get-Item -LiteralPath (Join-Path $runtime $name) -ErrorAction SilentlyContinue
            if (-not $file -or $file.PSIsContainer -or ($file.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
                $valid = $false
                break
            }
            $acl = $file.GetAccessControl()
            $allowedRead = [int][Security.AccessControl.FileSystemRights]::ReadAndExecute -bor [int][Security.AccessControl.FileSystemRights]::Synchronize
            foreach ($rule in $acl.GetAccessRules($true,$true,[Security.Principal.SecurityIdentifier])) {
                if ($rule.AccessControlType -eq 'Allow' -and $rule.IdentityReference -notin @($administrators,$system) -and
                    ([int]$rule.FileSystemRights -band (-bnot $allowedRead))) { $valid = $false }
            }
            if ($acl.GetOwner([Security.Principal.SecurityIdentifier]) -ne $administrators -or
                (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash -ne $expected[$name]) { $valid = $false }
        }
        if ($valid) { exit 0 }
    }
    $staging = Join-Path $root ('staging-' + [Guid]::NewGuid().ToString('N'))
    New-ProtectedDirectory $staging
    $sha = [Security.Cryptography.SHA256]::Create()
    try {
        foreach ($name in $expected.Keys) {
            $failureCode=21
            $file = Join-Path $source $name
            $input = [IO.File]::OpenRead($file)
            try {
                if ($input.Length -gt 16MB) { throw 'Unexpected runtime file size.' }
                $buffer = [IO.MemoryStream]::new()
                try { $input.CopyTo($buffer); $bytes = $buffer.ToArray() } finally { $buffer.Dispose() }
            } finally { $input.Dispose() }
            $digest = [BitConverter]::ToString($sha.ComputeHash($bytes)).Replace('-','')
            if ($digest -ne $expected[$name]) { throw 'Runtime file changed after setup started.' }
            $destination = Join-Path $staging $name
            $failureCode=22
            [IO.File]::WriteAllBytes($destination, $bytes)
            $fileAcl = [IO.File]::GetAccessControl($destination)
            $fileAcl.SetOwner($administrators)
            [IO.File]::SetAccessControl($destination, $fileAcl)
        }
        if ([IO.Directory]::Exists($runtime)) {
            $failureCode=23
            # Retain damaged files for recovery. A running process may prevent the rename.
            $previous = Join-Path $root ('damaged-' + [Guid]::NewGuid().ToString('N'))
            [IO.Directory]::Move($runtime, $previous)
        }
        $failureCode=23
        try { [IO.Directory]::Move($staging, $runtime) }
        catch {
            if ($previous -and -not [IO.Directory]::Exists($runtime)) { [IO.Directory]::Move($previous, $runtime) }
            throw
        }
    } finally { $sha.Dispose() }
} catch { exit $failureCode }
