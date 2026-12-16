# Bir ölçüm turu (C# vekil usbiptap): kamerayı ayır, vekille yeniden bağla, OpenCV (MSMF 720p, 40 sn) ve Kamera uygulaması (30 sn) ölç.
#   .\tur_cs.ps1 -Ad T1 [-Ek '--patlama 1000:700 --tazele']
param([Parameter(Mandatory)][string]$Ad, [string]$Ek = '', [switch]$KameraYok, [int]$En = 1280, [int]$Boy = 720)
$D = 'D:\CODE\Claude\USBReDirector_r1\tests\saha\iso-donma'
$K = 'C:\Users\hopeh\AppData\Local\Temp\claude\D--CODE-Claude-USBReDirector-r1\39075b8d-d6ef-40cb-8b79-7744c00aee36\scratchpad\kam'
$u = 'D:\CODE\Claude\USBReDirector_r1\app\USBReDirector\usbip\usbip.exe'
$exe = 'D:\CODE\Claude\USBReDirector_r1\tests\usbip-tap-cs\bin\Release\net9.0\usbiptap.exe'
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
function KameraKapat {
  $A = [Windows.Automation.AutomationElement]
  $w = $A::RootElement.FindFirst('Children', (New-Object Windows.Automation.PropertyCondition($A::NameProperty, 'Camera')))
  if ($w) { $w.FindFirst('Descendants', (New-Object Windows.Automation.PropertyCondition($A::NameProperty, 'Close Camera'))).GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke(); Start-Sleep 3 }
}
KameraKapat
$p = cmd /c "`"$u`" port 2>&1"
for ($i = 0; $i -lt $p.Count; $i++) { if ($p[$i] -match '^Port (\d+):' ) { $no = [int]$Matches[1] }; if ($p[$i] -match '/2-5$') { cmd /c "`"$u`" detach -p $no 2>&1" | Out-Null } }
Get-CimInstance Win32_Process -Filter "Name='python.exe'" | ? CommandLine -match 'usbip_tap' | % { Stop-Process -Id $_.ProcessId -Force }
Get-Process usbiptap -ea 0 | Stop-Process -Force
Start-Sleep 5
Start-Process $exe -ArgumentList "3241 3240 140 $Ek" -RedirectStandardOutput "$D\tap_$Ad.log" -WindowStyle Hidden | Out-Null
Start-Sleep 2
for ($i = 0; $i -lt 6; $i++) { $o = cmd /c "`"$u`" -t 3241 attach -r 127.0.0.1 -b 2-5 --once 2>&1"; if ($o -match 'succes') { break }; Start-Sleep 4 }
for ($i = 0; $i -lt 20 -and -not (Get-PnpDevice -PresentOnly -Class Camera -ea 0 | ? FriendlyName -eq 'HD Webcam'); $i++) { Start-Sleep 1 }
Start-Sleep 6
$cv = & python -I "$K\uzun.py" $K MJPG $En $Boy 40 2>&1 | ? { $_ -notmatch '^\[' }
$kare = ($cv | ? { $_ -match 'kare=' } | % { [int]($_ -replace '.*kare=\s*(\d+).*', '$1') })
"$Ad OpenCV ${En}x${Boy}: " + ($kare -join ' ') + ("  | ort {0:0.0} fps" -f (($kare | Measure-Object -Average).Average))
if (-not $KameraYok) {
  Start-Process 'shell:AppsFolder\Microsoft.WindowsCamera_8wekyb3d8bbwe!App'
  Start-Sleep 10
  "$Ad Kamera uyg.: " + (& 'D:\CODE\Claude\USBReDirector_r1\tests\gui\kamera_fps.ps1' -Sure 30)
  KameraKapat
}
"$Ad vekil: " + ((Get-Content "$D\tap_$Ad.log" -ea 0 | Select-Object -Last 1) -join '')
