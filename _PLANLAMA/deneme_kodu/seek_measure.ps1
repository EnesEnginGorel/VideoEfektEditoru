# Zaman çizgisinde oynatma kafasını sürüklerken PreviewPlayer'ın davranışını ölçer (BM ölçümü, uygulama kodu değil).
param([string]$Video)
$bin = "C:\Proje\tools\RenderSandbox\bin\Debug\net48"
$env:PATH = "$bin;$env:PATH"
[Environment]::CurrentDirectory = $bin
Add-Type -Path "$bin\MyProject.Video.dll"
Add-Type -Path "$bin\MyProject.Effects.dll"
Add-Type -Path "$bin\MyProject.Engine.dll"
[MyProject.Video.PowerThrottling]::DisableForCurrentProcess() | Out-Null

$fps = New-Object MyProject.Video.FrameRate 30, 1
$fx = New-Object MyProject.Engine.BuiltInEffectSource
$player = New-Object MyProject.Engine.PreviewPlayer $fx
$doc = [MyProject.Engine.ProjectDocument]::CreateEmpty($fps)
$durMs = 60000
if ($Video -like "*seek_test*") { $durMs = 4000 }
$player.Open($Video, $fps, 1920, 1080, $durMs)
$player.SetDocument($doc)
$last = [long]($durMs * 30 / 1000) - 1

function WaitFrame([long]$f, [int]$timeoutMs) {
    $sw = [Diagnostics.Stopwatch]::StartNew()
    while ($sw.ElapsedMilliseconds -lt $timeoutMs) {
        if ($player.CurrentFrame -eq $f -and $player.LastRenderMs -ge 0) { return $sw.ElapsedMilliseconds }
        Start-Sleep -Milliseconds 2
    }
    return -1
}

# 1) Isınma: sona git
$player.Seek($last); [void](WaitFrame $last 10000); Start-Sleep -Milliseconds 500

# 2) Tek geri sarma gecikmesi (sondan başa)
$r0 = $player.ReaderRestarts; $d0 = $player.FramesDecoded
$sw = [Diagnostics.Stopwatch]::StartNew(); $player.Seek(0)
while ($player.FramesRendered -eq 0 -or $player.CurrentFrame -ne 0) { Start-Sleep -Milliseconds 1 }
$rendered0 = $player.FramesRendered
while ($player.FramesRendered -eq $rendered0 -and $sw.ElapsedMilliseconds -lt 5000) { Start-Sleep -Milliseconds 1 }
"tek geri sarma (son → 0): ~{0} ms, yeniden başlatma +{1}" -f $sw.ElapsedMilliseconds, ($player.ReaderRestarts - $r0)
Start-Sleep -Milliseconds 300

# 3) Fare sürükleme benzetimi: sondan başa 1 sn'de, 60 Hz (60 MouseMove), her biri Seek
$player.Seek($last); Start-Sleep -Milliseconds 1500
$r0 = $player.ReaderRestarts; $f0 = $player.FramesRendered
$sw = [Diagnostics.Stopwatch]::StartNew()
$samples = @()
for ($i = 1; $i -le 60; $i++) {
    $req = [long][Math]::Round($last * (1 - $i / 60.0))
    $player.Seek($req)
    $samples += "{0,5} ms: istenen {1,5}, kafa(Target) {2,5}, çizilen {3,5}" -f $sw.ElapsedMilliseconds, $req, $player.TargetFrame, $player.CurrentFrame
    $t = $i * 16.7
    while ($sw.ElapsedMilliseconds -lt $t) { Start-Sleep -Milliseconds 1 }
}
$mouseDone = $sw.ElapsedMilliseconds
# fare bıraktıktan sonra son kareye (0) ulaşma
while ($player.CurrentFrame -ne 0 -and $sw.ElapsedMilliseconds -lt 60000) { Start-Sleep -Milliseconds 5 }
$reach = $sw.ElapsedMilliseconds
"sürükleme: fare {0} ms'de bıraktı; oynatma kafası 0'a {1} ms'de ulaştı (fare bırakıldıktan {2} ms sonra)" -f $mouseDone, $reach, ($reach - $mouseDone)
"yeniden başlatma: {0}, çizilen kare: {1} (istek 60)" -f ($player.ReaderRestarts - $r0), ($player.FramesRendered - $f0)
"--- örnekler (her 10.):"
for ($k = 0; $k -lt $samples.Count; $k += 10) { $samples[$k] }
$samples[$samples.Count - 1]
$player.Dispose()
