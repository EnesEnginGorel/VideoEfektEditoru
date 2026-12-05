param([int]$Dakika = 45)
# Ekranı kilitlenmeden tutar, parlaklığı 0 yapar (siyah), bitince eski parlaklığı geri koyar.
# 1) SetThreadExecutionState: sistem + ekran uykusu yok.
# 2) Kullanıcı 40 sn'den uzun boştaysa 0 piksellik fare hareketi enjekte eder (boşta kalma sayacını sıfırlar;
#    ekran koruyucu / hareketsizlik kilidi tetiklenmez). Testler fareyi kullanırken boşta süre 40 sn'yi geçmez → karışmaz.
Add-Type @"
using System; using System.Runtime.InteropServices;
public static class Uyanik {
  [DllImport("kernel32.dll")] public static extern uint SetThreadExecutionState(uint f);
  [StructLayout(LayoutKind.Sequential)] public struct LASTINPUTINFO { public uint cbSize; public uint dwTime; }
  [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LASTINPUTINFO p);
  [StructLayout(LayoutKind.Sequential)] struct MOUSEINPUT { public int dx, dy; public uint data, flags, time; public IntPtr extra; }
  [StructLayout(LayoutKind.Sequential)] struct INPUT { public uint type; public MOUSEINPUT mi; }
  [DllImport("user32.dll")] static extern uint SendInput(uint n, INPUT[] i, int size);
  public static uint IdleMs() { var l = new LASTINPUTINFO(); l.cbSize = 8; GetLastInputInfo(ref l); return (uint)Environment.TickCount - l.dwTime; }
  public static void Nudge() { var i = new INPUT[1]; i[0].type = 0; i[0].mi.flags = 1; SendInput(1, i, Marshal.SizeOf(typeof(INPUT))); }
}
"@
$log = Join-Path $env:TEMP 'bm_ekran_acik.log'
$wmi = Get-CimInstance -Namespace root/wmi -ClassName WmiMonitorBrightnessMethods
$eski = (Get-CimInstance -Namespace root/wmi -ClassName WmiMonitorBrightness).CurrentBrightness
Set-Content -Path (Join-Path $env:TEMP 'bm_brightness_eski.txt') -Value $eski
Invoke-CimMethod -InputObject $wmi -MethodName WmiSetBrightness -Arguments @{Timeout=0; Brightness=0} | Out-Null
"$(Get-Date -f HH:mm:ss) başladı, eski parlaklık $eski, $Dakika dk" | Add-Content $log
$bitis = (Get-Date).AddMinutes($Dakika)
try {
  while ((Get-Date) -lt $bitis) {
    [Uyanik]::SetThreadExecutionState([Convert]::ToUInt32("80000003",16)) | Out-Null   # ES_CONTINUOUS | ES_SYSTEM_REQUIRED | ES_DISPLAY_REQUIRED
    if ([Uyanik]::IdleMs() -gt 40000) { [Uyanik]::Nudge(); "$(Get-Date -f HH:mm:ss) dürtme, boşta şimdi $([Uyanik]::IdleMs()) ms" | Add-Content $log }
    if (Get-Process LogonUI -ErrorAction SilentlyContinue) { "$(Get-Date -f HH:mm:ss) UYARI: LogonUI var (kilit)" | Add-Content $log }
    Start-Sleep -Seconds 15
  }
} finally {
  [Uyanik]::SetThreadExecutionState([Convert]::ToUInt32("80000000",16)) | Out-Null
  Invoke-CimMethod -InputObject $wmi -MethodName WmiSetBrightness -Arguments @{Timeout=0; Brightness=[byte]$eski} | Out-Null
  "$(Get-Date -f HH:mm:ss) bitti, parlaklık $eski geri" | Add-Content $log
}
