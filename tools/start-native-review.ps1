param([ValidateSet('main','admin','input','confirm','connection','profiles','query','user')][string]$Scene='main',[ValidateRange(1,3)][int]$Generation=1,[switch]$Minimum)
$ErrorActionPreference='Stop'
$repo=Split-Path $PSScriptRoot -Parent
$out=Join-Path $repo 'artifacts/native-review'
Get-Process NativeReview -ErrorAction SilentlyContinue | Where-Object Path -eq (Join-Path $out 'win-x64/NativeReview.exe') | Stop-Process
& wsl -d Ubuntu -- pkill -f '^/mnt/c/repos/InfluxDBAvaloniaStudio/artifacts/native-review/linux-x64/NativeReview( |$)'
foreach($language in @('de','en')) {
 foreach($theme in @('Light','Dark')) {
  $args=@('--scene',$Scene,'--generation',$Generation,'--language',$language,'--theme',$theme); if($Minimum) { $args+=@('--minimum','true') }
  Start-Process -FilePath (Join-Path $out 'win-x64/NativeReview.exe') -ArgumentList $args
  $linuxArgs=@('-d','Ubuntu','--','/mnt/c/repos/InfluxDBAvaloniaStudio/artifacts/native-review/linux-x64/NativeReview')+$args
  Start-Process -FilePath wsl.exe -WindowStyle Hidden -ArgumentList $linuxArgs -RedirectStandardError (Join-Path $out "linux-$Scene-$Generation-$language-$theme.stderr.log") -RedirectStandardOutput (Join-Path $out "linux-$Scene-$Generation-$language-$theme.stdout.log")
 }
}
