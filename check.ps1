# check.ps1 - tek kalite kapisi: cozumu derler, tools\ altindaki tum *Sandbox projelerini calistirir.
# Kullanim: powershell -NoProfile -ExecutionPolicy Bypass -File check.ps1 [-NoBuild]
# Cikis kodu 0 = her sey gecti, 1 = derleme ya da en az bir sandbox kaldi.
param([switch]$NoBuild)

$root = $PSScriptRoot
$failed = @()

if (-not $NoBuild) {
    Write-Host "== Derleme: MyProject.sln ==" -ForegroundColor Cyan
    dotnet build "$root\MyProject.sln" -nologo -v q
    if ($LASTEXITCODE -ne 0) {
        Write-Host "SONUC: DERLEME BASARISIZ" -ForegroundColor Red
        exit 1
    }
}

$sandboxes = @(Get-ChildItem -Path "$root\tools" -Filter "*Sandbox.csproj" -Recurse -ErrorAction SilentlyContinue)
if ($sandboxes.Count -eq 0) {
    Write-Host "(tools\ altinda henuz sandbox yok)"
}

foreach ($proj in $sandboxes) {
    Write-Host ""
    Write-Host "== $($proj.BaseName) ==" -ForegroundColor Cyan
    $sw = [Diagnostics.Stopwatch]::StartNew()
    dotnet run --project "$($proj.FullName)" --no-build
    $code = $LASTEXITCODE
    $sw.Stop()
    if ($code -ne 0) {
        $failed += $proj.BaseName
        Write-Host "-> $($proj.BaseName) KALDI (cikis kodu $code, $([int]$sw.Elapsed.TotalSeconds) sn)" -ForegroundColor Red
    } else {
        Write-Host "-> $($proj.BaseName) GECTI ($([int]$sw.Elapsed.TotalSeconds) sn)" -ForegroundColor Green
    }
}

Write-Host ""
if ($failed.Count -gt 0) {
    Write-Host "SONUC: KALANLAR -> $($failed -join ', ')" -ForegroundColor Red
    exit 1
}
Write-Host "SONUC: TUM KONTROLLER GECTI ($($sandboxes.Count) sandbox)" -ForegroundColor Green
exit 0
