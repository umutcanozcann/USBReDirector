# USBReDirector r1 - laptop (Milas rolu) uzerinde bir tunel istemcisini (yeniden) baslatir.
# Ayni -Ad ile calisan onceki istemciyi durdurur; digerlerine dokunmaz.
# Win32_Process.Create ile baslatilir: SSH oturumu kapansa da (ya da ag degisse de) calismaya devam eder.
#   .\laptop_baslat.ps1 -Ad milas-usb -Sunucu 203.0.113.10:47240
#   .\laptop_baslat.ps1 -Ad milas-ssh -Sunucu 203.0.113.10:47241 -Hedef 127.0.0.1:22
param(
    [Parameter(Mandatory = $true)][string]$Ad,
    [Parameter(Mandatory = $true)][string]$Sunucu,
    [string]$Hedef = '127.0.0.1:3240',
    [int]$EkRtt = 0,
    [string]$SunucuPin = '1A2B3C4D2A1296B062B4F82BE34E7D11F053BB7BABECA645D13A1CF6106A7F64'
)
$d = 'C:\Users\hopeh\usbredirector\tunel'
Get-CimInstance Win32_Process -Filter "Name='tunel.exe'" |
    Where-Object { $_.CommandLine -match "--ad $([regex]::Escape($Ad))(\s|$)" } |
    ForEach-Object { Stop-Process -Id $_.ProcessId -Force; "durduruldu pid=$($_.ProcessId)" }
$log = "$d\istemci-$Ad.log"
$cmd = "cmd.exe /c `"cd /d $d && tunel.exe istemci --sunucu $Sunucu --hedef $Hedef --sertifika istemci.pfx --sunucu-pin $SunucuPin --ad $Ad --ek-rtt-ms $EkRtt --telemetri $d\tel-$Ad.json > $log 2>&1`""
$r = Invoke-CimMethod -ClassName Win32_Process -MethodName Create -Arguments @{ CommandLine = $cmd; CurrentDirectory = $d }
"Create ReturnValue=$($r.ReturnValue) pid=$($r.ProcessId) log=$log"
