# USBReDirector r1 - Adim 0: HopeBK (Torbali, sunucu) tarafi USB/IP test betigi
# Laptop'taki usbipd-win'in paylastigi flash bellegi bu PC'ye baglar, olcer, ayirir.
#
# Kullanim (YONETICI PowerShell onerilir):
#   .\torbali_test.ps1 -Remote 192.168.1.X                  -> RTT + port + uzak cihaz listesi
#   .\torbali_test.ps1 -Remote 192.168.1.X -BusId 2-3       -> bagla, yaz/oku hiz testi, ayir
#   ... -TestMB 512 -ReceiveMode low-latency -BagliBirak
#
# Hiz testi: bellege TestMB boyutunda rastgele bir dosya yazilir (WriteThrough), cihaz
# AYRILIP YENIDEN BAGLANIR (Windows onbellegi bosalir + yeniden baglanma da sinanir),
# dosya okunur ve SHA-256 karsilastirilir. Test dosyasi sonunda silinir.
# Bellekteki mevcut dosyalara dokunulmaz; yine de bos bir bellek kullanin.
param(
    [Parameter(Mandatory = $true)][string]$Remote,
    [string]$BusId,
    [int]$TestMB = 256,
    [ValidateSet('zero-copy', 'low-latency')][string]$ReceiveMode = 'zero-copy',
    [string]$Usbip = 'D:\CODE\ChatGPT\UfedWiFiPorter\app\usbip\client\usbip.exe',
    [int]$BeklemeSn = 60,
    [switch]$BagliBirak,
    # Cihaz zaten bagliysa (ornegin yazma korumasi elle kapatildiysa) ilk baglama atlanir:
    [int]$MevcutPort = 0,
    [string]$MevcutHarf
)
$ErrorActionPreference = 'Continue'  # PS 5.1: native komutlarin stderr uyarilari betigi durdurmasin
$sonuc = [ordered]@{
    zaman = (Get-Date).ToString('o'); remote = $Remote; busid = $BusId
    receive_mode = $ReceiveMode; test_mb = $TestMB; adimlar = @()
}
$sonucDosya = Join-Path $PSScriptRoot ("sonuc-{0}.json" -f (Get-Date -Format 'yyyyMMdd-HHmmss'))

function Baslik($t) { Write-Host ""; Write-Host "=== $t ===" -ForegroundColor Cyan }
function Kaydet { $sonuc | ConvertTo-Json -Depth 6 | Out-File -Encoding utf8 $sonucDosya; Write-Host "Sonuc: $sonucDosya" }
function Adim($ad, $veri) { $sonuc.adimlar += [ordered]@{ ad = $ad; zaman = (Get-Date).ToString('o'); veri = $veri } }

function Usbip([string[]]$argv) {
    $out = & $Usbip @argv 2>&1 | ForEach-Object { "$_" }
    [pscustomobject]@{ kod = $LASTEXITCODE; cikti = ($out -join "`n") }
}

function HarfliDiskler {
    @(Get-Volume | Where-Object { $_.DriveLetter } | ForEach-Object { "$($_.DriveLetter)" })
}

function YeniDiskBekle($onceki) {
    $sw = [Diagnostics.Stopwatch]::StartNew()
    while ($sw.Elapsed.TotalSeconds -lt $BeklemeSn) {
        $yeni = @(HarfliDiskler | Where-Object { $onceki -notcontains $_ })
        if ($yeni.Count -gt 0) { return [pscustomobject]@{ harf = $yeni[0]; sn = [math]::Round($sw.Elapsed.TotalSeconds, 2) } }
        Start-Sleep -Milliseconds 500
    }
    return $null
}

function Bagla {
    $r = Usbip @('attach', '-r', $Remote, '-b', $BusId, '--once', '--terse', '--receive-mode', $ReceiveMode)
    $port = $null
    if ($r.cikti -match '(?m)^\s*(\d+)\s*$') { $port = [int]$Matches[1] }
    [pscustomobject]@{ kod = $r.kod; cikti = $r.cikti; port = $port }
}

function Ayir($port) {
    if ($port) { Usbip @('detach', '-p', "$port") } else { Usbip @('detach', '--all') }
}

if (-not (Test-Path $Usbip)) { Write-Host "usbip.exe bulunamadi: $Usbip" -ForegroundColor Red; exit 1 }
$admin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
$sonuc.yonetici = $admin
if (-not $admin) { Write-Host "Not: yonetici degil; attach yetki hatasi verirse yonetici PowerShell ile tekrar deneyin." -ForegroundColor Yellow }

Baslik "Ag: RTT ve 3240"
$ping = Test-Connection -ComputerName $Remote -Count 10 -ErrorAction SilentlyContinue
if ($ping) {
    $rtt = $ping | Measure-Object -Property ResponseTime -Average -Minimum -Maximum
    "RTT ms: ort {0:N1} / min {1} / max {2} ({3}/10 yanit)" -f $rtt.Average, $rtt.Minimum, $rtt.Maximum, $rtt.Count
    Adim 'ping' @{ ort_ms = $rtt.Average; min_ms = $rtt.Minimum; max_ms = $rtt.Maximum; yanit = $rtt.Count }
} else { Write-Host "Ping yanit vermedi (laptop ICMP'yi engelliyor olabilir)." -ForegroundColor Yellow; Adim 'ping' @{ yanit = 0 } }
$tnc = Test-NetConnection -ComputerName $Remote -Port 3240 -WarningAction SilentlyContinue
"TCP 3240: $($tnc.TcpTestSucceeded)"
Adim 'tcp3240' @{ basarili = $tnc.TcpTestSucceeded }
if (-not $tnc.TcpTestSucceeded) { Write-Host "3240'a ulasilamiyor: laptopta usbipd servisi ve guvenlik duvari (ag profili Private mi?) kontrol edilmeli." -ForegroundColor Red; Kaydet; exit 1 }

Baslik "Uzak cihaz listesi"
$l = Usbip @('list', '-r', $Remote)
$l.cikti
Adim 'list' @{ kod = $l.kod; cikti = $l.cikti }
if (-not $BusId) { Write-Host "BusId verilmedi; yalniz liste alindi." -ForegroundColor Green; Kaydet; exit 0 }

Baslik "Baglama 1 ($BusId, $ReceiveMode)"
$once = HarfliDiskler
$sw = [Diagnostics.Stopwatch]::StartNew()
if ($MevcutPort -gt 0 -and $MevcutHarf) {
    $b1 = [pscustomobject]@{ kod = 0; cikti = 'mevcut baglanti kullanildi'; port = $MevcutPort }
    $d1 = [pscustomobject]@{ harf = $MevcutHarf.TrimEnd(':'); sn = 0 }
} else {
    $b1 = Bagla
    "attach kod=$($b1.kod) port=$($b1.port)`n$($b1.cikti)"
    $d1 = YeniDiskBekle $once
}
$sonucB1 = @{ kod = $b1.kod; port = $b1.port; cikti = $b1.cikti; attach_toplam_sn = [math]::Round($sw.Elapsed.TotalSeconds, 2) }
if (-not $d1) {
    Write-Host "Yeni surucu harfi $BeklemeSn sn icinde gelmedi." -ForegroundColor Red
    $sonucB1.disk = $null
    $sonucB1.usbip_port = (Usbip @('port')).cikti
    Adim 'baglama1' $sonucB1; Kaydet; exit 1
}
"Surucu harfi: $($d1.harf):  (diskin gorunmesi $($d1.sn) sn)"
$sonucB1.disk = $d1.harf; $sonucB1.disk_gorunme_sn = $d1.sn
$pnp = Get-PnpDevice -PresentOnly -Class DiskDrive -ErrorAction SilentlyContinue | Select-Object FriendlyName, InstanceId, Status
$sonucB1.diskdrive = @($pnp | ForEach-Object { "$($_.FriendlyName) | $($_.InstanceId) | $($_.Status)" })
Adim 'baglama1' $sonucB1

$dosya = "$($d1.harf):\usbredirector_test_$([guid]::NewGuid().ToString('N')).bin"
Baslik "Yazma testi ($TestMB MB -> $dosya)"
$blok = 1MB
$tampon = New-Object byte[] $blok
$rng = [Security.Cryptography.RandomNumberGenerator]::Create()
$sha = [Security.Cryptography.SHA256]::Create()
$fs = New-Object IO.FileStream($dosya, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write, [IO.FileShare]::None, $blok, [IO.FileOptions]::WriteThrough)
$sw = [Diagnostics.Stopwatch]::StartNew()
$yazmaHatasi = $null
try {
    for ($i = 0; $i -lt $TestMB; $i++) {
        $rng.GetBytes($tampon)
        [void]$sha.TransformBlock($tampon, 0, $blok, $null, 0)
        $fs.Write($tampon, 0, $blok)
        if ((($i + 1) % [math]::Max(1, [int]($TestMB / 10))) -eq 0) { "  yazildi {0}/{1} MB" -f ($i + 1), $TestMB }
    }
    $fs.Flush($true)
} catch { $yazmaHatasi = $_.Exception.InnerException.Message; if (-not $yazmaHatasi) { $yazmaHatasi = $_.Exception.Message } }
finally { $fs.Dispose() }
$yazSn = $sw.Elapsed.TotalSeconds
if ($yazmaHatasi) {
    Write-Host "Yazma hatasi ($i. MB): $yazmaHatasi" -ForegroundColor Red
    $ro = (Get-Disk | Where-Object { (Get-Partition -DiskNumber $_.Number -ErrorAction SilentlyContinue).DriveLetter -contains $d1.harf } | Select-Object -First 1).IsReadOnly
    Adim 'yazma' @{ hata = $yazmaHatasi; mb_yazilan = $i; disk_salt_okunur = $ro }
    Remove-Item -LiteralPath $dosya -Force -ErrorAction SilentlyContinue
    if (-not $BagliBirak) { $a = Ayir $b1.port; Adim 'son_ayirma' @{ kod = $a.kod; cikti = $a.cikti } }
    $sonuc.basarili = $false; Kaydet; exit 1
}
[void]$sha.TransformFinalBlock($tampon, 0, 0)
$hashYaz = [BitConverter]::ToString($sha.Hash).Replace('-', '')
"Yazma: {0:N2} MB/s ({1:N1} sn)" -f ($TestMB / $yazSn), $yazSn
Adim 'yazma' @{ mb = $TestMB; sn = [math]::Round($yazSn, 2); mb_s = [math]::Round($TestMB / $yazSn, 2); sha256 = $hashYaz }

Baslik "Ayirma + yeniden baglama (onbellek bosaltma ve yeniden baglanma testi)"
$a1 = Ayir $b1.port
"detach kod=$($a1.kod) $($a1.cikti)"
$sw = [Diagnostics.Stopwatch]::StartNew()
while ((HarfliDiskler) -contains $d1.harf -and $sw.Elapsed.TotalSeconds -lt $BeklemeSn) { Start-Sleep -Milliseconds 500 }
$ayrilmaSn = [math]::Round($sw.Elapsed.TotalSeconds, 2)
Start-Sleep -Seconds 2
$once2 = HarfliDiskler
$sw = [Diagnostics.Stopwatch]::StartNew()
$b2 = Bagla
$d2 = YeniDiskBekle $once2
Adim 'yeniden_baglama' @{ detach_kod = $a1.kod; ayrilma_sn = $ayrilmaSn; attach_kod = $b2.kod; port = $b2.port; disk = $(if ($d2) { $d2.harf }); disk_gorunme_sn = $(if ($d2) { $d2.sn }); toplam_sn = [math]::Round($sw.Elapsed.TotalSeconds, 2) }
if (-not $d2) { Write-Host "Yeniden baglamada disk gelmedi." -ForegroundColor Red; Kaydet; exit 1 }
"Yeniden baglandi: $($d2.harf): port=$($b2.port) ($($d2.sn) sn)"
$dosya = $dosya -replace '^[A-Z]:', "$($d2.harf):"

Baslik "Okuma testi + SHA-256 dogrulama"
$sha2 = [Security.Cryptography.SHA256]::Create()
$fs = New-Object IO.FileStream($dosya, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::Read, $blok, [IO.FileOptions]::SequentialScan)
$sw = [Diagnostics.Stopwatch]::StartNew()
$toplam = 0
while (($n = $fs.Read($tampon, 0, $blok)) -gt 0) { [void]$sha2.TransformBlock($tampon, 0, $n, $null, 0); $toplam += $n }
$fs.Dispose()
$okuSn = $sw.Elapsed.TotalSeconds
[void]$sha2.TransformFinalBlock($tampon, 0, 0)
$hashOku = [BitConverter]::ToString($sha2.Hash).Replace('-', '')
$esit = ($hashOku -eq $hashYaz)
"Okuma: {0:N2} MB/s ({1:N1} sn), SHA-256 esit: {2}" -f (($toplam / 1MB) / $okuSn), $okuSn, $esit
Adim 'okuma' @{ bayt = $toplam; sn = [math]::Round($okuSn, 2); mb_s = [math]::Round(($toplam / 1MB) / $okuSn, 2); sha256 = $hashOku; sha256_esit = $esit }

# Yeniden baglamada WriteProtect korumayi geri acarsa silme basarisiz olur; sessiz gecme, bildir.
Remove-Item -LiteralPath $dosya -Force -ErrorAction SilentlyContinue
$kaldi = Test-Path -LiteralPath $dosya
if ($kaldi) { Write-Host "UYARI: test dosyasi silinemedi (disk salt okunur olabilir): $dosya" -ForegroundColor Yellow }
Adim 'test_dosyasi_silme' @{ dosya = $dosya; silindi = (-not $kaldi) }

if (-not $BagliBirak) {
    Baslik "Ayirma"
    $a2 = Ayir $b2.port
    "detach kod=$($a2.kod) $($a2.cikti)"
    Adim 'son_ayirma' @{ kod = $a2.kod; cikti = $a2.cikti }
}
$sonuc.basarili = $esit
Kaydet
