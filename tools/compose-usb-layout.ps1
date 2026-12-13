param([string]$Output)
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
if(-not $Output){$Output=Join-Path $root 'app/Main.xaml'}
[xml]$layout=Get-Content -LiteralPath (Join-Path $root 'app/native/Setup.xaml') -Raw
[xml]$engine=Get-Content -LiteralPath (Join-Path $root 'app/UsbEngine.xaml') -Raw
$p='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
$x='http://schemas.microsoft.com/winfx/2006/xaml'
$ns=[Xml.XmlNamespaceManager]::new($layout.NameTable);$ns.AddNamespace('p',$p);$ns.AddNamespace('x',$x)
$en=[Xml.XmlNamespaceManager]::new($engine.NameTable);$en.AddNamespace('p',$p);$en.AddNamespace('x',$x)
# Legacy controller names stay private to its backend view. The visible desktop
# is always composed from the native shell instead of maintaining a second copy.
$text=$engine.OuterXml
$names=@($engine.SelectNodes('//*[@x:Name and not(ancestor::p:ControlTemplate)]',$en)|ForEach-Object {$_.GetAttribute('Name',$x)})
foreach($name in $names){if($name -eq 'SbcBitpool'){continue};$text=$text.Replace('x:Name="'+$name+'"','x:Name="UsbEngine_'+$name+'"').Replace('ElementName='+$name+'}','ElementName=UsbEngine_'+$name+'}').Replace('ElementName='+$name+',','ElementName=UsbEngine_'+$name+',')}
$engine.LoadXml($text)
$resources=$layout.SelectSingleNode('/p:Window/p:Window.Resources',$ns)
$legacyResources=$layout.CreateElement('ResourceDictionary',$p)
foreach($entry in $engine.SelectSingleNode('/p:Window/p:Window.Resources',$en).ChildNodes){[void]$legacyResources.AppendChild($layout.ImportNode($entry,$true))}
$backend=$layout.ImportNode($engine.SelectSingleNode('/p:Window/p:Grid',$en),$true)
$backend.SetAttribute('Visibility','Collapsed')
$gridResources=$layout.CreateElement('Grid.Resources',$p);[void]$gridResources.AppendChild($legacyResources);[void]$backend.PrependChild($gridResources)
[void]$layout.SelectSingleNode('/p:Window/p:Grid',$ns).AppendChild($backend)
$status=$layout.SelectSingleNode('//*[@x:Name="ConnectionState"]',$ns)
$mainFeedback=$layout.CreateElement('TextBlock',$p);$mainFeedback.SetAttribute('Name',$x,'UsbPlaybackFeedback')|Out-Null
$mainFeedback.SetAttribute('Foreground','{DynamicResource Muted}');$mainFeedback.SetAttribute('TextWrapping','Wrap');$mainFeedback.SetAttribute('FontSize','12');$mainFeedback.SetAttribute('LineHeight','19');$mainFeedback.SetAttribute('Margin','0,8,12,0')
[void]$status.ParentNode.ParentNode.AppendChild($mainFeedback)
$restoreMain=$layout.CreateElement('Button',$p);$restoreMain.SetAttribute('Name',$x,'UsbRestoreWindows')|Out-Null;$restoreMain.SetAttribute('Content','Restore Windows Bluetooth');$restoreMain.SetAttribute('HorizontalAlignment','Left');$restoreMain.SetAttribute('Margin','0,14,0,0');$restoreMain.SetAttribute('ToolTip','Stop USB playback and return this adapter to Windows Bluetooth.');[void]$layout.SelectSingleNode('//*[@x:Name="SettingsHost"]',$ns).ParentNode.AppendChild($restoreMain)
# Move connection selectors and the protected USB setup actions into Connection.
$connection=$layout.SelectSingleNode('//*[@x:Name="SectionDevices"]/p:StackPanel',$ns)
$connection.RemoveAll()
$modeHost=$layout.CreateElement('Border',$p);$modeHost.SetAttribute('Name',$x,'PlaybackModeHost')|Out-Null;[void]$connection.AppendChild($modeHost)
$compat=$layout.CreateElement('Border',$p);$compat.SetAttribute('Background','{DynamicResource Surface}');$compat.SetAttribute('CornerRadius','15');$compat.SetAttribute('Padding','20');$compat.SetAttribute('Margin','0,0,0,18')
$compatBody=$layout.CreateElement('StackPanel',$p);$compatTitle=$layout.CreateElement('TextBlock',$p);$compatTitle.SetAttribute('Text','Adapter compatibility');$compatTitle.SetAttribute('FontSize','15');$compatTitle.SetAttribute('FontWeight','SemiBold');[void]$compatBody.AppendChild($compatTitle)
$compatText=$layout.CreateElement('TextBlock',$p);$compatText.SetAttribute('Name',$x,'AdapterCompatibility')|Out-Null;$compatText.SetAttribute('Text','Checking the Bluetooth adapters on this PC...');$compatText.SetAttribute('TextWrapping','Wrap');$compatText.SetAttribute('Foreground','{DynamicResource Muted}');$compatText.SetAttribute('Margin','0,10,0,0');$compatText.SetAttribute('LineHeight','19');[void]$compatBody.AppendChild($compatText);[void]$compat.AppendChild($compatBody);[void]$connection.AppendChild($compat)
$intro=$layout.CreateElement('Border',$p);$intro.SetAttribute('Background','{DynamicResource Surface}');$intro.SetAttribute('CornerRadius','15');$intro.SetAttribute('Padding','20');$intro.SetAttribute('Margin','0,0,0,18')
$steps=$layout.CreateElement('StackPanel',$p)
foreach($line in @('Set up USB playback','1. Choose your physical Bluetooth adapter and headphones below. Pair in Windows first if the headphones are not listed.','2. Disconnect the headphones in Windows Bluetooth. For the first connection, put them in pairing mode and choose Pair and play.','3. Approve the Windows setup prompt. No native driver installation or Test Mode is required.','4. Play music through your usual Windows output. Keep ecifircas in the tray while listening.','The selected adapter stops serving Windows Bluetooth during playback. Exit or Restore Windows Bluetooth returns it. USB pairing may require pairing again in Windows before native playback works.')){
 $text=$layout.CreateElement('TextBlock',$p);$text.SetAttribute('Text',$line);$text.SetAttribute('TextWrapping','Wrap');$text.SetAttribute('LineHeight','20');$text.SetAttribute('Margin','0,0,0,10');$text.SetAttribute('Foreground','{DynamicResource Muted}');[void]$steps.AppendChild($text)
}
$bluetooth=$layout.CreateElement('Button',$p);$bluetooth.SetAttribute('Name',$x,'UsbWindowsBluetooth')|Out-Null;$bluetooth.SetAttribute('Content','Windows Bluetooth');$bluetooth.SetAttribute('HorizontalAlignment','Left');[void]$steps.AppendChild($bluetooth)
[void]$intro.AppendChild($steps);$gettingStarted=$layout.CreateElement('Expander',$p);$gettingStarted.SetAttribute('Header','First time with USB?');$gettingStarted.SetAttribute('Margin','0,0,0,18');[void]$gettingStarted.AppendChild($intro);[void]$connection.AppendChild($gettingStarted)
$devices=$engine.SelectNodes('/p:Window/p:Grid/p:ScrollViewer/p:Grid/p:StackPanel',$en)[0]
$visible=$layout.ImportNode($devices,$true)
$visible.SetAttribute('Margin','0,0,0,16')
# Use the imported nodes already present in the backend so names are not duplicated.
$devicePanel=$backend.SelectSingleNode('.//*[@x:Name="UsbEngine_Refresh"]',$ns).ParentNode.ParentNode
[void]$devicePanel.ParentNode.RemoveChild($devicePanel)
$devicePanel.SetAttribute('Grid.Column','0')
foreach($node in $devicePanel.SelectNodes('.//*')){
    foreach($attribute in @($node.Attributes)){
        $attribute.Value=$attribute.Value.Replace('{StaticResource Paper}','{DynamicResource Text}').Replace('{StaticResource Muted}','{DynamicResource Muted}').Replace('{StaticResource Line}','{DynamicResource Border}').Replace('{StaticResource QuietSwitch}','{StaticResource {x:Type CheckBox}}')
    }
}
[void]$connection.AppendChild($devicePanel)
$pair=$backend.SelectSingleNode('.//*[@x:Name="UsbEngine_Pair"]',$ns)
[void]$pair.ParentNode.RemoveChild($pair);$pair.SetAttribute('Margin','0,16,0,0');$pair.SetAttribute('HorizontalAlignment','Left');[void]$connection.AppendChild($pair)
$feedback=$layout.CreateElement('TextBlock',$p);$feedback.SetAttribute('Name',$x,'UsbConnectionFeedback')|Out-Null;$feedback.SetAttribute('Style','{StaticResource Label}');$feedback.SetAttribute('Margin','0,12,0,0');$feedback.SetAttribute('LineHeight','19');$feedback.SetAttribute('TextWrapping','Wrap');[void]$connection.AppendChild($feedback)
$hint=$layout.CreateElement('TextBlock',$p);$hint.SetAttribute('Name',$x,'UsbHeadphoneHint')|Out-Null;$hint.SetAttribute('Style','{StaticResource Label}');$hint.SetAttribute('Text','CMF Buds Pro 2 supports LDAC, AAC and SBC. Enable high-quality audio in Nothing X before using LDAC. USB AAC and CMF control integration are still under development.');$hint.SetAttribute('Margin','0,16,0,0');$hint.SetAttribute('Visibility','Collapsed');[void]$connection.AppendChild($hint)
$sbc=$backend.SelectSingleNode('.//*[@x:Name="UsbEngine_SbcSettings"]/p:Expander',$ns)
[void]$sbc.ParentNode.RemoveChild($sbc);$sbc.SetAttribute('Name',$x,'UsbSbcFormatOptions')|Out-Null
$sbc.SetAttribute('Foreground','{DynamicResource Muted}')
foreach($node in $sbc.SelectNodes('.//*')){foreach($attribute in @($node.Attributes)){$attribute.Value=$attribute.Value.Replace('{StaticResource Muted}','{DynamicResource Muted}')}}
[void]$layout.SelectSingleNode('//*[@x:Name="SectionAudio"]/p:StackPanel',$ns).AppendChild($sbc)
$setup=$layout.SelectSingleNode('//*[@x:Name="UsbEngine_DriverOptions"]',$ns)
$setup.SetAttribute('Header','USB playback setup');$setup.SetAttribute('Margin','0,18,0,0')
$primary=$layout.CreateElement('Style',$p);$primary.SetAttribute('Key',$x,'Primary')|Out-Null;$primary.SetAttribute('TargetType','Button');$primary.SetAttribute('BasedOn','{StaticResource {x:Type Button}}');[void]$resources.AppendChild($primary)
foreach($node in $layout.SelectNodes('//*[@x:Name="Consent" or @x:Name="Requirements"]',$ns)){$node.SetAttribute('Visibility','Collapsed')}
$layout.SelectSingleNode('//*[@x:Name="BuildMode"]',$ns).SetAttribute('Text','USB playback · close to keep listening in the tray')
$settings=[Xml.XmlWriterSettings]::new();$settings.Indent=$true;$settings.OmitXmlDeclaration=$true;$settings.Encoding=[Text.UTF8Encoding]::new($false)
$writer=[Xml.XmlWriter]::Create($Output,$settings)
try{$layout.Save($writer)}finally{$writer.Dispose()}
