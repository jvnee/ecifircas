$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$run=Join-Path $root ('target/engine-outcome-check/'+[Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Force -Path $run|Out-Null
$errorLog=Join-Path $run 'error.log'
$tokens=$null;$errors=$null
$ast=[Management.Automation.Language.Parser]::ParseFile((Join-Path $root 'app/Session.ps1'),[ref]$tokens,[ref]$errors)
if($errors.Count){throw 'USB worker syntax errors'}
$function=$ast.Find({param($node)$node -is [Management.Automation.Language.FunctionDefinitionAst] -and $node.Name -eq 'Write-EngineOutcome'},$true)
if(-not $function){throw 'Missing persistent engine outcome recording'}
. ([scriptblock]::Create($function.Extent.Text))
$file=Join-Path $run 'engine-outcomes.log'
Set-Content $errorLog 'Classic link disconnected (reason 0x08).'
Write-EngineOutcome 1 $false
if((Get-Content $file -Tail 1) -notmatch 'exit=1 reason=link-disconnected-08$'){throw 'Disconnect cause was lost'}
Set-Content $errorLog 'Timed out waiting for a controller ACL transmit credit.'
Write-EngineOutcome 1 $false
if((Get-Content $file -Tail 1) -notmatch 'reason=acl-credit-timeout$'){throw 'Credit failure was lost'}
Write-EngineOutcome 0 $true
if((Get-Content $file -Tail 1) -notmatch 'reason=settings-reconnect$'){throw 'Requested restart was misclassified'}
Set-Content $errorLog 'private-device-name pairing-key-fixture private-path-fixture'
for($i=0;$i -lt 30;$i++){Write-EngineOutcome 1 $false}
$saved=@(Get-Content $file)
if($saved.Count -ne 16){throw 'Outcome history grew beyond its bound'}
if(($saved -join '') -match 'private-|pairing-key'){throw 'Raw private error text reached the summary'}
Clear-Content $errorLog
if((Get-Content $file -Tail 1) -notmatch 'reason=engine-error$'){throw 'Clearing redirected logs erased the outcome'}
'USB engine exit causes survived log clearing; history bounded to 16 summaries; raw error text excluded. No Bluetooth action performed.'
