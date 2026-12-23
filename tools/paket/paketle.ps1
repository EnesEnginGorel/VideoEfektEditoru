# paketle.ps1 - baska bilgisayarda calisan paketi uretir: dist\VideoEfektEditoru\ ve dist\VideoEfektEditoru.zip
# Kullanim: powershell -NoProfile -ExecutionPolicy Bypass -File tools\paket\paketle.ps1 [-NoZip]
# Indirme yapmaz: ffmpeg ve ffprobe bu bilgisayardakinden kopyalanir. Cikis kodu 0 = paket hazir ve denetimden gecti.
param([switch]$NoZip)

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path "$PSScriptRoot\..\..").Path
$dist = Join-Path $root 'dist'
$build = Join-Path $dist '_derleme'
$pack = Join-Path $dist 'VideoEfektEditoru'
$zip = Join-Path $dist 'VideoEfektEditoru.zip'

function Stop-Pack([string]$message) { Write-Host "HATA: $message" -ForegroundColor Red; exit 1 }

# Pakete girebilecek turler. Listede olmayan her sey (pdb, vfxproj, video, sql...) paketi durdurur.
$allowedExtensions = '.exe', '.dll', '.config', '.txt'
$forbiddenNames = 'KULLANICILAR_VE_SIFRELER*', 'SentEmails*', '_PLANLAMA*', 'testdata*', '*.pdb', '*.vfxproj', 'settings.json', 'Email_*'
$requiredFiles = 'MyProject.UI.exe', 'MyProject.UI.exe.config', 'MyProject.BLL.dll', 'MyProject.DAL.dll', 'MyProject.Engine.dll', 'x64\libSkiaSharp.dll',
    'ffmpeg\ffmpeg.exe', 'ffmpeg\ffprobe.exe', 'ffmpeg\LICENSE.txt', 'ffmpeg\KAYNAK.txt', 'lisanslar\LISANSLAR.txt', 'OKU.txt'

function Test-Names([string[]]$relativePaths, [string]$where) {
    foreach ($path in $relativePaths) {
        foreach ($part in ($path -split '[\\/]')) {
            foreach ($pattern in $forbiddenNames) { if ($part -like $pattern) { Stop-Pack "$where icinde yasakli dosya: $path" } }
        }
        if ($allowedExtensions -notcontains [IO.Path]::GetExtension($path).ToLowerInvariant()) { Stop-Pack "$where icinde beklenmeyen tur: $path" }
    }
    foreach ($file in $requiredFiles) { if ($relativePaths -notcontains $file) { Stop-Pack "$where icinde eksik dosya: $file" } }
}

# --- 1. ffmpeg: derlemeden once bak, yoksa bosuna bekletme
$tools = @{}
foreach ($name in 'ffmpeg', 'ffprobe') {
    $command = Get-Command "$name.exe" -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
    if (-not $command) { Stop-Pack "$name.exe bu bilgisayarda yok (PATH). Kurulum: winget install Gyan.FFmpeg" }
    $item = Get-Item -LiteralPath $command.Source
    if ($item.LinkType -and $item.Target) { $item = Get-Item -LiteralPath @($item.Target)[0] }   # winget kisayolu -> asil dosya
    $tools[$name] = $item
}
$ffmpegHome = Split-Path $tools['ffmpeg'].DirectoryName -Parent
$ffmpegLicense = Join-Path $ffmpegHome 'LICENSE'
$ffmpegReadme = Join-Path $ffmpegHome 'README.txt'
foreach ($file in $ffmpegLicense, $ffmpegReadme) { if (-not (Test-Path -LiteralPath $file)) { Stop-Pack "ffmpeg lisans dosyasi yok: $file" } }

# --- 2. Temiz klasore Release derleme (yalniz bu script'in kendi ciktilari silinir)
foreach ($path in $build, $pack, $zip) { if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Recurse -Force } }
Write-Host '== Release derleme ==' -ForegroundColor Cyan
dotnet build "$root\MyProject.UI\MyProject.UI.csproj" -c Release -o $build -p:DebugType=none -p:DebugSymbols=false -nologo -v q -clp:ErrorsOnly
if ($LASTEXITCODE -ne 0) { Stop-Pack 'derleme basarisiz' }

# --- 3. Paket klasoru
New-Item -ItemType Directory -Force -Path $pack, "$pack\x64", "$pack\ffmpeg", "$pack\lisanslar" | Out-Null
Get-ChildItem -LiteralPath $build -File | Where-Object { '.exe', '.dll', '.config' -contains $_.Extension.ToLowerInvariant() } | Copy-Item -Destination $pack
Copy-Item "$build\x64\*.dll" "$pack\x64"                      # yalniz x64: arm64, x86 ve macOS kutuphaneleri gerekmez
Copy-Item -LiteralPath $tools['ffmpeg'].FullName "$pack\ffmpeg\ffmpeg.exe"
Copy-Item -LiteralPath $tools['ffprobe'].FullName "$pack\ffmpeg\ffprobe.exe"
Copy-Item -LiteralPath $ffmpegLicense "$pack\ffmpeg\LICENSE.txt"
Copy-Item -LiteralPath $ffmpegReadme "$pack\ffmpeg\README.txt"
$info = Get-Content -LiteralPath $ffmpegReadme -TotalCount 12 -Encoding UTF8
@('ffmpeg ve ffprobe bu uygulamadan ayri programlardir; degistirilmeden dagitilir.', 'Derleme: https://www.gyan.dev/ffmpeg/builds/', '') +
    @($info | Where-Object { $_ -match '^(Version|License|Source Code):' }) | Out-File "$pack\ffmpeg\KAYNAK.txt" -Encoding utf8

Copy-Item "$PSScriptRoot\OKU.txt" $pack
Copy-Item "$root\docs\LISANSLAR.md" "$pack\lisanslar\LISANSLAR.txt"
Copy-Item "$root\MyProject.Engine\Fonts\OFL-*.txt" "$pack\lisanslar"
$nuget = if ($env:NUGET_PACKAGES) { $env:NUGET_PACKAGES } else { "$env:USERPROFILE\.nuget\packages" }
Copy-Item "$nuget\skiasharp\3.116.1\LICENSE.txt" "$pack\lisanslar\SkiaSharp.txt"
Copy-Item "$nuget\newtonsoft.json\13.0.3\LICENSE.md" "$pack\lisanslar\Newtonsoft.Json.txt"
Copy-Item "$nuget\system.memory\4.5.5\LICENSE.TXT" "$pack\lisanslar\System.Memory-Buffers-Vectors-Unsafe.txt"
Remove-Item -LiteralPath $build -Recurse -Force

# --- 4. Denetim: adlar, turler, kisisel yol
$files = @(Get-ChildItem -LiteralPath $pack -Recurse -File -Force)
Test-Names @($files | ForEach-Object { $_.FullName.Substring($pack.Length + 1) }) 'paket'
$personal = "C:\Users\$env:USERNAME"
foreach ($file in $files | Where-Object { $_.Name -like 'MyProject.*' -or '.txt', '.config' -contains $_.Extension }) {
    $bytes = [IO.File]::ReadAllBytes($file.FullName)
    foreach ($encoding in [Text.Encoding]::UTF8, [Text.Encoding]::Unicode) {
        if ($encoding.GetString($bytes).IndexOf($personal, [StringComparison]::OrdinalIgnoreCase) -ge 0) { Stop-Pack "kisisel yol geciyor: $($file.Name)" }
    }
}

# --- 5. Zip
if (-not $NoZip) {
    Write-Host '== Zip ==' -ForegroundColor Cyan
    Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
    [IO.Compression.ZipFile]::CreateFromDirectory($pack, $zip, [IO.Compression.CompressionLevel]::Optimal, $true)
    $archive = [IO.Compression.ZipFile]::OpenRead($zip)
    try { $entries = @($archive.Entries | Where-Object { $_.Name } | ForEach-Object { $_.FullName.Replace('/', '\').Substring('VideoEfektEditoru\'.Length) }) }
    finally { $archive.Dispose() }
    Test-Names $entries 'zip'
    if ($entries.Count -ne $files.Count) { Stop-Pack "zip'te $($entries.Count), klasorde $($files.Count) dosya var" }
}

# --- 6. Icindekiler
Write-Host '== Paketin ici ==' -ForegroundColor Cyan
foreach ($file in $files | Sort-Object FullName) { '{0,12:N0}  {1}' -f $file.Length, $file.FullName.Substring($pack.Length + 1) }
Write-Host ('PAKET HAZIR: {0} dosya, {1:N0} MB -> {2}' -f $files.Count, (($files | Measure-Object Length -Sum).Sum / 1MB), $pack) -ForegroundColor Green
if (-not $NoZip) { Write-Host ('ZIP: {0:N0} MB -> {1}' -f ((Get-Item $zip).Length / 1MB), $zip) -ForegroundColor Green }
exit 0
