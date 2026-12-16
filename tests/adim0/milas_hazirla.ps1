# USBReDirector r1 - Adim 0: Milas rolundeki makine (bu evdeki diger laptop) hazirlik betigi
# Laptop'ta YONETICI PowerShell ile calistirilir. usbipd-win 5.3.0 gerekir:
#   winget install --exact dorssel.usbipd-win
#
# Kullanim:
#   .\milas_hazirla.ps1                          -> durum + cihaz listesi (degisiklik yapmaz)
#   .\milas_hazirla.ps1 -BusId 2-3               -> o porttaki cihazi paylasima ac (usbipd bind)
#   .\milas_hazirla.ps1 -BusId 2-3 -Politika     -> bind yerine AutoBind politikasi (port beyaz listesi testi)
#   .\milas_hazirla.ps1 -Temizle                 -> tum paylasimlari ve politikalari kaldir
param(
    [string]$BusId,
    [switch]$Politika,
    [switch]$Temizle
)
$ErrorActionPreference = 'Continue'  # PS 5.1: native komutlarin stderr uyarilari betigi durdurmasin

function Baslik($t) { Write-Host ""; Write-Host "=== $t ===" -ForegroundColor Cyan }

$admin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $admin) { Write-Host "HATA: Yonetici PowerShell ile calistirin." -ForegroundColor Red; exit 1 }

$usbipd = Get-Command usbipd -ErrorAction SilentlyContinue
if (-not $usbipd) {
    Write-Host "usbipd-win kurulu degil. Kurulum: winget install --exact dorssel.usbipd-win" -ForegroundColor Yellow
    exit 1
}

Baslik "Surum ve servis"
& usbipd --version
Get-Service usbipd | Format-Table Name, Status, StartType -AutoSize

Baslik "Bu makinenin IPv4 adresleri (HopeBK'de -Remote olarak verilecek)"
Get-NetIPAddress -AddressFamily IPv4 |
    Where-Object { $_.IPAddress -notlike '127.*' -and $_.IPAddress -notlike '169.254.*' } |
    Format-Table InterfaceAlias, IPAddress, PrefixLength -AutoSize

Baslik "3240 portu icin guvenlik duvari kurallari"
$kurallar = Get-NetFirewallPortFilter -Protocol TCP -ErrorAction SilentlyContinue |
    Where-Object { $_.LocalPort -eq '3240' } | Get-NetFirewallRule -ErrorAction SilentlyContinue
if ($kurallar) {
    foreach ($k in $kurallar) {
        $adr = $k | Get-NetFirewallAddressFilter
        "{0} | Enabled={1} Direction={2} Action={3} Profile={4} RemoteAddress={5}" -f $k.DisplayName, $k.Enabled, $k.Direction, $k.Action, $k.Profile, ($adr.RemoteAddress -join ',')
    }
} else {
    Write-Host "3240 icin kural bulunamadi. HopeBK baglanamazsa ag profili ve guvenlik duvari kontrol edilmeli." -ForegroundColor Yellow
}
Get-NetConnectionProfile | Format-Table InterfaceAlias, NetworkCategory -AutoSize

if ($Temizle) {
    Baslik "Temizlik"
    & usbipd unbind --all
    & usbipd policy remove --all
    & usbipd list
    exit 0
}

Baslik "USB cihazlari (usbipd list)"
& usbipd list

if (-not $BusId) {
    Write-Host ""
    Write-Host "Flash bellegi takin, listede BUSID sutunundan bulun ve tekrar calistirin:" -ForegroundColor Green
    Write-Host "  .\milas_hazirla.ps1 -BusId <BUSID>            (dogrudan paylasim)"
    Write-Host "  .\milas_hazirla.ps1 -BusId <BUSID> -Politika  (AutoBind port politikasi)"
    Write-Host "UYARI: klavye, fare, dokunmatik yuzey veya kameranin BUSID'sini secmeyin; paylasilan cihaz bu laptoptan kopar."
    exit 0
}

if ($Politika) {
    Baslik "AutoBind politikasi: $BusId"
    & usbipd policy add --effect Allow --operation AutoBind --busid $BusId
    & usbipd policy list
} else {
    Baslik "Paylasim: $BusId"
    & usbipd bind --busid $BusId
}
& usbipd list
Write-Host ""
Write-Host "Hazir. HopeBK'de: .\torbali_test.ps1 -Remote <bu laptopun IP'si> -BusId $BusId" -ForegroundColor Green
