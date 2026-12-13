# Read the last protected setup failure through an elevated, read-only diagnostic.
$ErrorActionPreference='Stop'
$body=@'
$ErrorActionPreference='Stop'
$root=Join-Path ([Environment]::GetFolderPath('ProgramFiles')) 'Ecifircas'
$entry=Get-Item -LiteralPath $root -Force
$admins=[Security.Principal.SecurityIdentifier]::new('S-1-5-32-544')
if(($entry.Attributes -band [IO.FileAttributes]::ReparsePoint) -or $entry.GetAccessControl().GetOwner([Security.Principal.SecurityIdentifier]) -ne $admins){exit 2}
$logs=Join-Path ([Environment]::GetFolderPath('CommonApplicationData')) 'Ecifircas'
$latest=Get-ChildItem -LiteralPath $logs -Filter 'setup-*.txt' -File | Sort-Object LastWriteTime -Descending | Select-Object -First 1
if(-not $latest -or $latest.Length -gt 65536 -or ($latest.Attributes -band [IO.FileAttributes]::ReparsePoint)){exit 3}
$text=[IO.File]::ReadAllText($latest.FullName)
$text=$text -replace '[A-Za-z]:\\Users\\[^\r\n]+','<local path>' -replace 'BTHENUM\\[^\s]+','<headset>' -replace 'S-1-5-21-[0-9-]+','<account>'
$destination=Join-Path $root ('mode-diagnostic-'+[Guid]::NewGuid().ToString('N')+'.txt')
$bytes=[Text.Encoding]::UTF8.GetBytes($text)
$file=[IO.FileStream]::new($destination,[IO.FileMode]::CreateNew,[IO.FileAccess]::Write)
try{$file.Write($bytes,0,$bytes.Length)}finally{$file.Dispose()}
$acl=[IO.File]::GetAccessControl($destination);$acl.SetOwner($admins);[IO.File]::SetAccessControl($destination,$acl)
'@
$encoded=[Convert]::ToBase64String([Text.Encoding]::Unicode.GetBytes($body))
$process=Start-Process -FilePath "$env:windir/System32/WindowsPowerShell/v1.0/powershell.exe" -ArgumentList @('-NoProfile','-NonInteractive','-EncodedCommand',$encoded) -Verb RunAs -WindowStyle Hidden -PassThru
$process.WaitForExit()
if($process.ExitCode){throw 'The protected diagnostic could not be read.'}
$root=Join-Path ([Environment]::GetFolderPath('ProgramFiles')) 'Ecifircas'
$result=Get-ChildItem -LiteralPath $root -Filter 'mode-diagnostic-*.txt' -File|Sort-Object LastWriteTime -Descending|Select-Object -First 1
Get-Content -LiteralPath $result.FullName
