# USBReDirector r1 - Adim 0: salt okunur hiz testi (WriteProtect acikken de calisir)
# Uzak bellegi baglar, bellekteki bir dosyayi Windows onbellegini atlayarak (FILE_FLAG_NO_BUFFERING)
# okur, SHA-256 hesaplar, ayirir. Her receive-mode icin ayri tur.
#   .\torbali_okuma.ps1 -Remote 192.168.1.108 -BusId 2-1 -Dosya okuma_test.bin -BeklenenSha <hash>
param(
    [Parameter(Mandatory = $true)][string]$Remote,
    [Parameter(Mandatory = $true)][string]$BusId,
    [Parameter(Mandatory = $true)][string]$Dosya,
    [string]$BeklenenSha,
    [string[]]$Modlar = @('zero-copy', 'low-latency'),
    [int[]]$BlokKB = @(1024),
    [string]$Usbip = 'D:\CODE\ChatGPT\UfedWiFiPorter\app\usbip\client\usbip.exe',
    [int]$BeklemeSn = 60
)
$ErrorActionPreference = 'Continue'

Add-Type -TypeDefinition @"
using System; using System.Runtime.InteropServices; using Microsoft.Win32.SafeHandles; using System.Security.Cryptography;
public static class OnbelleksizOku {
  [DllImport("kernel32.dll", SetLastError=true, CharSet=CharSet.Unicode)] static extern SafeFileHandle CreateFile(string n, uint a, uint s, IntPtr sa, uint c, uint f, IntPtr t);
  [DllImport("kernel32.dll", SetLastError=true)] static extern bool ReadFile(SafeFileHandle h, IntPtr b, uint n, out uint r, IntPtr o);
  [DllImport("kernel32.dll")] static extern IntPtr VirtualAlloc(IntPtr a, UIntPtr s, uint t, uint p);
  [DllImport("kernel32.dll")] static extern bool VirtualFree(IntPtr a, UIntPtr s, uint t);
  // FILE_FLAG_NO_BUFFERING | FILE_FLAG_SEQUENTIAL_SCAN; tampon VirtualAlloc ile sayfa hizali
  public static string Oku(string path, uint blk, out long toplam) {
    var h = CreateFile(path, 0x80000000, 1, IntPtr.Zero, 3, 0x20000000 | 0x08000000, IntPtr.Zero);
    if (h.IsInvalid) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
    IntPtr buf = VirtualAlloc(IntPtr.Zero, (UIntPtr)blk, 0x3000, 4);
    var managed = new byte[blk]; var sha = SHA256.Create(); toplam = 0; uint r;
    try {
      while (ReadFile(h, buf, blk, out r, IntPtr.Zero) && r > 0) {
        Marshal.Copy(buf, managed, 0, (int)r); sha.TransformBlock(managed, 0, (int)r, null, 0); toplam += r;
      }
      sha.TransformFinalBlock(managed, 0, 0);
    } finally { VirtualFree(buf, UIntPtr.Zero, 0x8000); h.Dispose(); }
    return BitConverter.ToString(sha.Hash).Replace("-", "");
  }
}
"@

function Harfler { @(Get-Volume | Where-Object { $_.DriveLetter } | ForEach-Object { "$($_.DriveLetter)" }) }
$sonuclar = @()
foreach ($mod in $Modlar) {
    $once = Harfler
    $sw = [Diagnostics.Stopwatch]::StartNew()
    $out = & $Usbip attach -r $Remote -b $BusId --once --terse --receive-mode $mod 2>&1 | ForEach-Object { "$_" }
    $port = if (($out -join "`n") -match '(?m)^\s*(\d+)\s*$') { [int]$Matches[1] } else { $null }
    $harf = $null
    while (-not $harf -and $sw.Elapsed.TotalSeconds -lt $BeklemeSn) {
        $yeni = @(Harfler | Where-Object { $once -notcontains $_ }); if ($yeni) { $harf = $yeni[0] } else { Start-Sleep -Milliseconds 300 }
    }
    # Surucu harfi gelse de dosya sistemi hemen hazir olmayabilir; dosya gorunene kadar bekle
    while ($harf -and -not (Test-Path -LiteralPath "${harf}:\$Dosya") -and $sw.Elapsed.TotalSeconds -lt $BeklemeSn) { Start-Sleep -Milliseconds 300 }
    $gorunme = [math]::Round($sw.Elapsed.TotalSeconds, 2)
    if (-not $harf -or -not (Test-Path -LiteralPath "${harf}:\$Dosya")) {
        Write-Host "[$mod] disk/dosya gelmedi (harf=$harf): $out" -ForegroundColor Red
        if ($port) { & $Usbip detach -p $port 2>&1 | Out-Null }; continue
    }
    foreach ($kb in $BlokKB) {
        $toplam = 0L; $hash = $null
        $sw = [Diagnostics.Stopwatch]::StartNew()
        $hash = [OnbelleksizOku]::Oku("${harf}:\$Dosya", [uint32]($kb * 1KB), [ref]$toplam)
        $sn = $sw.Elapsed.TotalSeconds
        $esit = if ($BeklenenSha) { $hash -eq $BeklenenSha.ToUpper() } else { $null }
        $mbs = [math]::Round(($toplam / 1MB) / $sn, 2)
        "[{0}] blok {1} KB: {2} MB/s ({3:N1} sn, {4} MB) port={5} disk {6} sn, SHA esit={7}" -f $mod, $kb, $mbs, $sn, ($toplam / 1MB), $port, $gorunme, $esit
        $sonuclar += [ordered]@{ mod = $mod; blok_kb = $kb; mb_s = $mbs; sn = [math]::Round($sn, 2); bayt = $toplam; disk_gorunme_sn = $gorunme; sha256 = $hash; sha256_esit = $esit }
    }
    & $Usbip detach -p $port 2>&1 | Out-Null
    Start-Sleep -Seconds 10  # usbipd cihazi birakip yerel surucuye vermeden yeniden baglanirsa "Device not found by bus id" olur
}
$f = Join-Path $PSScriptRoot ("okuma-{0}.json" -f (Get-Date -Format 'yyyyMMdd-HHmmss'))
[ordered]@{ zaman = (Get-Date).ToString('o'); remote = $Remote; busid = $BusId; dosya = $Dosya; sonuclar = $sonuclar } | ConvertTo-Json -Depth 5 | Out-File -Encoding utf8 $f
"Sonuc: $f"
