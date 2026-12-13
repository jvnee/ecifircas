$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$tokens=$null;$errors=$null
$ast=[Management.Automation.Language.Parser]::ParseFile((Join-Path $root 'app/Session.ps1'),[ref]$tokens,[ref]$errors)
if($errors.Count){throw 'The USB worker has syntax errors.'}
$function=$ast.Find({param($node)$node -is [Management.Automation.Language.FunctionDefinitionAst] -and $node.Name -eq 'Find-WinUsbInterface'},$true)
if(-not $function){throw 'The production USB interface lookup is missing.'}
Add-Type @'
using System;
public static class InterfaceFixture {
    public static int Calls;
    public static string Instance;
    public static Guid Type;
    public static string ActiveInterface(string instance,Guid type){
        Instance=instance;Type=type;Calls++;
        return Calls<3?null:@"\\?\USB#fixture#{f6a2782c-9474-47ff-9798-df1d9e95a6b7}";
    }
}
'@
# Substitute only the Windows interface API; exercise the worker's actual wait.
. ([scriptblock]::Create($function.Extent.Text.Replace('[BarrotBinding]','[InterfaceFixture]')))
function Start-Sleep {param([int]$Milliseconds)}
function Session-Open {return $true}
$Instance='USB\VID_33FA&PID_0010\fixture'
$interfaceGuid='{f6a2782c-9474-47ff-9798-df1d9e95a6b7}'
$path=Find-WinUsbInterface
if(-not $path -or [InterfaceFixture]::Calls -ne 3 -or [InterfaceFixture]::Instance -ne $Instance -or [InterfaceFixture]::Type -ne [guid]$interfaceGuid){throw 'The USB worker did not wait for the selected active interface.'}
function Session-Open {return $false}
$before=[InterfaceFixture]::Calls
if((Find-WinUsbInterface) -or [InterfaceFixture]::Calls -ne $before){throw 'A stopped USB session continued discovering interfaces.'}
'Production USB interface lookup waited for activation, stayed scoped to one adapter and respected cancellation. No driver was changed.'
