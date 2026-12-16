# USBReDirector kurulum dosyalarini uretir (tek dosya, .NET icerir; ek arac gerekmez):
#   dist\USBReDirector-Sunucu-Kurulum.exe   - sunucu rolu
#   dist\USBReDirector-Istemci-Kurulum.exe  - istemci rolu, sunucunun baglanti kodu gomulu (cift tikla kurulur, soru sormaz)
# Baglanti kodu sunucu penceresindeki "Copy connection code" ile alinir; verilmezse -Adres ve sunucu sertifikasindan uretilir.
#   .\paket_olustur.ps1 -Kod usbredir://193.192.114.127:47240/B25B...
#   .\paket_olustur.ps1 -Adres 193.192.114.127:47240 [-SunucuPfx ..\app\USBReDirector\sunucu.pfx]
param([string]$Kod, [string]$Adres, [string]$SunucuPfx, [string]$Cikti)
$ErrorActionPreference = 'Stop'
$kok = Split-Path $PSScriptRoot -Parent
if (-not $Cikti) { $Cikti = Join-Path $kok 'dist' }
if (-not $SunucuPfx) {
  # Sunucunun kendi ayarindaki sertifika (goreli yol program klasorune gore)
  $app = Join-Path $kok 'app\USBReDirector'
  $s = (Get-Content (Join-Path $app 'usbredirector.json') -Raw | ConvertFrom-Json).Sunucu.Sertifika
  $SunucuPfx = if ([IO.Path]::IsPathRooted($s)) { $s } else { Join-Path $app $s }
}
if (-not $Kod) {
  if (-not $Adres) { throw 'Baglanti kodu gerekli: -Kod usbredir://IP:PORT/PARMAKIZI ya da -Adres IP:PORT' }
  $cert = New-Object Security.Cryptography.X509Certificates.X509Certificate2 $SunucuPfx
  $sha = [Security.Cryptography.SHA256]::Create()
  $pin = ([BitConverter]::ToString($sha.ComputeHash($cert.RawData))) -replace '-', ''
  $Kod = "usbredir://$Adres/$pin"
}

New-Item -ItemType Directory -Force $Cikti | Out-Null
$yayin = Join-Path $Cikti 'yayin'
Remove-Item $yayin -Recurse -Force -ErrorAction SilentlyContinue
& dotnet publish (Join-Path $kok 'src\Redirector.App\Redirector.App.csproj') -c Release -p:PublishSingleFile=true -o $yayin -nologo -v q
if ($LASTEXITCODE) { throw "dotnet publish basarisiz ($LASTEXITCODE)" }
$exe = Join-Path $yayin 'USBReDirector.exe'

function Paketle([string]$ad, [string[]]$arg) {
  $hedef = Join-Path $Cikti $ad
  $p = Start-Process $exe -ArgumentList (@('--paketle', "`"$hedef`"") + $arg) -Wait -PassThru -NoNewWindow `
         -RedirectStandardOutput "$yayin\out.txt" -RedirectStandardError "$yayin\err.txt"
  if ($p.ExitCode) { throw ("$ad : " + (Get-Content "$yayin\err.txt" -Raw)) }
  $h = (Get-FileHash $hedef -Algorithm SHA256).Hash
  '{0}  {1:N1} MB  SHA256 {2}  ({3})' -f $ad, ((Get-Item $hedef).Length / 1MB), $h, ((Get-Content "$yayin\out.txt" -Raw) -replace '\s+$', '')
}
Paketle 'USBReDirector-Sunucu-Kurulum.exe' @('--rol', 'sunucu')
Paketle 'USBReDirector-Istemci-Kurulum.exe' @('--rol', 'istemci', '--kod', $Kod)
