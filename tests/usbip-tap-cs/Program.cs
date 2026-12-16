// Hızlı USB/IP deney vekili (usbip_tap2.py'nin C# karşılığı): usbip-win2 (127.0.0.1:DINLE) <-> tünelin yerel ucu (HEDEF).
//   usbiptap DINLE HEDEF SURE_SN [--patlama P:T] [--gecikme MS] [--tazele] [--sof]
// --patlama P:T : her P ms'lik dönemin ilk T ms'inde alıcıya yanıt gönderilmez (patlamalı hat)
// --gecikme MS  : alıcıya giden her yanıt MS ms geciktirilir
// --tazele      : UVC PTS ve SCR.STC, karenin fazladan beklediği süre kadar ileri alınır (en az gecikmeli duruma göre,
//                 son 10 sn). Kare Windows'a varış anında yakalanmış görünür.
// --sof         : --tazele ile birlikte SCR.SOF da aynı süre (ms) ileri alınır
// Her 10 sn'de bir: iletilen ISO yanıtı, tam kare (EOF), yeniden yazılan paket ve güncel kaydırma basılır.
using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;

int listen = int.Parse(args[0]), target = int.Parse(args[1]); double sure = double.Parse(args[2]);
string? Opt(string n) => Array.IndexOf(args, n) is var i and >= 0 && i + 1 < args.Length ? args[i + 1] : null;
var patlama = Opt("--patlama")?.Split(':').Select(double.Parse).ToArray();
var gecikmeMs = double.Parse(Opt("--gecikme") ?? "0");
bool tazele = args.Contains("--tazele"), sofAyar = args.Contains("--sof");
// --sadece-iso: gecikme/patlama yalnız ISO yanıtlarına uygulanır; denetim ve diğer yanıtlar hemen gider (akış başlatma bozulmaz)
bool sadeceIso = args.Contains("--sadece-iso");
// --hiz MB:BAS:BIT : vekil açıldıktan sonra BAS ile BIT saniyeleri arasında ISO yanıtları MB MB/s ile sınırlanır (bant açığı benzetimi)
// Birden çok dilim virgülle: "1.2:20:40,5:40:100"
var hizlar = (Opt("--hiz") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries).Select(x => x.Split(':').Select(double.Parse).ToArray()).ToArray();
// --roi-yut: UVC ROI ayar isteklerini (SET_CUR, CS 0x14) kameraya iletmez, alıcıya "başarılı" yanıtı verir (deney)
bool roiYut = args.Contains("--roi-yut"); long roiYutulan = 0;
// --roi-onbellek: ROI okuma isteklerini (GET_*, CS 0x14) de kameraya iletmez; ilk gerçek yanıtı saklayıp sonrakileri ondan verir
bool roiOnbellek = args.Contains("--roi-onbellek");
var roiYanit = new ConcurrentDictionary<byte, byte[]>(); // bRequest -> yanıt verisi
var roiBekleyen = new ConcurrentDictionary<uint, byte>();  // sıra no -> bRequest (ilk gerçek yanıtı yakalamak için)
double jeton = 0, jetonSon = 0;
const double Saat = 15_000_000; // kameranın dwClockFrequency'si
var sw = Stopwatch.StartNew();
long isoRet = 0, eof = 0, yazilan = 0; double kaydirmaMs = 0, kaydirmaMax = 0;

var l = new TcpListener(IPAddress.Loopback, listen); l.Start();
Console.WriteLine($"dinleniyor {listen} -> {target} patlama={string.Join(':', patlama ?? [])} gecikme={gecikmeMs} tazele={tazele} sof={sofAyar}");
_ = Task.Run(async () =>
{
    while (true) { var c = await l.AcceptTcpClientAsync(); _ = Task.Run(() => Handle(c)); }
});
while (sw.Elapsed.TotalSeconds < sure)
{
    await Task.Delay(10_000);
    Console.WriteLine($"{sw.Elapsed.TotalSeconds,4:0} sn  ISO yanit {isoRet:N0}  EOF {eof:N0}  yeniden yazilan paket {yazilan:N0}  kaydirma son {kaydirmaMs:0} ms en cok {kaydirmaMax:0} ms  ROI yutulan {roiYutulan:N0}");
}
return;

async Task Handle(TcpClient c)
{
    using var s = new TcpClient(); await s.ConnectAsync(IPAddress.Loopback, target);
    c.NoDelay = s.NoDelay = true;
    var cs = c.GetStream(); var ss = s.GetStream();
    var dirs = new ConcurrentDictionary<uint, (bool In, bool Iso)>();
    var q = new BlockingCollection<(double Due, byte[] Msg)>();
    var yazKilit = new SemaphoreSlim(1, 1);
    var down = Task.Run(async () =>
    {
        var op = new byte[40]; if (!await Read(cs, op)) return; await ss.WriteAsync(op);
        var h = new byte[48];
        while (await Read(cs, h))
        {
            var cmd = U32(h, 0); var body = Array.Empty<byte>();
            if (cmd == 1)
            {
                var dir = U32(h, 12); var blen = (int)U32(h, 24); var npk = U32(h, 32);
                var iso = npk != 0 && npk != 0xFFFF_FFFF;
                body = new byte[(dir == 0 ? blen : 0) + (iso ? (int)npk * 16 : 0)];
                if (body.Length > 0 && !await Read(cs, body)) return;
                dirs[U32(h, 4)] = (dir == 1, iso);
                // SET_CUR (bmRequestType 0x21, bRequest 0x01), wValue yüksek bayt 0x14 = ROI
                if (roiYut && U32(h, 16) == 0 && dir == 0 && h[40] == 0x21 && h[41] == 0x01 && h[43] == 0x14)
                {
                    var r = new byte[48];
                    BinaryPrimitives.WriteUInt32BigEndian(r, 3);
                    BinaryPrimitives.WriteUInt32BigEndian(r.AsSpan(4), U32(h, 4));
                    BinaryPrimitives.WriteUInt32BigEndian(r.AsSpan(24), (uint)blen);
                    dirs.TryRemove(U32(h, 4), out _);
                    Interlocked.Increment(ref roiYutulan);
                    await yazKilit.WaitAsync();
                    try { await cs.WriteAsync(r); } finally { yazKilit.Release(); }
                    continue;
                }
                if (roiOnbellek && U32(h, 16) == 0 && dir == 1 && h[40] == 0xa1 && h[43] == 0x14)
                {
                    if (roiYanit.TryGetValue(h[41], out var veri))
                    {
                        var r = new byte[48 + veri.Length];
                        BinaryPrimitives.WriteUInt32BigEndian(r, 3);
                        BinaryPrimitives.WriteUInt32BigEndian(r.AsSpan(4), U32(h, 4));
                        BinaryPrimitives.WriteUInt32BigEndian(r.AsSpan(24), (uint)veri.Length);
                        veri.CopyTo(r, 48);
                        dirs.TryRemove(U32(h, 4), out _);
                        Interlocked.Increment(ref roiYutulan);
                        await yazKilit.WaitAsync();
                        try { await cs.WriteAsync(r); } finally { yazKilit.Release(); }
                        continue;
                    }
                    roiBekleyen[U32(h, 4)] = h[41];
                }
            }
            await ss.WriteAsync(h); if (body.Length > 0) await ss.WriteAsync(body);
        }
    });
    var up = Task.Run(async () =>
    {
        var rep = new byte[8]; if (!await Read(ss, rep)) return;
        var full = rep; if (U32(rep, 4) == 0) { full = new byte[320]; rep.CopyTo(full, 0); if (!await Read(ss, full.AsMemory(8))) return; }
        q.Add((0, full));
        var h = new byte[48];
        while (await Read(ss, h))
        {
            var cmd = U32(h, 0); byte[] m = h.ToArray();
            if (cmd == 3)
            {
                var alen = (int)U32(h, 24); var npk = U32(h, 32);
                var iso = npk != 0 && npk != 0xFFFF_FFFF;
                var dIn = dirs.TryRemove(U32(h, 4), out var d) ? d.In : alen > 0;
                m = new byte[48 + (dIn ? alen : 0) + (iso ? (int)npk * 16 : 0)]; h.CopyTo(m, 0);
                if (m.Length > 48 && !await Read(ss, m.AsMemory(48))) return;
                if (roiBekleyen.TryRemove(U32(h, 4), out var breq) && U32(h, 20) == 0 && alen > 0) roiYanit[breq] = m.AsSpan(48, alen).ToArray();
            }
            var isoYanit = U32(m, 0) == 3 && m.Length > 48 && U32(m, 32) is not 0 and not 0xFFFF_FFFF;
            if (sadeceIso && !isoYanit)
            {
                await yazKilit.WaitAsync();
                try { await cs.WriteAsync(m); } finally { yazKilit.Release(); }
                continue;
            }
            q.Add((sw.Elapsed.TotalMilliseconds + gecikmeMs, m));
        }
        q.CompleteAdding();
    });
    var send = Task.Run(async () =>
    {
        // Tazeleme durumu
        var mono = new LinkedList<(double T, double Ofs)>(); uint? ptsOnceki = null; long tur = 0;
        foreach (var (due, m) in q.GetConsumingEnumerable())
        {
            while (true)
            {
                var now = sw.Elapsed.TotalMilliseconds;
                if (due > now) { await Task.Delay(TimeSpan.FromMilliseconds(due - now)); continue; }
                if (patlama is { } p && (now % p[0]) < p[1]) { await Task.Delay(TimeSpan.FromMilliseconds(p[1] - now % p[0])); continue; }
                if (hizlar.FirstOrDefault(x => now / 1000 >= x[1] && now / 1000 < x[2]) is { } h && U32(m, 0) == 3 && m.Length > 48 && U32(m, 32) is not 0 and not 0xFFFF_FFFF)
                {
                    // Jeton kovası: saniyede h[0] MB, en çok 0,2 sn'lik birikim
                    jeton = Math.Min(h[0] * 1e6 * 0.2, jeton + (now - jetonSon) / 1000 * h[0] * 1e6); jetonSon = now;
                    if (jeton < m.Length) { await Task.Delay(TimeSpan.FromMilliseconds((m.Length - jeton) / (h[0] * 1e6) * 1000 + 1)); continue; }
                    jeton -= m.Length;
                }
                else jetonSon = now;
                break;
            }
            if (U32(m, 0) == 3 && m.Length > 48 && U32(m, 32) is var npk and not 0 and not 0xFFFF_FFFF)
            {
                Interlocked.Increment(ref isoRet);
                var alen = (int)U32(m, 24); var dsc = 48 + alen; var pos = 48; var t = sw.Elapsed.TotalSeconds;
                for (var i = 0; i < (int)npk; i++)
                {
                    var a = (int)BinaryPrimitives.ReadUInt32BigEndian(m.AsSpan(dsc + i * 16 + 8));
                    if (a >= 12 && m[pos] == 12)
                    {
                        var fl = m[pos + 1];
                        if ((fl & 0x02) != 0 && a > 12) Interlocked.Increment(ref eof);
                        if (tazele)
                        {
                            if ((fl & 0x04) != 0 && a > 12)
                            {
                                var pts = BinaryPrimitives.ReadUInt32LittleEndian(m.AsSpan(pos + 2));
                                if (ptsOnceki is { } po && pts < po && po - pts > 0x8000_0000) tur++;
                                ptsOnceki = pts;
                                var ofs = t - (pts + tur * 4294967296.0) / Saat;
                                // Son 10 sn'nin en küçüğü: tekdüze kuyruk (her öğe en çok bir kez girer/çıkar)
                                while (mono.Count > 0 && mono.Last!.Value.Ofs >= ofs) mono.RemoveLast();
                                mono.AddLast((t, ofs));
                                while (t - mono.First!.Value.T > 10) mono.RemoveFirst();
                                kaydirmaMs = (ofs - mono.First!.Value.Ofs) * 1000; kaydirmaMax = Math.Max(kaydirmaMax, kaydirmaMs);
                            }
                            var ek = (uint)(kaydirmaMs / 1000 * Saat);
                            if (ek > 0)
                            {
                                if ((fl & 0x04) != 0) BinaryPrimitives.WriteUInt32LittleEndian(m.AsSpan(pos + 2), BinaryPrimitives.ReadUInt32LittleEndian(m.AsSpan(pos + 2)) + ek);
                                if ((fl & 0x08) != 0)
                                {
                                    BinaryPrimitives.WriteUInt32LittleEndian(m.AsSpan(pos + 6), BinaryPrimitives.ReadUInt32LittleEndian(m.AsSpan(pos + 6)) + ek);
                                    if (sofAyar)
                                    {
                                        var so = BinaryPrimitives.ReadUInt16LittleEndian(m.AsSpan(pos + 10));
                                        so = (ushort)((so & 0xF800) | ((so + (int)Math.Round(kaydirmaMs)) & 0x7FF));
                                        BinaryPrimitives.WriteUInt16LittleEndian(m.AsSpan(pos + 10), so);
                                    }
                                }
                                Interlocked.Increment(ref yazilan);
                            }
                        }
                    }
                    pos += a;
                }
            }
            await yazKilit.WaitAsync();
            try { await cs.WriteAsync(m); } finally { yazKilit.Release(); }
        }
    });
    await Task.WhenAny(down, up);
    try { c.Close(); s.Close(); } catch { }
    q.CompleteAdding();
    Console.WriteLine($"{sw.Elapsed.TotalSeconds:0} sn baglanti kapandi");
}

static uint U32(byte[] b, int o) => BinaryPrimitives.ReadUInt32BigEndian(b.AsSpan(o));
static async Task<bool> Read(Stream s, Memory<byte> b)
{
    var got = 0;
    while (got < b.Length) { var n = await s.ReadAsync(b[got..]); if (n == 0) return false; got += n; }
    return true;
}
