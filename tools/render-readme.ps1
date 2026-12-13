[CmdletBinding()]
param([string]$App='target/ecifircas-friends/native/ecifircas-native.exe')

$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$appPath=(Resolve-Path -LiteralPath $App).Path
$scratch=Join-Path $root ('target/readme-render/'+[Guid]::NewGuid().ToString('N'))
$assets=Join-Path $root 'docs/assets'
New-Item -ItemType Directory -Force -Path $scratch|Out-Null
foreach($theme in 'Dark','Light'){
    foreach($page in 'Playback','Equalizer','Audio'){
        $file=Join-Path $scratch ($page.ToLowerInvariant()+'-'+$theme.ToLowerInvariant()+'.png')
        $process=Start-Process -FilePath $appPath -ArgumentList @('--render',$file,$theme,$page,'860','850') -PassThru -WindowStyle Hidden
        $process.WaitForExit()
        if($process.ExitCode -ne 0){throw "The $theme $page demonstration could not render."}
        Copy-Item -LiteralPath $file -Destination (Join-Path $assets ('desktop-'+$page.ToLowerInvariant()+'-'+$theme.ToLowerInvariant()+'.png'))
    }
}

# Compose the real demonstration views, without desktop chrome or a cursor.
Add-Type -AssemblyName PresentationCore,WindowsBase
$visual=[Windows.Media.DrawingVisual]::new()
$drawing=$visual.RenderOpen()
function Brush([string]$value){[Windows.Media.BrushConverter]::new().ConvertFromString($value)}
try{
    $drawing.DrawRoundedRectangle((Brush '#EAEAE8'),$null,[Windows.Rect]::new(0,0,1440,860),36,36)
    foreach($index in 0,1){
        $theme=@('dark','light')[$index]
        $x=52+$index*688
        $label=[Windows.Media.FormattedText]::new(@('Dark','Light')[$index],[Globalization.CultureInfo]::InvariantCulture,[Windows.FlowDirection]::LeftToRight,[Windows.Media.Typeface]::new('Segoe UI'),25,(Brush '#454547'),1.0)
        $drawing.DrawText($label,[Windows.Point]::new($x,35))
        $drawing.DrawRoundedRectangle((Brush '#D4D4D1'),$null,[Windows.Rect]::new($x-1,90,649,640),16,16)
        $image=[Windows.Media.Imaging.BitmapImage]::new([Uri]::new((Join-Path $scratch ('playback-'+$theme+'.png'))))
        $drawing.DrawImage($image,[Windows.Rect]::new($x,91,647,639.48))
    }
    $caption=[Windows.Media.FormattedText]::new('The same controls, in either light.',[Globalization.CultureInfo]::InvariantCulture,[Windows.FlowDirection]::LeftToRight,[Windows.Media.Typeface]::new('Segoe UI'),28,(Brush '#454547'),1.0)
    $drawing.DrawText($caption,[Windows.Point]::new(52,777))
}finally{$drawing.Close()}
$bitmap=[Windows.Media.Imaging.RenderTargetBitmap]::new(1440,860,96,96,[Windows.Media.PixelFormats]::Pbgra32)
$bitmap.Render($visual)
$encoder=[Windows.Media.Imaging.PngBitmapEncoder]::new()
$encoder.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($bitmap))
$file=[IO.File]::Create((Join-Path $assets 'desktop-themes.png'))
try{$encoder.Save($file)}finally{$file.Dispose()}
'Rendered dark and light playback and equalizer views from the app demonstration.'
Copy-Item -LiteralPath (Join-Path $assets 'desktop-playback-light.png') -Destination (Join-Path $assets 'ecifircas-playback.png')
