# Sunucu uygulamasını (app\USBReDirector) son derlemeyle günceller ve isteğe bağlı olarak düzleştirme derinliğini ayarlar.
# Düzgün kapatır (bağlı cihazlar ayrılır, UPnP eşlemesi silinir), dosyaları kopyalar, yeniden başlatır.
#   .\sunucu_kur.ps1 [-Duzlestirme 64] [-SadeceAyar]
param([int]$Duzlestirme = -1, [switch]$SadeceAyar)
$app = 'D:\CODE\Claude\USBReDirector_r1\app\USBReDirector'
$src = 'D:\CODE\Claude\USBReDirector_r1\src\Redirector.App\bin\Release\net9.0-windows'
$files = 'USBReDirector.exe','USBReDirector.dll','USBReDirector.pdb','USBReDirector.deps.json','USBReDirector.runtimeconfig.json','Redirector.Core.dll','Redirector.Core.pdb'
Start-Process "$app\USBReDirector.exe" -ArgumentList '--kapat'
for ($i = 0; $i -lt 30 -and (Get-Process USBReDirector -ErrorAction SilentlyContinue); $i++) { Start-Sleep 1 }
if (Get-Process USBReDirector -ErrorAction SilentlyContinue) { "KAPANMADI"; return }
if (-not $SadeceAyar) { foreach ($f in $files) { Copy-Item "$src\$f" "$app\$f" -Force } }
if ($Duzlestirme -ge 0) {
  $j = Get-Content "$app\usbredirector.json" -Raw | ConvertFrom-Json
  if ($j.Sunucu.PSObject.Properties['IsoDuzlestirme']) { $j.Sunucu.IsoDuzlestirme = $Duzlestirme } else { $j.Sunucu | Add-Member IsoDuzlestirme $Duzlestirme }
  $j | ConvertTo-Json -Depth 5 | Out-File -Encoding utf8 "$app\usbredirector.json"
}
Start-Process "$app\USBReDirector.exe" -WorkingDirectory $app
for ($i = 0; $i -lt 40; $i++) { Start-Sleep 2; if (Get-NetTCPConnection -LocalPort 47240 -State Established -ea 0) { break } }
"sunucu " + (Get-Item "$app\USBReDirector.dll").LastWriteTime + " | duzlestirme " + ((Get-Content "$app\usbredirector.json" -Raw | ConvertFrom-Json).Sunucu.IsoDuzlestirme) + " | istemci " + ((Get-NetTCPConnection -LocalPort 47240 -State Established -ea 0 | % RemoteAddress | select -Unique) -join ',')
