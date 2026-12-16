# Windows Kamera uygulamasının önizlemesinin saniyede kaç kez değiştiğini ölçer (gösterilen kare hızının alt sınırı).
# Pencere PrintWindow ile (öne almadan) olabildiğince sık yakalanır; önizleme bölgesinin küçük örneklemesi bir öncekinden
# farklıysa yeni kare sayılır. Yakalama hızı da basılır: ölçülebilen en yüksek kare hızı odur.
#   .\kamera_fps.ps1 -Sure 30
param([int]$Sure = 30, [string]$Baslik = 'Camera')
Add-Type -ReferencedAssemblies System.Drawing @"
using System; using System.Drawing; using System.Runtime.InteropServices;
public static class KamFps {
  [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern IntPtr FindWindow(string c, string t);
  [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr h, IntPtr hdc, uint f);
  [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out R r);
  [StructLayout(LayoutKind.Sequential)] struct R { public int L, T, Ri, B; }
  public static string Olc(string baslik, int sure) {
    var h = FindWindow("ApplicationFrameWindow", baslik);
    if (h == IntPtr.Zero) return "pencere yok";
    R r; GetWindowRect(h, out r); int w = r.Ri - r.L, ht = r.B - r.T;
    var bmp = new Bitmap(w, ht);
    var sw = System.Diagnostics.Stopwatch.StartNew();
    long onceki = 0; int yakalama = 0; var sn = new int[sure + 1]; var yk = new int[sure + 1];
    while (sw.Elapsed.TotalSeconds < sure) {
      using (var g = Graphics.FromImage(bmp)) { var hdc = g.GetHdc(); PrintWindow(h, hdc, 2); g.ReleaseHdc(hdc); }
      // önizleme bölgesi: pencerenin ortası (%10-%85 yatay, %20-%80 dikey), 24x24 örnek
      long s = 0;
      for (int y = 0; y < 24; y++) for (int x = 0; x < 24; x++) {
        var c = bmp.GetPixel(w / 10 + x * (w * 75 / 100) / 24, ht / 5 + y * (ht * 60 / 100) / 24);
        s = s * 31 + (c.R >> 3) * 1024 + (c.G >> 3) * 32 + (c.B >> 3);
      }
      int k = (int)sw.Elapsed.TotalSeconds; yk[k]++; yakalama++;
      if (s != onceki) { sn[k]++; onceki = s; }
    }
    var sb = new System.Text.StringBuilder();
    int top = 0; for (int i = 0; i < sure; i++) { sb.Append(sn[i]).Append(' '); top += sn[i]; }
    return string.Format("degisim/sn: {0}\nort {1:0.0} degisim/sn, yakalama {2:0.0}/sn", sb, top / (double)sure, yakalama / (double)sure);
  }
}
"@
[KamFps]::Olc($Baslik, $Sure)
