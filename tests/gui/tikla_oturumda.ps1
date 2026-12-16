param([int]$X, [int]$Y)
$d = 'C:\Users\hopeh\usbredirector\gui'; $log = "$d\tik.txt"; Remove-Item $log, "$d\tik.png" -ErrorAction SilentlyContinue
$arg = "-NoProfile -ExecutionPolicy Bypass -File `"C:\Users\hopeh\usbredirector\tikla.ps1`" -X $X -Y $Y -Log `"$log`""
$a = New-ScheduledTaskAction -Execute powershell.exe -Argument $arg
$p = New-ScheduledTaskPrincipal -UserId ((Get-CimInstance Win32_ComputerSystem).UserName) -LogonType Interactive -RunLevel Limited
Register-ScheduledTask -TaskName USBReDirector_tik_gecici -Action $a -Principal $p -Force | Out-Null
Start-ScheduledTask -TaskName USBReDirector_tik_gecici; Start-Sleep 9
Unregister-ScheduledTask -TaskName USBReDirector_tik_gecici -Confirm:$false
Get-Content $log -ErrorAction SilentlyContinue
