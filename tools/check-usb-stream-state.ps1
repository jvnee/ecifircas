$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$tokens=$null;$errors=$null
$ast=[Management.Automation.Language.Parser]::ParseFile((Join-Path $root 'app/Session.ps1'),[ref]$tokens,[ref]$errors)
$definition=$ast.Find({param($node)$node -is [Management.Automation.Language.FunctionDefinitionAst] -and $node.Name -eq 'Read-StreamPhase'},$true)
if(-not $definition){throw 'Missing worker live-stream state reader.'}
. ([scriptblock]::Create($definition.Extent.Text))
$fixture=Join-Path $root ('target/stream-state-'+[guid]::NewGuid().ToString('N')+'.log')
try{
    [IO.File]::WriteAllText($fixture,'')
    if(Read-StreamPhase $fixture){throw 'Empty log reported streaming.'}
    [IO.File]::WriteAllText($fixture,"ECIFIRCAS_STREAM AAC 48000 Stereo 154 256 16 157`nECIFIRCAS_DIAG good`n")
    if((Read-StreamPhase $fixture) -ne 'streaming'){throw 'Recovered stream stayed waiting.'}
    [IO.File]::AppendAllText($fixture,"ECIFIRCAS_PAUSED`n")
    if((Read-StreamPhase $fixture) -ne 'paused'){throw 'Pause retained stale streaming state.'}
    [IO.File]::AppendAllText($fixture,"ECIFIRCAS_STREAM AAC 48000 Stereo 154 256 16 157`n")
    if((Read-StreamPhase $fixture) -ne 'streaming'){throw 'Resume did not restore streaming state.'}
    [IO.File]::WriteAllText($fixture,('x'*20000)+"ECIFIRCAS_STREAM AAC 48000 Stereo 154 256 16 157`n")
    if(Read-StreamPhase $fixture){throw 'Partial log line was treated as telemetry.'}
    [IO.File]::AppendAllText($fixture,"ECIFIRCAS_STREAM AAC 48000 Stereo 154 256 16 157`n")
    if((Read-StreamPhase $fixture) -ne 'streaming'){throw 'Bounded tail lost a complete telemetry line.'}
    'USB worker state follows live stream, pause and resume; partial tail lines excluded.'
}finally{[IO.File]::Delete($fixture)}
