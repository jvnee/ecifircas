[CmdletBinding()]
param([int]$Runs=3,[switch]$CompiledMarkup)
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$output=Join-Path $root 'target/app-workload'
$framework=Join-Path $env:windir 'Microsoft.NET/Framework64/v4.0.30319'
$refs=@('System.Xaml.dll','System.IO.Compression.dll','System.IO.Compression.FileSystem.dll','System.ServiceProcess.dll','System.Windows.Forms.dll','System.Drawing.dll','System.Net.Http.dll','System.Web.Extensions.dll')|ForEach-Object{"/reference:$(Join-Path $framework $_)"}
$refs+=@('WindowsBase.dll','PresentationCore.dll','PresentationFramework.dll')|ForEach-Object{"/reference:$(Join-Path $framework "WPF/$_")"}
$utf8=[Text.UTF8Encoding]::new($false)
foreach($mode in 'reference','optimized'){
    $folder=Join-Path $output $mode
    New-Item -ItemType Directory -Force -Path $folder|Out-Null
    $sources=@(Get-ChildItem (Join-Path $root 'app/native') -Filter '*.cs' -File|Select-Object -ExpandProperty FullName)
    $sources+=@((Join-Path $root 'app/HeadphoneBattery.cs'),(Join-Path $root 'app/branding/BrandMotion.cs'),(Join-Path $PSScriptRoot 'measure-app-workload.cs'))
    $copies=foreach($source in $sources){
        $text=[IO.File]::ReadAllText($source)
        if($mode-eq 'reference'){
            switch([IO.Path]::GetFileName($source)){
                'PlaybackPanel.cs'{$text=$text.Replace('ulong stamp=PreferenceStamp(reply.Preferences)','InvalidateView();ulong stamp=PreferenceStamp(reply.Preferences)')}
                'DesktopCompanion.cs'{$text=$text.Replace('var devices=topology.Read();','topology.Invalidate();var devices=topology.Read();')}
                'DesktopShell.cs'{$text=$text.Replace('this.window=window;DesktopMotion.Register(window);','this.window=window;((Border)window.FindName("EqualizerHost")).Child=new EqualizerEditor(window).View;DesktopMotion.Register(window);')}
                'AppLanguages.cs'{
                    $text=$text.Replace('if(window.IsVisible && language!=0)Walk(window,true);','if(window.IsVisible)Walk(window);')
                    $text=$text.Replace('if(language!=0)timer.Start();window.IsVisibleChanged+=(s,e)=>{if(window.IsVisible && language!=0){Walk(window,true);timer.Start();}else timer.Stop();};','timer.Start();')
                }
            }
        }
        $destination=Join-Path $folder ([IO.Path]::GetFileName($source));[IO.File]::WriteAllText($destination,$text,$utf8);$destination
    }
    $exe=Join-Path $folder 'workload.exe'
    $compiledResource=@()
    if($CompiledMarkup -and $mode -eq 'optimized'){
        $markup=& (Join-Path $PSScriptRoot 'compile-desktop-markup.ps1') -Xaml (Join-Path $root 'app/native/Setup.xaml') -AssemblyName 'workload'
        $compiledResource=@("/resource:$markup,workload.g.resources")
    }
    & (Join-Path $framework 'csc.exe') /nologo /optimize+ /platform:x64 /main:MeasureAppWorkload "/out:$exe" @refs @compiledResource "/resource:$root/app/native/Setup.xaml,Setup.xaml" @copies
    if($LASTEXITCODE){throw "Could not build $mode workload."}
}
$results=[Collections.Generic.List[object]]::new()
for($run=0;$run-lt $Runs;$run++){
    # Alternate order so warm OS caches do not always favour the optimized build.
    foreach($mode in $(if($run%2-eq 0){@('reference','optimized')}else{@('optimized','reference')})){
        $folder=Join-Path $output $mode;$record=Join-Path $folder ("run-$run.json")
        $process=Start-Process -FilePath (Join-Path $folder 'workload.exe') -ArgumentList ('"'+$record+'"') -WindowStyle Hidden -PassThru
        if(-not $process.WaitForExit(30000)){Stop-Process -Id $process.Id;throw 'The interface benchmark exceeded its deadline.'}
        if($process.ExitCode-ne 0 -or -not(Test-Path -LiteralPath $record)){throw "$mode interface benchmark failed."}
        $row=Get-Content -LiteralPath $record -Raw|ConvertFrom-Json
        $row|Add-Member NoteProperty mode $mode;$row|Add-Member NoteProperty run $run;$results.Add($row)
        "$mode run $run completed."
    }
}
$results|ConvertTo-Json -Depth 4|Set-Content (Join-Path $output 'measurements.json') -Encoding utf8
foreach($metric in 'startup_to_first_content_ms','idle_cpu_ms','private_memory_bytes','settings_navigation_median_ms','first_equalizer_open_ms'){
    $before=@($results|Where-Object mode -eq 'reference'|ForEach-Object {$_.$metric}|Sort-Object)
    $after=@($results|Where-Object mode -eq 'optimized'|ForEach-Object {$_.$metric}|Sort-Object)
    $index=[int][Math]::Floor($Runs/2)
    [pscustomobject]@{metric=$metric;reference=$before[$index];optimized=$after[$index];ratio=if($after[$index]-gt 0){$before[$index]/$after[$index]}else{$null}}
}
