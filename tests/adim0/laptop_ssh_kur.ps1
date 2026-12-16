# USBReDirector r1 - Laptop'a (Milas rolu) Windows'un kendi OpenSSH Server'ini kurar ve
# yalniz HopeBK'deki Claude anahtariyla, yalniz yerel agdan giris izni verir.
# Laptop'ta YONETICI PowerShell ile calistirilir. Parola girisi KAPATILMAZ (mevcut ayar korunur).
# Geri almak icin: .\laptop_ssh_kur.ps1 -Kaldir
param([switch]$Kaldir)
$ErrorActionPreference = 'Continue'  # PS 5.1: native komutlarin stderr uyarilari betigi durdurmasin

$admin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $admin) { Write-Host "HATA: Yonetici PowerShell ile calistirin." -ForegroundColor Red; exit 1 }

$anahtar = 'ssh-ed25519 AAAAC3NzaC1lZDI1NTE5AAAAIOqAx4UGXsHNkMdaGT1muak3mLKw+kTtnq9lasmZfhCk HopeBK-claude-usbredirector'
$akDosya = 'C:\ProgramData\ssh\administrators_authorized_keys'

if ($Kaldir) {
    if (Test-Path $akDosya) {
        (Get-Content $akDosya) | Where-Object { $_ -notlike '*HopeBK-claude-usbredirector*' } | Set-Content -Encoding ascii $akDosya
    }
    Stop-Service sshd -ErrorAction SilentlyContinue
    Set-Service sshd -StartupType Disabled -ErrorAction SilentlyContinue
    Write-Host "Claude anahtari kaldirildi, sshd durduruldu ve devre disi birakildi." -ForegroundColor Green
    exit 0
}

$cap = Get-WindowsCapability -Online -Name 'OpenSSH.Server*'
if ($cap.State -ne 'Installed') {
    Write-Host "OpenSSH Server kuruluyor (Windows Update'ten indirilir, birkac dakika surebilir)..."
    Add-WindowsCapability -Online -Name $cap.Name | Out-Null
}
Set-Service sshd -StartupType Automatic
Start-Service sshd

# Yonetici hesaplari icin anahtar dosyasi: yalniz Administrators ve SYSTEM erisebilmeli, yoksa sshd yok sayar.
if (-not (Test-Path $akDosya)) { New-Item -ItemType File -Path $akDosya -Force | Out-Null }
if (-not ((Get-Content $akDosya -ErrorAction SilentlyContinue) -contains $anahtar)) {
    Add-Content -Encoding ascii -Path $akDosya -Value $anahtar
}
icacls $akDosya /inheritance:r /grant 'Administrators:F' /grant 'SYSTEM:F' | Out-Null

# Guvenlik duvari: SSH'yi yalniz yerel alt aga ac.
$kural = Get-NetFirewallRule -Name 'OpenSSH-Server-In-TCP' -ErrorAction SilentlyContinue
if (-not $kural) {
    New-NetFirewallRule -Name 'OpenSSH-Server-In-TCP' -DisplayName 'OpenSSH Server (sshd)' -Enabled True -Direction Inbound -Protocol TCP -Action Allow -LocalPort 22 | Out-Null
}
Set-NetFirewallRule -Name 'OpenSSH-Server-In-TCP' -RemoteAddress LocalSubnet -Enabled True

Write-Host ""
Write-Host "Hazir. Claude'a su bilgileri verin:" -ForegroundColor Green
Write-Host ("  Kullanici adi : {0}" -f $env:USERNAME)
Get-NetIPAddress -AddressFamily IPv4 |
    Where-Object { $_.IPAddress -notlike '127.*' -and $_.IPAddress -notlike '169.254.*' } |
    ForEach-Object { "  IP            : {0} ({1})" -f $_.IPAddress, $_.InterfaceAlias }
Get-Service sshd | Format-Table Name, Status, StartType -AutoSize
