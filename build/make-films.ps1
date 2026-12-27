<#
  Makes src/NotWin/Startup/Films/intro.mp4, the slideshow behind NotWin's window (Startup/OpenWindow.cs), from the
  five films of the README: joined with soft changes, without sound, and with their own colours blurred below the
  picture, where the buttons float. Needs ffmpeg. Run it again only when a film changes; the starts it prints go in
  OpenFilms.Starts.
#>
$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot
$names = 'widgets', 'notch', 'dock', 'search', 'theme'
$out = Join-Path $repo 'src/NotWin/Startup/Films'
New-Item -ItemType Directory -Force $out | Out-Null
$inputs = @(); $graph = ''; $starts = @(); $at = 0.0; $soft = 0.5; $inv = [cultureinfo]::InvariantCulture
for ($i = 0; $i -lt $names.Count; $i++) {
    $file = Join-Path $repo "docs/readme/intro/$($names[$i]).mp4"
    $inputs += '-i', $file
    $starts += $at
    $long = [double]::Parse((ffprobe -v error -select_streams v -show_entries stream=duration -of csv=p=0 $file), $inv)
    # 900 x 702: the film on top, its last 20 lines fading into its own blurred reflection.
    $graph += "[$i]fps=30,scale=900:506,setsar=1,split=3[a$i][b$i][e$i];[e$i]crop=900:196:0:310,vflip[f$i];[b$i][f$i]vstack,scale=150:117,gblur=sigma=5,scale=900:702:flags=bicubic,setsar=1[c$i];" +
        "[a$i]format=yuva420p,geq=lum='p(X,Y)':cb='p(X,Y)':cr='p(X,Y)':a='255*min(1,(506-Y)/20)'[d$i];[c$i][d$i]overlay=0:0,format=yuv420p,settb=AVTB[v$i];"
    if ($i) { $graph += "[$(if ($i -eq 1) { 'v0' } else { "x$($i - 1)" })][v$i]xfade=transition=fade:duration=${soft}:offset=$($at.ToString('F3', $inv))[x$i];" }
    $at += $long - $soft
}
ffmpeg -y -v error @inputs -filter_complex $graph.TrimEnd(';') -map '[x4]' -an -c:v libx264 -preset slow -crf 25 -g 30 -pix_fmt yuv420p -movflags +faststart (Join-Path $out 'intro.mp4')
if ($LASTEXITCODE) { throw 'ffmpeg failed' }
ffmpeg -y -v error -ss 1.5 -i (Join-Path $out 'intro.mp4') -frames:v 1 -q:v 3 (Join-Path $out 'intro.jpg')
"starts: $(($starts | ForEach-Object { $_.ToString('F2', $inv) }) -join ', ')  ends: $(($at + $soft).ToString('F2', $inv))"
