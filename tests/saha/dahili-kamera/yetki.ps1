# hs_ayarla.ps1'i oturumdaki kullanicinin YETKISIZ (Limited) belirteciyle calistirir; gecici zamanlanmis gorev sonra silinir
$o = "C:\Users\hopeh\usbredirector_adim0\hs_yetkisiz.txt"; Remove-Item $o -ErrorAction SilentlyContinue
$arg = "-NoProfile -ExecutionPolicy Bypass -Command `"& { whoami /groups | Select-String 'Mandatory Label'; & C:\Users\hopeh\usbredirector_adim0\hs_ayarla.ps1 } *> $o`""
$a = New-ScheduledTaskAction -Execute powershell.exe -Argument $arg
$p = New-ScheduledTaskPrincipal -UserId ((Get-CimInstance Win32_ComputerSystem).UserName) -LogonType Interactive -RunLevel Limited
Register-ScheduledTask -TaskName USBReDirector_yetki_testi -Action $a -Principal $p -Force | Out-Null
Start-ScheduledTask -TaskName USBReDirector_yetki_testi; Start-Sleep 10
Get-Content $o
Unregister-ScheduledTask -TaskName USBReDirector_yetki_testi -Confirm:$false
"gorev silindi: " + (-not (Get-ScheduledTask -TaskName USBReDirector_yetki_testi -ErrorAction SilentlyContinue))
