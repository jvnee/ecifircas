[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Instance,
    [Parameter(Mandatory)][string]$BaselineSource,
    [ValidateRange(3,21)][int]$Runs=5
)
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$output=Join-Path $root ('target/adapter-preparation/'+[Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Force -Path $output|Out-Null
$baseline=(Resolve-Path -LiteralPath $BaselineSource).Path
$framework=Join-Path $env:windir 'Microsoft.NET/Framework64/v4.0.30319'
$dll=Join-Path $output 'ecifircas-binding.dll'
& (Join-Path $framework 'csc.exe') /nologo /target:library /platform:x64 /optimize+ "/out:$dll" (Join-Path $root 'app/BarrotBinding.cs')
if($LASTEXITCODE){throw 'Adapter helper compilation failed.'}
$worker=Join-Path $output 'measure.ps1'
$code=@'
param([string]$Mode,[string]$Source,[string]$Dll,[string]$Identity,[string]$Record)
$ErrorActionPreference='Stop'
$instance=[Text.Encoding]::Unicode.GetString([Convert]::FromBase64String($Identity))
$watch=[Diagnostics.Stopwatch]::StartNew()
if($Mode -eq 'before'){Add-Type -Path $Source}else{[void][Reflection.Assembly]::LoadFrom($Dll)}
$load=$watch.Elapsed.TotalMilliseconds
$watch.Restart()
if($Mode -eq 'before'){$present=$null -ne (Get-PnpDevice -PresentOnly -InstanceId $instance -ErrorAction Stop)}
else{$present=[BarrotBinding]::IsPresent($instance)}
$query=$watch.Elapsed.TotalMilliseconds
if(-not $present){throw 'The selected device disappeared during the measurement.'}
[ordered]@{mode=$Mode;helper_load_ms=$load;presence_query_ms=$query;present=$present}|ConvertTo-Json|Set-Content -LiteralPath $Record -Encoding utf8
'@
[IO.File]::WriteAllText($worker,$code,[Text.UTF8Encoding]::new($false))
$identity=[Convert]::ToBase64String([Text.Encoding]::Unicode.GetBytes($Instance))
$powershell=Join-Path ([Environment]::SystemDirectory) 'WindowsPowerShell/v1.0/powershell.exe'
$results=@()
for($run=0;$run -lt $Runs;$run++){
    foreach($mode in $(if($run%2 -eq 0){@('before','after')}else{@('after','before')})){
        $record=Join-Path $output ("$mode-$run.json")
        $arguments=@('-NoProfile','-ExecutionPolicy','Bypass','-File',('"'+$worker+'"'),'-Mode',$mode,'-Source',('"'+$baseline+'"'),'-Dll',('"'+$dll+'"'),'-Identity',$identity,'-Record',('"'+$record+'"'))
        $watch=[Diagnostics.Stopwatch]::StartNew()
        $process=Start-Process -FilePath $powershell -ArgumentList $arguments -WindowStyle Hidden -PassThru
        if(-not $process.WaitForExit(20000)){Stop-Process -Id $process.Id;throw 'The read-only preparation comparison exceeded its deadline.'}
        if($process.ExitCode -ne 0 -or -not(Test-Path -LiteralPath $record)){throw 'The read-only preparation comparison failed.'}
        $row=Get-Content -LiteralPath $record -Raw|ConvertFrom-Json
        $row|Add-Member NoteProperty process_elapsed_ms $watch.Elapsed.TotalMilliseconds
        $row|Add-Member NoteProperty run $run
        $results+=$row
        "$mode run $run completed."
    }
}
$results|ConvertTo-Json -Depth 3|Set-Content (Join-Path $output 'measurements.json') -Encoding utf8
foreach($metric in 'helper_load_ms','presence_query_ms','process_elapsed_ms'){
    $before=@($results|Where-Object mode -eq 'before'|ForEach-Object {$_.$metric}|Sort-Object)
    $after=@($results|Where-Object mode -eq 'after'|ForEach-Object {$_.$metric}|Sort-Object)
    $middle=[int][Math]::Floor($Runs/2)
    [pscustomobject]@{metric=$metric;before=$before[$middle];after=$after[$middle];ratio=$before[$middle]/$after[$middle]}
}
'Scope: read-only helper loading and presence lookup in fresh Windows PowerShell processes. Driver handoff and Bluetooth connection are excluded.'
