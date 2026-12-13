$ErrorActionPreference='Stop'
$assets=Join-Path (Split-Path -Parent $PSScriptRoot) 'docs/assets'
$background='#F5F5F3'
$foreground='#1B1B1D'
$muted='#66666D'
$border='#DDDDDA'
$art='#55555D'
# The centered animated hero is maintained in docs/assets/hero-white.svg.
    foreach($kind in 'download','guide'){
        $label=if($kind -eq 'download'){'Download for Windows'}else{'Read the setup guide'}
        $icon=if($kind -eq 'download'){'<path d="M26 18v20m-7-7 7 7 7-7M17 40v5h18v-5"/>'}else{'<path d="M17 20h11a6 6 0 0 1 6 6v20H23a6 6 0 0 0-6 2V20Zm17 6a6 6 0 0 1 6-6h8v28a6 6 0 0 0-6-2h-8" transform="translate(-6 -2) scale(.9)"/>'}
        $button="<svg xmlns=`"http://www.w3.org/2000/svg`" width=`"290`" height=`"64`" viewBox=`"0 0 290 64`" role=`"img`" aria-label=`"$label`"><rect x=`"1`" y=`"1`" width=`"288`" height=`"62`" rx=`"19`" fill=`"$background`" stroke=`"$border`"/><g fill=`"none`" stroke=`"$foreground`" stroke-width=`"1.6`" stroke-linecap=`"round`" stroke-linejoin=`"round`">$icon</g><text x=`"55`" y=`"38`" fill=`"$foreground`" font-family=`"Segoe UI,Arial,sans-serif`" font-size=`"17`">$label</text></svg>"
        [IO.File]::WriteAllText((Join-Path $assets "$kind.svg"),$button,[Text.UTF8Encoding]::new($false))
    }
function Write-WhiteFigure([string]$name,[string]$title,[int]$height,[string]$content,[string]$motion=''){
    $header=@"
<svg xmlns="http://www.w3.org/2000/svg" width="1440" height="$height" viewBox="0 0 1440 $height" role="img" aria-labelledby="title">
<title id="title">$title</title>
<style>
text{font-family:'Segoe UI',Arial,sans-serif;fill:#242426}.title{font-size:42px;font-weight:500;letter-spacing:-1px}.body{font-size:23px;fill:#68686E}.small{font-size:19px;fill:#68686E}.value{font-size:31px;font-weight:500}.line{fill:none;stroke:#CDCDCF;stroke-width:1.5}
$motion
@media(prefers-reduced-motion:reduce){svg *{animation:none!important}}
</style>
<rect x="1" y="1" width="1438" height="$($height-2)" rx="32" fill="#FAFAF9" stroke="#E1E1DF"/>
"@
    [IO.File]::WriteAllText((Join-Path $assets $name),$header+$content+'</svg>',[Text.UTF8Encoding]::new($false))
}

Write-WhiteFigure 'adaptive.svg' 'Adaptive LDAC. An illustration of quality stepping down and recovering, not live telemetry.' 530 @'
<text x="64" y="96" class="title">A little distance. A little adjustment.</text>
<text x="66" y="140" class="body">Adaptive LDAC lowers quality under pressure, then recovers gradually.</text>
<rect x="64" y="196" width="1312" height="190" rx="25" fill="#EFEFED"/>
<g class="high"><rect x="76" y="208" width="424" height="166" rx="19" fill="#D9D9D6"/></g>
<g class="balanced"><rect x="508" y="208" width="424" height="166" rx="19" fill="#D9D9D6"/></g>
<g class="low"><rect x="940" y="208" width="424" height="166" rx="19" fill="#D9D9D6"/></g>
<g text-anchor="middle"><text x="288" y="270" class="small">High</text><text x="288" y="320" class="value">990 kbps</text>
<text x="720" y="270" class="small">Balanced</text><text x="720" y="320" class="value">660 kbps</text>
<text x="1152" y="270" class="small">Low</text><text x="1152" y="320" class="value">330 kbps</text></g>
<path d="M82 446H1358" stroke="#DADAD7" stroke-width="2"/>
<circle class="link" cx="82" cy="446" r="6" fill="#6A6A70"/>
<text x="66" y="493" class="small">Example quality tiers at 48 / 96 kHz</text>
<text x="1374" y="493" text-anchor="end" class="small">Illustrated adaptation</text>
'@ @'
.high{animation:high 16s infinite}.balanced{opacity:0;animation:balanced 16s infinite}.low{opacity:0;animation:low 16s infinite}.link{animation:link 16s ease-in-out infinite}
@keyframes high{0%,22%,90%,100%{opacity:1}28%,84%{opacity:0}}@keyframes balanced{0%,22%,48%,66%,90%,100%{opacity:0}28%,42%,72%,84%{opacity:1}}@keyframes low{0%,42%,72%,100%{opacity:0}48%,66%{opacity:1}}@keyframes link{0%,22%,90%,100%{transform:translateX(0)}48%,66%{transform:translateX(1276px)}}
'@

Write-WhiteFigure 'equalizer.svg' 'Parametric EQ with up to twenty filters. Animated illustrative response, not a headphone measurement.' 570 @'
<text x="64" y="99" class="title">Make the curve yours.</text>
<text x="66" y="151" class="body">Up to twenty parametric filters.</text>
<text x="66" y="189" class="body">Safe headroom. A clean bypass.</text>
<path d="M66 247H435" stroke="#DEDEDA"/>
<text x="66" y="295" class="small">Frequency</text><text x="66" y="339" class="value">1,000 Hz</text>
<text x="66" y="414" class="small">Gain</text><text x="66" y="458" class="value">−3 dB</text>
<text x="280" y="414" class="small">Q</text><text x="280" y="458" class="value">0.7</text>
<rect x="500" y="61" width="879" height="421" rx="23" fill="#FFFFFF" stroke="#E4E4E1"/>
<g stroke="#E9E9E6" stroke-width="1"><path d="M540 151H1340M540 250H1340M540 349H1340M657 101V419M807 101V419M957 101V419M1107 101V419M1257 101V419"/></g>
<path d="M540 250H1340" stroke="#BFBFC3" stroke-dasharray="4 7"/>
<path class="curve" d="M540 223C610 223 625 200 685 209S788 258 839 260 913 305 968 300 1033 251 1082 249 1168 224 1235 225 1303 244 1340 240" fill="none" stroke="#55555C" stroke-width="3.5" pathLength="1"/>
<g fill="#FAFAF9" stroke="#55555C" stroke-width="2"><circle cx="685" cy="209" r="5"/><circle cx="839" cy="260" r="5"/><circle cx="968" cy="300" r="7"/><circle cx="1082" cy="249" r="5"/><circle cx="1235" cy="225" r="5"/></g>
<g class="small"><text x="540" y="454">20 Hz</text><text x="949" y="454">1 kHz</text><text x="1340" y="454" text-anchor="end">20 kHz</text></g>
<text x="66" y="529" class="small">Import and export supported Equalizer APO presets</text>
<text x="1374" y="529" class="small" text-anchor="end">Illustrated response curve</text>
'@ '.curve{stroke-dasharray:1;animation:draw 12s ease-in-out infinite}@keyframes draw{0%{stroke-dashoffset:1}20%,95%,100%{stroke-dashoffset:0}}'

Write-WhiteFigure 'codecs.svg' 'Codec choices: LDAC, SBC, AAC, aptX, LHDC V5 and USB Opus. Availability and testing vary.' 590 @'
<text x="64" y="96" class="title">A format for your headphones.</text>
<text x="66" y="140" class="body">The receiver and playback mode decide which codecs are available.</text>
<text x="62" y="301" font-size="103" font-weight="500" letter-spacing="-5">LDAC</text>
<text x="67" y="353" class="body">Sony AOSP or serenecore</text>
<g transform="translate(396 232)" fill="#6B6B72" class="signal"><rect y="30" width="5" height="18" rx="2.5"/><rect x="13" y="17" width="5" height="44" rx="2.5"/><rect x="26" y="4" width="5" height="70" rx="2.5"/><rect x="39" width="5" height="78" rx="2.5"/><rect x="52" y="13" width="5" height="52" rx="2.5"/><rect x="65" y="24" width="5" height="30" rx="2.5"/></g>
<path d="M564 198V465" stroke="#DDDDDA"/>
<g class="value"><text x="623" y="250">SBC</text><text x="1007" y="250">AAC-LC</text><text x="623" y="355">aptX</text><text x="1007" y="355">LHDC V5</text><text x="623" y="459">Opus</text></g>
<g class="small"><text x="625" y="286">Standard and XQ</text><text x="1009" y="286">Experimental</text><text x="625" y="391">Classic and HD</text><text x="1009" y="391">Lab-tested</text><text x="625" y="495">Android and PipeWire, USB only</text></g>
<path d="M64 525H1376" stroke="#DEDEDA"/>
<text x="66" y="564" class="small">See the codec table for receiver tests and limits.</text>
'@ '.signal rect{transform-box:fill-box;transform-origin:center;animation:wave 4s ease-in-out infinite}.signal rect:nth-child(2n){animation-delay:-1.3s}@keyframes wave{0%,100%{transform:scaleY(.7)}50%{transform:scaleY(1)}}'

Write-WhiteFigure 'setup-steps.svg' 'Native setup: pair in Windows, install native playback, choose the ecifircas Windows output.' 386 @'
<text x="64" y="88" class="title">Set up once. Then just listen.</text>
<g fill="#FFFFFF" stroke="#E3E3E0"><rect x="64" y="130" width="424" height="202" rx="23"/><rect x="508" y="130" width="424" height="202" rx="23"/><rect x="952" y="130" width="424" height="202" rx="23"/></g>
<g fill="#EAEAE7"><circle cx="107" cy="174" r="16"/><circle cx="551" cy="174" r="16"/><circle cx="995" cy="174" r="16"/></g>
<g font-size="17" text-anchor="middle"><text x="107" y="180">1</text><text x="551" y="180">2</text><text x="995" y="180">3</text></g>
<g fill="none" stroke="#797980" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="m422 160 23 23-13 13V150l13 13-23 23"/><path d="M866 150v44m-11-11 11 11 11-11m-26 17v8h30v-8"/><path d="m1303 167 13-10v35l-13-10h-9v-15h9Zm22-4q15 12 0 25m8-33q24 20 0 40"/></g>
<g font-size="25" font-weight="500"><text x="92" y="245">Pair in Windows.</text><text x="536" y="245">Install native playback.</text><text x="980" y="245">Choose the audio output.</text></g>
<g class="small"><text x="92" y="287">Use normal Bluetooth settings.</text><text x="536" y="287">Select your headphones in setup.</text><text x="980" y="287">Play through the ecifircas output.</text></g>
'@

$nativePath=@'
<g fill="#FFFFFF" stroke="#E2E2DF"><rect x="64" y="172" width="275" height="114" rx="20"/><rect x="403" y="172" width="275" height="114" rx="20"/><rect x="742" y="172" width="275" height="114" rx="20"/><rect x="1081" y="172" width="295" height="114" rx="20"/></g>
<g font-size="24" font-weight="500"><text x="88" y="218">Windows audio</text><text x="427" y="218">ecifircas service</text><text x="766" y="218">Windows Bluetooth</text><text x="1105" y="218">Your headphones</text></g>
<g class="small"><text x="88" y="253">Volume and mute</text><text x="427" y="253">EQ and encoding</text><text x="766" y="253">Native audio profile</text><text x="1105" y="253">The selected codec</text></g>
<g fill="none" stroke="#BABAC0" stroke-width="1.5"><path d="M350 229h42m-5-5 5 5-5 5M689 229h42m-5-5 5 5-5 5M1028 229h42m-5-5 5 5-5 5"/></g>
<g fill="#6E6E75" class="packet"><circle cx="351" cy="229" r="3"/><circle cx="690" cy="229" r="3"/><circle cx="1029" cy="229" r="3"/></g>
'@
Write-WhiteFigure 'connection.svg' 'Native playback: Windows audio passes through ecifircas and Windows Bluetooth to your headphones. Illustrated flow, not a live status display.' 370 ('<text x="64" y="90" class="title">The app can stay closed.</text><text x="66" y="132" class="body">Windows keeps your Bluetooth adapter. The service handles playback.</text>'+$nativePath) '.packet{animation:packet 3s ease-in-out infinite}@keyframes packet{0%{opacity:0;transform:translateX(0)}20%,75%{opacity:1}100%{opacity:0;transform:translateX(39px)}}'

Write-WhiteFigure 'playback-paths.svg' 'Native keeps Windows Bluetooth available. USB takes over one supported adapter. These are different playback paths.' 418 @'
<text x="64" y="88" class="title">Two paths. One place to tune.</text>
<path d="M64 125H1376" stroke="#DFDFDB"/>
<text x="64" y="194" class="value">Native</text><text x="302" y="185" class="body">Your Windows Bluetooth driver stays in charge.</text><text x="302" y="225" class="small">Windows audio output → ecifircas service → Windows Bluetooth → headphones</text>
<path d="M64 261H1376" stroke="#DFDFDB"/>
<text x="64" y="325" class="value">USB</text><text x="302" y="316" class="body">ecifircas controls one supported adapter while you listen.</text><text x="302" y="356" class="small">Windows output capture → USB engine → selected adapter → headphones</text>
'@
'Built white showcase illustrations with reduced-motion fallbacks and matching navigation.'
