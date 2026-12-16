// IsoBuffer benzetimi: gerçek kamera yanıtlarını (rets_lan.bin) 16 ms aralıkla üretir, alıcıyı senaryoya göre çeker,
// iletilen akışın UVC tutarlılığını (kare tamlığı, FID değişimi) denetler.
//   dotnet run -- ../saha/iso-donma/rets_lan.bin
using System.Buffers.Binary;
using System.Diagnostics;
using Redirector.Tunnel;

var msgs = new List<byte[]>();
using (var f = File.OpenRead(args[0]))
{
    var len = new byte[4];
    while (f.Read(len) == 4) { var m = new byte[BitConverter.ToInt32(len)]; f.ReadExactly(m); msgs.Add(m); }
}
Console.WriteLine($"{msgs.Count} yanıt ({msgs.Count * 16 / 1000.0:0} sn)");

Senaryo("Takılma: 10. ve 25. sn'de 1,5 sn (alıcı birikimi 2 kat hızla çekebilir)", (t) => !(t is >= 10_000 and < 11_500 || t is >= 25_000 and < 26_500), 2.0);
Senaryo("Bant açığı: alıcı üretimin %30'u", _ => true, 0.30);
SenaryoHiz("Geçici açık: 0-10 sn tam, 10-30 sn %30, 30-48 sn 3 kat hızlı (yetişme)", t => t < 10_000 ? 2.0 : t < 30_000 ? 0.30 : 3.0);

// Hız zamanla değişen senaryo: her 16 ms'de alıcı 'oran' kadar istek çekebilir; tampon derinliği her 2 sn'de basılır
void SenaryoHiz(string ad, Func<double, double> oranFn)
{
    var log = new List<string>();
    var buf = new IsoBuffer(m => log.Add(m), "test");
    long t0 = Stopwatch.GetTimestamp(), f = Stopwatch.Frequency;
    var delivered = new List<byte[]>(); double kredi = 0; var derinlik = new List<string>();
    for (var i = 0; i < msgs.Count; i++)
    {
        var tms = i * 16.0; var now = t0 + (long)(tms * f / 1000);
        buf.Add((byte[])msgs[i].Clone(), now);
        kredi += oranFn(tms);
        while (kredi >= 1 && buf.TryTake(now, out var r)) { delivered.Add(r); kredi -= 1; }
        if (kredi > 4) kredi = 4;
        if (i % 125 == 0) derinlik.Add($"{tms / 1000:0}s:{buf.Count * 16 / 1000.0:0.0}");
    }
    var (kare, eksik, fidHata) = Denetle(delivered);
    Console.WriteLine($"\n== {ad}");
    Console.WriteLine($"   üretilen {buf.Produced}, iletilen {buf.Served}, kalan {buf.Count} ({buf.Count * 16 / 1000.0:0.0} sn), atılan kare {buf.DroppedFrames}, atılan istek {buf.DroppedUrbs}, en büyük tampon {buf.MaxCount * 16 / 1000.0:0.0} sn, sınır en çok {buf.MaxCapMs / 1000:0.0} sn");
    Console.WriteLine($"   iletilen akış: tam kare {kare}, eksik/bozuk kare {eksik}, FID hatası {fidHata}");
    Console.WriteLine($"   tampon (sn:derinlik sn): {string.Join(" ", derinlik)}");
    foreach (var l in log.Take(8)) Console.WriteLine("   günlük: " + l);
}
Senaryo("Kusursuz hat", _ => true, 1.0);
Eski("ESKİ politika (64 istekte en eskiyi at) — bant açığı %30", _ => true, 0.30);
Eski("ESKİ politika — takılma", (t) => !(t is >= 10_000 and < 11_500 || t is >= 25_000 and < 26_500), 2.0);

void Eski(string ad, Func<double, bool> acik, double oran)
{
    var q = new Queue<byte[]>(); var delivered = new List<byte[]>(); double kredi = 0; int atilan = 0;
    for (var i = 0; i < msgs.Count; i++)
    {
        q.Enqueue(msgs[i]); while (q.Count > 64) { q.Dequeue(); atilan++; }
        if (!acik(i * 16.0)) continue;
        kredi += oran;
        while (kredi >= 1 && q.Count > 0) { delivered.Add(q.Dequeue()); kredi -= 1; }
        if (kredi > 4) kredi = 4;
    }
    var (kare, eksik, fidHata) = Denetle(delivered);
    Console.WriteLine($"\n== {ad}\n   atılan istek {atilan}; iletilen akış: tam kare {kare}, eksik/bozuk kare {eksik}, FID hatası {fidHata}");
}

void Senaryo(string ad, Func<double, bool> acik, double oran)
{
    var log = new List<string>();
    var buf = new IsoBuffer(m => log.Add(m), "test");
    long t0 = Stopwatch.GetTimestamp(), f = Stopwatch.Frequency;
    var delivered = new List<byte[]>();
    double kredi = 0;
    for (var i = 0; i < msgs.Count; i++)
    {
        var tms = i * 16.0;
        var now = t0 + (long)(tms * f / 1000);
        buf.Add((byte[])msgs[i].Clone(), now);
        if (!acik(tms)) continue;
        kredi += oran;
        while (kredi >= 1 && buf.TryTake(now, out var r)) { delivered.Add(r); kredi -= 1; }
        if (kredi > 4) kredi = 4;
    }
    var (kare, eksik, fidHata) = Denetle(delivered);
    Console.WriteLine($"\n== {ad}");
    Console.WriteLine($"   üretilen {buf.Produced}, iletilen {buf.Served}, atılan kare {buf.DroppedFrames}, atılan istek {buf.DroppedUrbs}, en büyük tampon {buf.MaxCount} ({buf.MaxCount * 16 / 1000.0:0.00} sn), sınır en çok {buf.MaxCapMs / 1000:0.0} sn, UVC {buf.IsUvc}");
    Console.WriteLine($"   iletilen akış: tam kare {kare}, eksik/bozuk kare {eksik}, FID hatası {fidHata}");
    foreach (var l in log.Take(8)) Console.WriteLine("   günlük: " + l);
}

// Kare: FID aynı kalan paketler dizisi, EOF ile biter. Tam kare = başı önceki kare EOF'undan hemen sonra, sonu EOF.
static (int Tam, int Eksik, int FidHata) Denetle(List<byte[]> rets)
{
    int tam = 0, eksik = 0, fidHata = 0; int? fid = null; bool icinde = false, basTemiz = true; int sonFid = -1;
    foreach (var m in rets)
    {
        var alen = (int)BinaryPrimitives.ReadUInt32BigEndian(m.AsSpan(24));
        var npk = (int)BinaryPrimitives.ReadUInt32BigEndian(m.AsSpan(32));
        var d = 48 + alen; var pos = 48;
        for (var i = 0; i < npk; i++)
        {
            var a = (int)BinaryPrimitives.ReadUInt32BigEndian(m.AsSpan(d + i * 16 + 8));
            // Yalnız başlıklı dolgu paketleri (EOF'suz) kare sayımına girmez
            if (a >= 2 && (a > m[pos] || (m[pos + 1] & 2) != 0))
            {
                var fl = m[pos + 1]; var fi = fl & 1; var eof = (fl & 2) != 0;
                if (!icinde) { if (fi == sonFid) fidHata++; icinde = true; fid = fi; }
                else if (fi != fid) { eksik++; fid = fi; basTemiz = false; } // EOF görülmeden FID değişti: önceki kare eksik
                if (eof) { if (basTemiz) tam++; else eksik++; icinde = false; sonFid = fi; basTemiz = true; }
            }
            pos += a;
        }
    }
    return (tam, eksik, fidHata);
}
