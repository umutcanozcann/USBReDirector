# Düzleştirme turu: usbip-win2 -> playoutproxy (3242, IsoPrefetchRelay pace) -> usbiptap (3241, ağ benzetimi) -> sunucu (3240)
# OpenCV (MSMF 720p, 40 sn) ve Kamera uygulaması (30 sn) ölçülür.
#   .\tur_pl.ps1 -Ad P1 -Ek '--patlama 1000:700 --sadece-iso' [-Duzlestirmesiz]
param([Parameter(Mandatory)][string]$Ad, [string]$Ek = '', [switch]$Duzlestirmesiz, [switch]$KameraYok, [int]$Derinlik = 64)
$D = 'D:\CODE\Claude\USBReDirector_r1\tests\saha\iso-donma'
$K = 'C:\Users\hopeh\AppData\Local\Temp\claude\D--CODE-Claude-USBReDirector-r1\39075b8d-d6ef-40cb-8b79-7744c00aee36\scratchpad\kam'
$u = 'D:\CODE\Claude\USBReDirector_r1\app\USBReDirector\usbip\usbip.exe'
$tap = 'D:\CODE\Claude\USBReDirector_r1\tests\usbip-tap-cs\bin\Release\net9.0\usbiptap.exe'
$pl = 'D:\CODE\Claude\USBReDirector_r1\tests\playout-proxy\bin\Release\net9.0\playoutproxy.exe'
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
function KameraKapat {
  $A = [Windows.Automation.AutomationElement]
  $w = $A::RootElement.FindFirst('Children', (New-Object Windows.Automation.PropertyCondition($A::NameProperty, 'Camera')))
  if ($w) { $w.FindFirst('Descendants', (New-Object Windows.Automation.PropertyCondition($A::NameProperty, 'Close Camera'))).GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke(); Start-Sleep 3 }
}
KameraKapat
$p = cmd /c "`"$u`" port 2>&1"
for ($i = 0; $i -lt $p.Count; $i++) { if ($p[$i] -match '^Port (\d+):' ) { $no = [int]$Matches[1] }; if ($p[$i] -match '/2-5$') { cmd /c "`"$u`" detach -p $no 2>&1" | Out-Null } }
Get-Process usbiptap, playoutproxy -ea 0 | Stop-Process -Force
Start-Sleep 5
Start-Process $tap -ArgumentList "3241 3240 150 $Ek" -RedirectStandardOutput "$D\tap_$Ad.log" -WindowStyle Hidden | Out-Null
$port = 3241
if (-not $Duzlestirmesiz) {
  Start-Process $pl -ArgumentList "3242 3241 $Derinlik 150" -RedirectStandardOutput "$D\playout_$Ad.log" -WindowStyle Hidden | Out-Null
  $port = 3242
}
Start-Sleep 2
for ($i = 0; $i -lt 6; $i++) { $o = cmd /c "`"$u`" -t $port attach -r 127.0.0.1 -b 2-5 --once 2>&1"; if ($o -match 'succes') { break }; Start-Sleep 4 }
"$Ad bagla ($port): $o"
for ($i = 0; $i -lt 20 -and -not (Get-PnpDevice -PresentOnly -Class Camera -ea 0 | ? FriendlyName -eq 'HD Webcam'); $i++) { Start-Sleep 1 }
Start-Sleep 6
$cv = & python -I "$K\uzun.py" $K MJPG 1280 720 40 2>&1 | ? { $_ -notmatch '^\[' }
$kare = ($cv | ? { $_ -match 'kare=' } | % { [int]($_ -replace '.*kare=\s*(\d+).*', '$1') })
"$Ad OpenCV 720p: " + ($kare -join ' ') + ("  | ort {0:0.0} fps" -f (($kare | Measure-Object -Average).Average))
if (-not $KameraYok) {
  Start-Process 'shell:AppsFolder\Microsoft.WindowsCamera_8wekyb3d8bbwe!App'
  Start-Sleep 10
  "$Ad Kamera uyg.: " + (& 'D:\CODE\Claude\USBReDirector_r1\tests\gui\kamera_fps.ps1' -Sure 30)
  KameraKapat
}
"$Ad vekil: " + ((Get-Content "$D\tap_$Ad.log" -ea 0 | Select-Object -Last 1) -join '')
if (-not $Duzlestirmesiz) { "$Ad duzlestirme gunlugu:"; Get-Content "$D\playout_$Ad.log" -ea 0 | Select-Object -Last 8 }
