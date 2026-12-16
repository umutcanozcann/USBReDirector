<#
  USBReDirector — kurulum / ortam hazırlama
  ------------------------------------------------------------
  VARSAYILAN (parametresiz): sistemi DENETLER ve bağımlılıkları İNDİRİR.
  Hiçbir kernel sürücüsü kurmaz, reboot gerektirmez, sistem ayarı değiştirmez.

  Sürücü kurulumu AYRI ve BİLEREK yapılır (sistem değişikliği + olası reboot):
    .\kurulum.ps1 -InstallImport     # usbip-win2 (UDE/VHCI = IMPORT tarafı) kurucusunu çalıştırır
    .\kurulum.ps1 -InstallExport     # usbipd-win (EXPORT tarafı) kurar (winget)
    .\kurulum.ps1 -IncludeWireGuard  # WireGuard kurucusunu da indirir (tünel)

  Mimari (neyin ne olduğu için USB-IP-BILGI-DEVRI.md'ye bak):
    EXPORT (cihaz sahibi PC)  = usbipd-win  → fiziksel USB cihazını ağa açar
    IMPORT (tüketici PC)      = usbip-win2  → cihazı UDE ile yerelde gösterir (Microsoft imzalı, Secure Boot/HVCI açık çalışır)
    TÜNEL (internet)          = WireGuard   → USB/IP'de şifreleme yok; internete çıplak açma
#>
[CmdletBinding()]
param(
    [switch]$InstallImport,
    [switch]$InstallExport,
    [switch]$IncludeWireGuard
)
$ErrorActionPreference = 'Stop'
$root      = $PSScriptRoot
$deps      = Join-Path $root 'deps'
$downloads = Join-Path $deps 'downloads'

# Kanıtlanmış (önceki prototip'da ölçülen) sürümler — yenisi çıkmış olabilir, güncelliği kontrol et.
$usbipWin2Tag   = 'v.0.9.8.0'
$usbipWin2Asset = 'USBip-0.9.8.0-x64.exe'
$usbipWin2Url   = "https://github.com/vadimgrn/usbip-win2/releases/download/$usbipWin2Tag/$usbipWin2Asset"
$wireGuardUrl   = 'https://download.wireguard.com/windows-client/wireguard-installer.exe'

function Write-Head($text) { Write-Host "`n=== $text ===" -ForegroundColor Cyan }

# ---------------------------------------------------------------------------
# 1) Host denetimi — Secure Boot / HVCI / TESTSIGNING / admin / UDE mevcut mu
#    (usbip-win2 Microsoft imzalı olduğu için TESTSIGNING'e GEREK YOK.)
# ---------------------------------------------------------------------------
Write-Head 'Sistem denetimi'
if (-not ('URDHostIntegrity' -as [type])) {
    Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public static class URDHostIntegrity {
    [StructLayout(LayoutKind.Sequential)] public struct Info { public uint Length; public uint Options; }
    [DllImport("ntdll.dll")] private static extern int NtQuerySystemInformation(int kind, ref Info value, uint length, out uint returned);
    public static uint Read() {
        var value = new Info { Length = 8 }; uint returned;
        var status = NtQuerySystemInformation(103, ref value, 8, out returned);
        if (status < 0 || returned != 8) throw new InvalidOperationException("Code Integrity query failed: 0x" + status.ToString("X8"));
        return value.Options;
    }
}
'@
}
$flags = [URDHostIntegrity]::Read()
$secureBoot = $null
try { $secureBoot = (Get-ItemProperty -LiteralPath 'HKLM:\SYSTEM\CurrentControlSet\Control\SecureBoot\State' -Name UEFISecureBootEnabled -ErrorAction Stop).UEFISecureBootEnabled -eq 1 } catch {}
$principal = [Security.Principal.WindowsPrincipal]::new([Security.Principal.WindowsIdentity]::GetCurrent())
$isAdmin = $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
$host_ = [ordered]@{
    schema                = 1
    timestamp             = [DateTimeOffset]::Now.ToString('o')
    codeIntegrityFlags    = ('0x{0:X8}' -f $flags)
    testSignedCodeAllowed = ($flags -band 2) -ne 0
    kernelIntegrityForced = ($flags -band 1) -ne 0
    hvciEnabled           = ($flags -band 0x400) -ne 0
    secureBootEnabled     = $secureBoot
    elevatedAdministrator = $isAdmin
    udecxPresent          = Test-Path -LiteralPath 'C:\Windows\System32\drivers\udecx.sys'
    wingetPresent         = [bool](Get-Command winget -ErrorAction SilentlyContinue)
}
$host_.GetEnumerator() | ForEach-Object { Write-Host ('  {0,-22}: {1}' -f $_.Key, $_.Value) }
New-Item -ItemType Directory -Force -Path $deps, $downloads | Out-Null
$host_ | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $deps 'host-report.json') -Encoding utf8

# ---------------------------------------------------------------------------
# 2) Proje iskeleti
# ---------------------------------------------------------------------------
Write-Head 'Proje iskeleti'
foreach ($d in 'src','tools','logs','deps') {
    $p = Join-Path $root $d
    if (-not (Test-Path -LiteralPath $p)) { New-Item -ItemType Directory -Force -Path $p | Out-Null; Write-Host "  oluşturuldu: $d" }
    else { Write-Host "  zaten var : $d" }
}

# ---------------------------------------------------------------------------
# 3) Bağımlılıkları indir (kurmaz) + SHA-256 manifest
# ---------------------------------------------------------------------------
function Get-Dep($url, $name) {
    $out = Join-Path $downloads $name
    if (Test-Path -LiteralPath $out) { Write-Host "  zaten indirilmiş: $name"; return $out }
    Write-Host "  indiriliyor: $name"
    Invoke-WebRequest -Uri $url -OutFile $out -UseBasicParsing
    return $out
}

Write-Head 'Bağımlılıklar (indirme — KURMAZ)'
$manifest = [ordered]@{ downloadedAt = [DateTimeOffset]::Now.ToString('o'); files = @() }

$udeInstaller = Get-Dep $usbipWin2Url $usbipWin2Asset
$manifest.files += [ordered]@{ role='import/UDE'; source=$usbipWin2Url; file=$usbipWin2Asset
    sha256=(Get-FileHash -LiteralPath $udeInstaller -Algorithm SHA256).Hash }

if ($IncludeWireGuard) {
    $wg = Get-Dep $wireGuardUrl 'wireguard-installer.exe'
    $manifest.files += [ordered]@{ role='tunnel/WireGuard'; source=$wireGuardUrl; file='wireguard-installer.exe'
        sha256=(Get-FileHash -LiteralPath $wg -Algorithm SHA256).Hash }
}
$manifest | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $deps 'download-manifest.json') -Encoding utf8
Write-Host "  manifest: deps\download-manifest.json (SHA-256 kayıtlı — bağımsız üretici hash doğrulaması DEĞİL)"

# ---------------------------------------------------------------------------
# 4) (Opsiyonel, bilerek) kurulumlar — sistem değişikliği
# ---------------------------------------------------------------------------
if ($InstallExport) {
    Write-Head 'EXPORT kurulumu — usbipd-win (winget)'
    if (-not $isAdmin) { throw 'usbipd-win kurulumu yönetici ister. PowerShell''i Yönetici olarak aç.' }
    if (-not $host_.wingetPresent) { throw 'winget yok. usbipd-win''i elle kur: https://github.com/dorssel/usbipd-win/releases' }
    winget install --exact --id dorssel.usbipd-win --accept-source-agreements --accept-package-agreements
}

if ($InstallImport) {
    Write-Head 'IMPORT kurulumu — usbip-win2 (UDE/VHCI)'
    if (-not $isAdmin) { throw 'usbip-win2 kurulumu yönetici ister. PowerShell''i Yönetici olarak aç.' }
    Write-Host "  DİKKAT: kernel sürücüsü kurar; filtre bileşeni REBOOT isteyebilir (3010)." -ForegroundColor Yellow
    Write-Host "  Kurucu çalıştırılıyor: $udeInstaller"
    Start-Process -FilePath $udeInstaller -Wait
}

# ---------------------------------------------------------------------------
# 5) Özet ve sıradaki adımlar
# ---------------------------------------------------------------------------
Write-Head 'Özet / sıradaki adımlar'
if (-not $host_.elevatedAdministrator) { Write-Host '  • Sürücü kurmak için PowerShell''i YÖNETİCİ olarak aç.' -ForegroundColor Yellow }
Write-Host "  • EXPORT (cihaz sahibi PC):  .\kurulum.ps1 -InstallExport   (sonra: usbipd list / usbipd bind -b <BUSID>)"
Write-Host "  • IMPORT (tüketici PC):      .\kurulum.ps1 -InstallImport   (sonra: deps\downloads\$usbipWin2Asset ile kur; usbip.exe attach)"
Write-Host "  • TÜNEL (internet):          .\kurulum.ps1 -IncludeWireGuard"
Write-Host "  • İlk hedef cihaz: USB flash/depolama (bulk — gecikmeye toleranslı). Webcam/HID/ses sonra (ISO yok, RTT hassas)."
Write-Host "  • Ayrıntı: USB-IP-BILGI-DEVRI.md" -ForegroundColor DarkGray
Write-Host ""
Write-Host 'Hazırlık tamam. Sürücü kurulumu seçilmediyse sistemde hiçbir değişiklik yapılmadı.' -ForegroundColor Green
