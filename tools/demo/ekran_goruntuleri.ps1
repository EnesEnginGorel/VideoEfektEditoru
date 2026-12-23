# ekran_goruntuleri.ps1 - README'deki ekran görüntülerini güncel derlemeden üretip docs\img\ klasörüne koyar.
# Kullanım:  powershell -NoProfile -ExecutionPolicy Bypass -File tools\demo\ekran_goruntuleri.ps1 -Proje <klasör>\tanitim.vfxproj
# Önce: dotnet build MyProject.sln ve sahneler\kurgu.mjs (tanitim.vfxproj'u o üretir). ffmpeg PATH'te olmalı.
# Editör görüntüleri ayrı bir Windows masaüstünde çekilir, fareye dokunmaz. Ana ekran ve shader editörü SQL Server ister.
param([Parameter(Mandatory = $true)][string]$Proje)
$ErrorActionPreference = 'Stop'

$repo = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
$hedef = Join-Path $repo 'docs\img'
$tmp = Join-Path $env:TEMP 'vitrin_goruntu'
New-Item -ItemType Directory -Force -Path $hedef, $tmp | Out-Null
$env:VITRIN_PROJE = (Resolve-Path -LiteralPath $Proje).Path

# Üç çekim aynı anda koşar; her birinin geçici klasörü ayrıdır (aynı adlı dosyaları birbirinin üstüne yazmasınlar)
function Baslat($ad, $is, $argumanlar) {
    $exe = Join-Path $repo "tools\$ad\bin\Debug\net48\$ad.exe"
    if (-not (Test-Path -LiteralPath $exe)) { Write-Host "$ad derlenmemiş: önce dotnet build MyProject.sln" -ForegroundColor Red; exit 1 }
    $gecici = Join-Path $tmp "temp_$is"
    New-Item -ItemType Directory -Force -Path $gecici | Out-Null
    $eski = $env:TEMP, $env:TMP
    $env:TEMP = $gecici; $env:TMP = $gecici
    try {
        $secenek = @{ FilePath = $exe; PassThru = $true; WindowStyle = 'Hidden'; RedirectStandardOutput = "$tmp\$is.log"; RedirectStandardError = "$tmp\$is.hata.log" }
        if ($argumanlar) { $secenek.ArgumentList = $argumanlar }
        $surec = Start-Process @secenek
        $null = $surec.Handle   # ExitCode okunabilsin
    } finally { $env:TEMP = $eski[0]; $env:TMP = $eski[1] }
    [pscustomobject]@{ Ad = "$ad ($is)"; Surec = $surec; Gunluk = "$tmp\$is.log" }
}

$isler = @(
    (Baslat 'EditorUiSandbox' 'editor' "--g98-goruntu `"$tmp\editor`" vitrin"),
    (Baslat 'HomeUiSandbox' 'ana' "shots `"$tmp\ana`""),
    (Baslat 'ShaderUiSandbox' 'shader' $null)
)
$kalan = 0
foreach ($is in $isler) {
    $is.Surec.WaitForExit()
    $kod = $is.Surec.ExitCode
    Write-Host ("{0}: çıkış {1}" -f $is.Ad, $kod)
    if ($kod -ne 0) { $kalan++; Write-Host "  günlük: $($is.Gunluk)" -ForegroundColor Red }
}
if ($kalan -gt 0) { exit 1 }

foreach ($ad in 'editor_koyu', 'editor_acik', 'editor_en', 'vurus') {
    ffmpeg -v error -y -i "$tmp\editor\$ad.png" -c:v libwebp -quality 92 "$hedef\$ad.webp"
    if ($LASTEXITCODE -ne 0) { Write-Host "ffmpeg $ad görüntüsünü çeviremedi" -ForegroundColor Red; exit 1 }
}

# Pencere çerçevesini (ana ekranda yarım kalan alt satırı da) keser
Add-Type -AssemblyName System.Drawing
function Kirp($kaynak, $ad, $x, $y, $en, $boy) {
    $resim = [System.Drawing.Bitmap]::FromFile($kaynak)
    try {
        $parca = $resim.Clone((New-Object System.Drawing.Rectangle $x, $y, $en, $boy), $resim.PixelFormat)
        $parca.Save((Join-Path $hedef $ad), [System.Drawing.Imaging.ImageFormat]::Png)
        $parca.Dispose()
    } finally { $resim.Dispose() }
}
Kirp "$tmp\ana\projeler_tr_koyu_1280.png" 'ana_ekran.png' 0 32 1264 558
Kirp "$tmp\temp_shader\ShaderUiSandbox\shader_editor_error_dark.png" 'shader_editoru_hata.png' 8 31 1280 800

Write-Host "6 görüntü yenilendi -> $hedef" -ForegroundColor Green
exit 0
