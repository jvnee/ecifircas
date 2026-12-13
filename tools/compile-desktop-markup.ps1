[CmdletBinding()]
param([Parameter(Mandatory)][string]$Xaml,[Parameter(Mandatory)][string]$AssemblyName)
$ErrorActionPreference='Stop'
if($AssemblyName -notmatch '^[A-Za-z0-9_.-]+$'){throw 'Use an assembly filename without a path.'}
$source=(Resolve-Path -LiteralPath $Xaml).Path
$framework=Join-Path $env:windir 'Microsoft.NET/Framework64/v4.0.30319'
$root=Split-Path -Parent $PSScriptRoot
$output=Join-Path $root ('target/compiled-markup/'+[Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $output -Force|Out-Null
$project=Join-Path $output 'markup.proj'
$logical=[IO.Path]::GetFileName($source)
$xml=@'
<Project ToolsVersion="4.0" xmlns="http://schemas.microsoft.com/developer/msbuild/2003">
 <UsingTask TaskName="Microsoft.Build.Tasks.Windows.MarkupCompilePass1" AssemblyFile="FRAMEWORK\WPF\PresentationBuildTasks.dll" />
 <ItemGroup>
  <Page Include="SOURCE"><Link>LOGICAL</Link></Page>
  <Refs Include="FRAMEWORK\WPF\WindowsBase.dll;FRAMEWORK\WPF\PresentationCore.dll;FRAMEWORK\WPF\PresentationFramework.dll;FRAMEWORK\System.Xaml.dll;FRAMEWORK\System.dll;FRAMEWORK\mscorlib.dll" />
 </ItemGroup>
 <Target Name="Compile">
  <MarkupCompilePass1 AssemblyName="IDENTITY" OutputType="Library" Language="C#" RootNamespace="" OutputPath="OUTPUT\" PageMarkup="@(Page)" References="@(Refs)" XamlDebuggingInformation="false" />
 </Target>
</Project>
'@
foreach($pair in @(@('FRAMEWORK',$framework),@('SOURCE',$source),@('LOGICAL',$logical),@('IDENTITY',$AssemblyName),@('OUTPUT',$output))){$xml=$xml.Replace($pair[0],[Security.SecurityElement]::Escape($pair[1]))}
[IO.File]::WriteAllText($project,$xml,[Text.UTF8Encoding]::new($false))
$messages=& (Join-Path $framework 'MSBuild.exe') $project /nologo /t:Compile /v:minimal 2>&1
if($LASTEXITCODE){throw "Desktop markup compilation failed: $($messages -join [Environment]::NewLine)"}
$baml=Join-Path $output ([IO.Path]::ChangeExtension($logical,'baml'))
$resources=Join-Path $output ($AssemblyName+'.g.resources')
$writer=[Resources.ResourceWriter]::new($resources)
try{
    $stream=[IO.File]::OpenRead($baml)
    try{$writer.AddResource([IO.Path]::GetFileName($baml).ToLowerInvariant(),$stream,$false);$writer.Generate()}finally{$stream.Dispose()}
}finally{$writer.Dispose()}
Write-Output $resources
