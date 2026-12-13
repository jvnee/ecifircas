[CmdletBinding()]
param([string]$Bundle='target/ecifircas-fixed/usb')
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$source=(Resolve-Path -LiteralPath $Bundle).Path
$staging=Join-Path $root ('target/runtime-copy-check/'+[Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Force -Path $staging|Out-Null
$expected=@{}
foreach($line in Get-Content -LiteralPath (Join-Path $source 'runtime-hashes.txt')){$parts=$line -split ' ',2;$expected[$parts[0]]=$parts[1]}
$tokens=$null;$errors=$null
$ast=[Management.Automation.Language.Parser]::ParseFile((Join-Path $root 'app/InstallRuntime.ps1'),[ref]$tokens,[ref]$errors)
if($errors.Count){throw 'Installer syntax is invalid.'}
$copy=$ast.Find({param($node)$node -is [Management.Automation.Language.ForEachStatementAst] -and $node.Variable.VariablePath.UserPath -eq 'name' -and $node.Body.Extent.Text.Contains('[IO.File]::OpenRead')},$true)
if(-not $copy){throw 'Could not find the production runtime-copy loop.'}
# Execute the real copy and verification logic in a disposable workspace folder.
# Only file ownership uses the test user's SID; no protected installation is touched.
$administrators=[Security.Principal.WindowsIdentity]::GetCurrent().User
$sha=[Security.Cryptography.SHA256]::Create()
try{& ([scriptblock]::Create($copy.Extent.Text))}finally{$sha.Dispose()}
foreach($name in $expected.Keys){
 $path=Join-Path $staging $name
 if(-not(Test-Path -LiteralPath $path)){throw "Installer omitted a required runtime component: $name"}
 if((Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -ne $expected[$name]){throw "Installer copied the wrong bytes: $name"}
}
$componentCount=$expected.Count
# A manifest match must be required before any component is published.
$source=Join-Path $staging 'tampered-source'
New-Item -ItemType Directory -Path $source|Out-Null
$expected=@{'ecifircas-engine.exe'=$expected['ecifircas-engine.exe']}
[IO.File]::WriteAllText((Join-Path $source 'ecifircas-engine.exe'),'changed after setup started')
$staging=Join-Path $staging 'rejected-copy'
New-Item -ItemType Directory -Path $staging|Out-Null
$sha=[Security.Cryptography.SHA256]::Create()
$rejected=$false
try{& ([scriptblock]::Create($copy.Extent.Text))}catch{if($_.Exception.Message -notlike '*Runtime file changed after setup started*'){throw};$rejected=$true}finally{$sha.Dispose()}
if(-not $rejected -or @(Get-ChildItem -LiteralPath $staging -File).Count){throw 'The installer copied a component that did not match its manifest.'}
"Production installer copied all $componentCount manifest components and rejected changed bytes before writing them. No protected installation was changed."
