# Calisan bir surecin ana penceresini PrintWindow ile PNG'ye cizer (pencere arkada/ortulu olsa da).
#   .\pencere_yakala.ps1 -Surec USBReDirector -Cikti C:\...\pencere.png
param([Parameter(Mandatory = $true)][string]$Surec, [Parameter(Mandatory = $true)][string]$Cikti)
Add-Type -AssemblyName System.Drawing
Add-Type @"
using System; using System.Runtime.InteropServices;
public static class PW {
  [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr h, IntPtr hdc, uint flags);
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
  [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
}
"@
$p = Get-Process $Surec -ErrorAction Stop | Where-Object { $_.MainWindowHandle -ne 0 } | Select-Object -First 1
if (-not $p) { "pencere bulunamadi (tepside gizli olabilir)"; exit 1 }
$r = New-Object PW+RECT; [void][PW]::GetWindowRect($p.MainWindowHandle, [ref]$r)
$bmp = New-Object System.Drawing.Bitmap ($r.R - $r.L), ($r.B - $r.T)
$g = [System.Drawing.Graphics]::FromImage($bmp); $hdc = $g.GetHdc()
[void][PW]::PrintWindow($p.MainWindowHandle, $hdc, 2); $g.ReleaseHdc($hdc); $g.Dispose()
$bmp.Save($Cikti, [System.Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose()
"kaydedildi $Cikti"
