# demo_hazirla.ps1 - sunum için yedek demo çıktısı üretir (vfxcli ile, uygulama/DB gerekmez).
# Kullanım:  powershell -NoProfile -ExecutionPolicy Bypass -File tools\demo\demo_hazirla.ps1 -Video C:\klipler\yatay.mp4 [-Cikti C:\demo] [-Yukseklik 720]
# Ne yapar: yeni proje -> efekt dizisi (vuruşlar) -> describe -> vuruş anlarından 3 PNG -> efektli mp4.
# Her adımın çıkış kodu kontrol edilir; hata olursa vfxcli'nin JSON hatası gösterilir ve betik durur (çıkış 1).
param(
    [Parameter(Mandatory = $true)][string]$Video,
    [string]$Cikti = (Join-Path ([Environment]::GetFolderPath('MyVideos')) 'VfxDemo'),
    [int]$Yukseklik = 0          # 0 = kaynak boyutu; 720 gibi bir değer çıktıyı küçültür (daha hızlı)
)

$ErrorActionPreference = 'Stop'
# vfxcli UTF-8 yazar; Türkçe karakterler konsolda bozulmasın
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8

$repo = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
$exe = Join-Path $repo 'tools\vfxcli\bin\Debug\net48\vfxcli.exe'

function Adim($metin) { Write-Host ""; Write-Host "== $metin ==" -ForegroundColor Cyan }

function Hata($metin) {
    Write-Host $metin -ForegroundColor Red
    exit 1
}

# vfxcli'yi çalıştırır, stdout'u (JSON/metin) döndürür; çıkış kodu 0 değilse hatayı gösterip durur.
# stderr (ilerleme %37 ...) doğrudan konsola akar.
function Vfx {
    $cikis = & $exe @args
    if ($LASTEXITCODE -ne 0) {
        Write-Host ("vfxcli " + ($args -join ' ') + "  -> çıkış kodu $LASTEXITCODE") -ForegroundColor Red
        Write-Host (($cikis | Out-String).Trim()) -ForegroundColor Red
        exit 1
    }
    return (($cikis | Out-String).Trim())
}

if (-not (Test-Path -LiteralPath $Video)) { Hata "Video bulunamadı: $Video" }
$Video = (Resolve-Path -LiteralPath $Video).Path

if (-not (Test-Path -LiteralPath $exe)) {
    Adim 'vfxcli derleniyor (ilk çalıştırma)'
    dotnet build (Join-Path $repo 'tools\vfxcli\vfxcli.csproj') -nologo -v q
    if ($LASTEXITCODE -ne 0 -or -not (Test-Path -LiteralPath $exe)) { Hata 'vfxcli derlenemedi.' }
}
if (-not (Get-Command ffmpeg -ErrorAction SilentlyContinue)) {
    Hata "ffmpeg PATH'te yok. Kurulum: winget install Gyan.FFmpeg (sonra yeni bir PowerShell penceresi aç)."
}

New-Item -ItemType Directory -Force -Path $Cikti | Out-Null
$proje = Join-Path $Cikti 'demo.vfxproj'
$komut = Join-Path $Cikti 'komutlar.json'
$mp4 = Join-Path $Cikti 'demo_cikti.mp4'

# 1) Yeni proje: video çalışma kopyasına çevrilir (VFR/rotasyon/HDR normalize), boş proje yazılır
Adim '1/5  Yeni proje'
$yeni = Vfx new $proje $Video --force | ConvertFrom-Json
$sureMs = [int]$yeni.durationMs
Write-Host ("Video: {0}x{1}, {2} fps, {3} ms" -f $yeni.width, $yeni.height, $yeni.fps, $sureMs)
if ($sureMs -lt 1500) { Hata "Video çok kısa ($sureMs ms); en az 2 sn'lik bir klip ver." }

# 2) Efekt dizisi. Zamanlar 12 sn'lik klip için 1,0 / 3,0 / 5,0 sn; kısa klipte orantılı küçülür (hepsi süreden küçük kalır).
#    Vuruş = bir efektin zarfı başladığı an. Aynı ana birkaç efekt koymak "tek vuruşta birden çok şey olur" hissini verir.
Adim '2/5  Efektleri ekle (atomik komut dizisi)'
$olcek = [Math]::Min(1.0, $sureMs / 7000.0)
$t1 = [int](1000 * $olcek)
$t2 = [int](3000 * $olcek)
$t3 = [int](5000 * $olcek)
$vinHold = [Math]::Max(0, [Math]::Min(58000, $sureMs - 600))   # vinyet tüm klip boyunca (300 ms yükseliş + tutma + 300 ms sönüm)

$komutlar = @(
    @{ command = 'addEffect'; args = @{ effect = 'shake';      startMs = $t1 } },
    @{ command = 'addEffect'; args = @{ effect = 'flash';      startMs = $t1 } },
    @{ command = 'addEffect'; args = @{ effect = 'zoompunch';  startMs = $t1 } },
    @{ command = 'addEffect'; args = @{ effect = 'rgbsplit';   startMs = $t2 } },
    @{ command = 'addEffect'; args = @{ effect = 'shake';      startMs = $t2 } },
    @{ command = 'addEffect'; args = @{ effect = 'blockglitch'; startMs = $t3 } },
    @{ command = 'addEffect'; args = @{ effect = 'vignette';   startMs = 0; intensity = 0.5;
                                        envelope = @{ attackMs = 300; holdMs = $vinHold; decayMs = 300; curve = 'smooth' } } }
)
$json = ConvertTo-Json -InputObject $komutlar -Depth 6
# JSON'daki ondalıklar nokta olmalı (Türkçe Windows'ta virgül yazılmış olabilir)
$json = $json -replace '(\d),(\d)', '$1.$2'
[IO.File]::WriteAllText($komut, $json, (New-Object System.Text.UTF8Encoding($false)))
$sonuc = Vfx apply $proje $komut
Write-Host "Komut dizisi uygulandı: $komut"

# 3) Proje özeti
Adim '3/5  Proje özeti (describe)'
$ozet = Vfx describe $proje
$ozet | Set-Content -LiteralPath (Join-Path $Cikti 'describe.txt') -Encoding UTF8
Write-Host $ozet

# 4) Vuruş anlarından 3 kare
Adim '4/5  Vuruş kareleri (PNG)'
$kareler = @(
    @{ ad = 'kare_1_darbe.png';  ms = $t1 + 33 },     # shake + flash + zoompunch tepe anı
    @{ ad = 'kare_2_rgb.png';    ms = $t2 + 66 },     # rgbsplit + shake
    @{ ad = 'kare_3_glitch.png'; ms = $t3 + 100 }     # blockglitch
)
$pngler = @()
foreach ($k in $kareler) {
    $png = Join-Path $Cikti $k.ad
    $argv = @('frame', $proje, '--at', [string]$k.ms, '--out', $png)
    if ($Yukseklik -gt 0) { $argv += @('--height', [string]$Yukseklik) }
    $null = Vfx @argv
    if (-not (Test-Path -LiteralPath $png)) { Hata "PNG oluşmadı: $png" }
    $pngler += $png
}

# 5) Efektli mp4 (ses dahil)
Adim '5/5  Videoyu efektlerle yaz (render)'
$argv = @('render', $proje, '--out', $mp4)
if ($Yukseklik -gt 0) { $argv += @('--height', [string]$Yukseklik) }
$null = Vfx @argv
if (-not (Test-Path -LiteralPath $mp4)) { Hata "mp4 oluşmadı: $mp4" }

Write-Host ""
Write-Host 'HAZIR. Yedek demo çıktıları:' -ForegroundColor Green
Write-Host "  Video : $mp4"
foreach ($p in $pngler) { Write-Host "  Kare  : $p" }
Write-Host "  Proje : $proje   (özet: $(Join-Path $Cikti 'describe.txt'))"
exit 0
