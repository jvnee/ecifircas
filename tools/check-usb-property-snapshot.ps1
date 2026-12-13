$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$tokens=$null;$errors=$null
$ast=[Management.Automation.Language.Parser]::ParseFile((Join-Path $root 'app/Session.ps1'),[ref]$tokens,[ref]$errors)
if($errors.Count){throw 'USB worker syntax is invalid.'}
foreach($name in 'Property','Test-Driver'){
    $function=$ast.Find({param($n)$n -is [Management.Automation.Language.FunctionDefinitionAst] -and $n.Name -eq $name},$true)
    . ([scriptblock]::Create($function.Extent.Text.Replace('[BarrotBinding]::Properties($Instance)','(Get-FixtureProperties $Instance)')))
}
$Instance='fixture-adapter';$script:calls=0;$script:deviceSnapshot=$null;$script:deviceSnapshotAt=[DateTime]::MinValue
$script:inf='bth.inf';$script:service='BTHUSB';$script:missing=$false
function Get-FixtureProperties {
    param($InstanceId)
    if($InstanceId -ne $Instance){throw 'Adapter property lookup is not exact.'}
    $script:calls++
    $values=@{DriverInfPath=$script:inf;DriverDesc='fixture';ClassGuid='fixture';ProblemCode=0}
    if(-not $script:missing){$values.Service=$script:service}
    return $values
}
if((Property DriverInfPath) -ne 'bth.inf' -or (Property Service) -ne 'BTHUSB' -or (Property ProblemCode) -ne 0 -or $script:calls -ne 1){throw 'A single adapter snapshot was not reused.'}
$script:inf='winusb.inf';$script:service='WinUSB'
if(-not(Test-Driver 'winusb.inf' 'WinUSB') -or $script:calls -ne 2){throw 'Driver verification reused stale metadata across a driver change.'}
$script:deviceSnapshotAt=[DateTime]::UtcNow.AddSeconds(-1)
[void](Property Service)
if($script:calls -ne 3){throw 'Adapter snapshot did not expire.'}
$script:missing=$true
if(Test-Driver 'winusb.inf' 'WinUSB'){throw 'Missing driver metadata was accepted.'}
'Adapter properties are batched, short-lived, refreshed for driver verification and fail closed on missing metadata. No device was accessed.'
