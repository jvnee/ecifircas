$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$fixture=Join-Path $root ('target/stream-restart-check/'+[Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Force -Path $fixture|Out-Null
$tokens=$null;$errors=$null
$ast=[Management.Automation.Language.Parser]::ParseFile((Join-Path $root 'app/Session.ps1'),[ref]$tokens,[ref]$errors)
if($errors.Count){throw 'The USB worker has syntax errors.'}
$function=$ast.Find({param($node)$node -is [Management.Automation.Language.FunctionDefinitionAst] -and $node.Name -eq 'Update-StreamStop'},$true)
. ([scriptblock]::Create($function.Extent.Text))
$reconnectRequest=Join-Path $fixture 'reconnect'
$streamStop=Join-Path $fixture 'stream-stop'
$stop=Join-Path $fixture 'stop'
$script:open=$true
function Session-Open {return $script:open}
if((Update-StreamStop) -or (Test-Path -LiteralPath $streamStop)){throw 'An idle session was stopped.'}
[IO.File]::WriteAllText($reconnectRequest,'')
if(-not(Update-StreamStop) -or -not(Test-Path -LiteralPath $streamStop) -or (Test-Path -LiteralPath $reconnectRequest) -or (Test-Path -LiteralPath $stop)){throw 'An audio restart stopped the entire adapter session or lost its request.'}
if(Update-StreamStop){throw 'One reconnect request was repeated.'}
[IO.File]::Delete($streamStop)
$script:open=$false
[IO.File]::WriteAllText($reconnectRequest,'')
if((Update-StreamStop) -or -not(Test-Path -LiteralPath $streamStop)){throw 'A closed session restarted audio instead of stopping it.'}
'Audio-only reconnect, one-shot requests and session cancellation passed. No adapter or service was changed.'
