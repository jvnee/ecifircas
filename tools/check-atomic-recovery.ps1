$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$fixture=Join-Path $root ('target/atomic-recovery-check/'+[Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Force -Path $fixture|Out-Null
$tokens=$null;$errors=$null
$ast=[Management.Automation.Language.Parser]::ParseFile((Join-Path $root 'app/native/Setup.ps1'),[ref]$tokens,[ref]$errors)
$save=$ast.Find({param($node)$node -is [Management.Automation.Language.FunctionDefinitionAst] -and $node.Name -eq 'Save-NativeRecovery'},$true)
if(-not $save){throw 'Native recovery save function is missing.'}
. ([scriptblock]::Create($save.Extent.Text))
$recoveryPath=Join-Path $fixture 'native-recovery.json'
$trustRecord=@{Phase='PreparingUsb';Added=@()}
Save-NativeRecovery
$trustRecord.Phase='Usb';Save-NativeRecovery
$restored=Get-Content -LiteralPath $recoveryPath -Raw|ConvertFrom-Json
if($restored.Phase -ne 'Usb'){throw 'The recovery update was lost.'}
$trustRecord.Phase='Native';Save-NativeRecovery
$restored=Get-Content -LiteralPath $recoveryPath -Raw|ConvertFrom-Json
if($restored.Phase -ne 'Native' -or @(Get-ChildItem -LiteralPath $fixture -Filter '*.tmp').Count){throw 'Atomic recovery replacement left stale state.'}
$session=[Management.Automation.Language.Parser]::ParseFile((Join-Path $root 'app/Session.ps1'),[ref]$tokens,[ref]$errors)
$identitySave=$session.Find({param($node)$node -is [Management.Automation.Language.IfStatementAst] -and $node.Extent.Text.StartsWith('if ([IO.File]::Exists($identityPath))')},$true)
if(-not $identitySave){throw 'Controller identity save operation is missing.'}
$identityPath=Join-Path $fixture 'controllers.json';$identityTemp=Join-Path $fixture 'controllers.tmp'
foreach($value in 1,2){[IO.File]::WriteAllText($identityTemp,('{"revision":'+$value+'}'));& ([scriptblock]::Create($identitySave.Extent.Text))}
if((Get-Content -LiteralPath $identityPath -Raw|ConvertFrom-Json).revision -ne 2){throw 'Controller identity replacement was lost.'}
'The production recovery function created and replaced its journal repeatedly. No driver or protected machine state was changed.'
