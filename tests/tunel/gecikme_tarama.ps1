# USBReDirector r1 - mTLS ters tunel uzerinden yapay gecikme taramasi (HopeBK'de calisir)
# Her ek RTT degeri icin: laptop'taki istemciyi --ek-rtt-ms N ile yeniden baslatir (SSH), tunel baglaninca
# torbali_okuma.ps1 ile onbelleksiz okuma hizini olcer, istemcinin gecikme sapmasini toplar.
param(
    [int[]]$EkRtt = @(0, 20, 50, 100),
    [string]$Dosya = 'okuma_32.bin',
    [string]$Sha = 'D132B7E3A0E19B0611F6764CD1084F3E5B233932F01D1C2757125CD99EDFA805',
    [string]$BusId = '4-2',
    [string[]]$Modlar = @('zero-copy', 'low-latency')
)
$ErrorActionPreference = 'Continue'
$ssh = 'C:\Windows\System32\OpenSSH\ssh.exe'
$sshArgs = @('-i', "$env:USERPROFILE\.ssh\usbredirector_ed25519", '-o', 'BatchMode=yes', '-o', 'LogLevel=ERROR', 'hopeh@192.168.1.108')
$usbip = 'D:\CODE\ChatGPT\UfedWiFiPorter\app\usbip\client\usbip.exe'
$okuma = Join-Path $PSScriptRoot '..\adim0\torbali_okuma.ps1'
$ozet = @()
$i = 0
foreach ($n in $EkRtt) {
    $i++
    Write-Host ("[{0}/{1}] ek RTT {2} ms: istemci yeniden baslatiliyor" -f $i, $EkRtt.Count, $n)
    & $ssh @sshArgs "powershell -NoProfile -ExecutionPolicy Bypass -File C:\Users\hopeh\usbredirector\tunel\baslat.ps1 -EkRtt $n" 2>&1 | Out-Null
    $hazir = $false
    for ($k = 0; $k -lt 30 -and -not $hazir; $k++) {
        Start-Sleep -Seconds 2
        $l = & $usbip list -r 127.0.0.1 2>&1 | Out-String
        $hazir = $l -match [regex]::Escape($BusId)
    }
    if (-not $hazir) { Write-Host "  tunel hazir olmadi, atlaniyor" -ForegroundColor Red; continue }
    $cikti = & $okuma -Remote 127.0.0.1 -BusId $BusId -Dosya $Dosya -BeklenenSha $Sha -Modlar $Modlar -BlokKB 1024 *>&1 | Out-String -Width 200
    Write-Host $cikti
    $tel = & $ssh @sshArgs "powershell -NoProfile -Command Get-Content C:\Users\hopeh\usbredirector\tunel\tel-istemci.json" 2>$null | Out-String
    foreach ($m in [regex]::Matches($cikti, '\[(?<mod>[a-z-]+)\] blok \d+ KB: (?<mbs>[\d.]+) MB/s .*?SHA esit=(?<sha>\w+)')) {
        $ozet += [ordered]@{ ek_rtt_ms = $n; mod = $m.Groups['mod'].Value; mb_s = [double]$m.Groups['mbs'].Value; sha_esit = $m.Groups['sha'].Value; istemci_telemetri = $tel.Trim() }
    }
}
Write-Host ""
Write-Host "OZET"
$ozet | ForEach-Object { "{0,4} ms  {1,-12} {2,6} MB/s  SHA={3}" -f $_.ek_rtt_ms, $_.mod, $_.mb_s, $_.sha_esit }
$f = Join-Path $PSScriptRoot ("gecikme-{0}.json" -f (Get-Date -Format 'yyyyMMdd-HHmmss'))
$ozet | ConvertTo-Json -Depth 4 | Out-File -Encoding utf8 $f
"Sonuc: $f"
# Bitis: istemciyi gecikmesiz birak
& $ssh @sshArgs "powershell -NoProfile -ExecutionPolicy Bypass -File C:\Users\hopeh\usbredirector\tunel\baslat.ps1 -EkRtt 0" 2>&1 | Out-Null
