# Pencerenin (PrintWindow karesindeki) X,Y noktasindaki alt pencereye mesajla sol tik gonderir; gercek fare oynamaz
param([int]$X, [int]$Y, [string]$Log)
Add-Type @"
using System; using System.Runtime.InteropServices; using System.Text;
public static class TK {
  [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
  [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
  [DllImport("user32.dll")] public static extern bool ScreenToClient(IntPtr h, ref POINT p);
  [DllImport("user32.dll")] public static extern IntPtr ChildWindowFromPointEx(IntPtr h, POINT p, uint f);
  [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h, uint m, IntPtr w, IntPtr l);
  [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr a, int x, int y, int cx, int cy, uint f);
  [DllImport("user32.dll")] public static extern IntPtr WindowFromPoint(POINT p);
  [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr h);
  [DllImport("user32.dll", CharSet=CharSet.Unicode)] public static extern int GetClassName(IntPtr h, StringBuilder s, int n);
}
"@
$p = Get-Process USBReDirector | ? { $_.MainWindowHandle -ne 0 } | select -First 1
$r = New-Object TK+RECT; [void][TK]::GetWindowRect($p.MainWindowHandle, [ref]$r)
$h = $p.MainWindowHandle
$top = $h
$ikon = [TK]::IsIconic($top)
[void][TK]::SetWindowPos($top, [IntPtr](-1), 0, 0, 0, 0, 0x13)   # HWND_TOPMOST, NOSIZE|NOMOVE|NOACTIVATE
Start-Sleep -Milliseconds 300
while ($true) {
  $pt = New-Object TK+POINT; $pt.X = $r.L + $X; $pt.Y = $r.T + $Y; [void][TK]::ScreenToClient($h, [ref]$pt)
  $c = [TK]::ChildWindowFromPointEx($h, $pt, 1)   # CWP_SKIPINVISIBLE
  if ($c -eq [IntPtr]::Zero -or $c -eq $h) { break }; $h = $c
}
$pt = New-Object TK+POINT; $pt.X = $r.L + $X; $pt.Y = $r.T + $Y; [void][TK]::ScreenToClient($h, [ref]$pt)
$sb = New-Object Text.StringBuilder 256; [void][TK]::GetClassName($h, $sb, 256)
$sp = New-Object TK+POINT; $sp.X = $r.L + $X; $sp.Y = $r.T + $Y
$wfp = ([TK]::WindowFromPoint($sp) -eq $h)
$lp = [IntPtr](($pt.Y -shl 16) -bor ($pt.X -band 0xFFFF))
[void][TK]::PostMessage($h, 0x200, [IntPtr]0, $lp)  # WM_MOUSEMOVE
[void][TK]::PostMessage($h, 0x201, [IntPtr]1, $lp)  # WM_LBUTTONDOWN
[void][TK]::PostMessage($h, 0x202, [IntPtr]0, $lp)  # WM_LBUTTONUP
"hedef $($sb) istemci=($($pt.X),$($pt.Y)) simge=$ikon enUstte=$wfp" | Out-File $Log -Encoding utf8
Start-Sleep 2
& 'C:\Users\hopeh\usbredirector\gui\pencere_yakala.ps1' -Surec USBReDirector -Cikti 'C:\Users\hopeh\usbredirector\gui\tik.png' | Out-File $Log -Append -Encoding utf8
[void][TK]::SetWindowPos($top, [IntPtr](-2), 0, 0, 0, 0, 0x13)   # HWND_NOTOPMOST
