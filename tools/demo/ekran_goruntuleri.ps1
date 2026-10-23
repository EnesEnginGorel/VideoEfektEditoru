# ekran_goruntuleri.ps1 - sandbox'ların ürettiği ekran görüntülerini docs\img\ klasörüne anlamlı adlarla kopyalar.
# Kullanım:  powershell -NoProfile -ExecutionPolicy Bypass -File tools\demo\ekran_goruntuleri.ps1
# Görüntüler %TEMP%\<Ad>Sandbox\ içindedir; önce ilgili sandbox'ı çalıştır (ya da check.ps1):
#   dotnet run --project tools\EditorUiSandbox --no-build   (derlemeden sonra)
# Arayüz değiştiğinde bu betiği yeniden çalıştırıp README ve SUNUM'daki görüntüleri tazele.
# Kopyalama kaynak -> hedef tablosudur; yeni ekran eklemek için tabloya bir satır ekle.
$ErrorActionPreference = 'Stop'

$repo = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
$hedef = Join-Path $repo 'docs\img'
New-Item -ItemType Directory -Force -Path $hedef | Out-Null
$tmp = $env:TEMP

# Hedef ad (README/SUNUM bunu kullanır)    Kaynak (TEMP altında)                               Sandbox
$liste = @(
    @('editor_koyu.png',          'EditorUiSandbox\editor_layout_dark.png',      'EditorUiSandbox'),
    @('editor_acik.png',          'EditorUiSandbox\editor_layout_light.png',     'EditorUiSandbox'),
    @('parametreler_zarf.png',    'EditorUiSandbox\editor_params.png',           'EditorUiSandbox'),
    @('kutuphane_kartlari.png',   'EditorUiSandbox\library_cards_dark.png',      'EditorUiSandbox'),
    @('presetlerim.png',          'PresetUiSandbox\preset_cards_dark.png',       'PresetUiSandbox'),
    @('preset_duzenle.png',       'PresetUiSandbox\preset_edit_dark.png',        'PresetUiSandbox'),
    @('paket_duzenle.png',        'PackUiSandbox\pack_edit_dark.png',            'PackUiSandbox'),
    @('efektlerim.png',           'ShaderUiSandbox\effect_manager_dark.png',     'ShaderUiSandbox'),
    @('shader_editoru.png',       'ShaderUiSandbox\shader_editor_dark.png',      'ShaderUiSandbox'),
    @('shader_editoru_hata.png',  'ShaderUiSandbox\shader_editor_error_dark.png', 'ShaderUiSandbox'),
    @('disa_aktar.png',           'ExportUiSandbox\export_progress_dark.png',    'ExportUiSandbox'),
    @('tema_galerisi.png',        'ThemeUiSandbox\theme_gallery_dark.png',       'ThemeUiSandbox')
)

$kopyalanan = 0
$eksik = @()
foreach ($satir in $liste) {
    $ad = $satir[0]; $kaynak = Join-Path $tmp $satir[1]; $sandbox = $satir[2]
    if (Test-Path -LiteralPath $kaynak) {
        Copy-Item -LiteralPath $kaynak -Destination (Join-Path $hedef $ad) -Force
        $kb = [int]((Get-Item -LiteralPath (Join-Path $hedef $ad)).Length / 1024)
        Write-Host ("  {0,-26} {1,4} KB   <- {2}" -f $ad, $kb, $satir[1])
        if ($kb -gt 400) { Write-Host "    UYARI: 400 KB üstü; README'de büyük durur, küçült." -ForegroundColor Yellow }
        $kopyalanan++
    } else {
        $eksik += $satir
        Write-Host ("  {0,-26} EKSİK: {1}" -f $ad, $satir[1]) -ForegroundColor Yellow
    }
}

Write-Host ""
Write-Host "$kopyalanan görüntü kopyalandı -> $hedef" -ForegroundColor Green
if ($eksik.Count -gt 0) {
    Write-Host "Eksikler için şu sandbox'ları çalıştır (önce: dotnet build MyProject.sln):" -ForegroundColor Yellow
    $eksik | ForEach-Object { $_[2] } | Sort-Object -Unique | ForEach-Object {
        Write-Host "  dotnet run --project tools\$_ --no-build"
    }
    exit 1
}
exit 0
