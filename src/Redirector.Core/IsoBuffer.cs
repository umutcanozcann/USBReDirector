using System.Buffers.Binary;
using System.Diagnostics;

namespace Redirector.Tunnel;

/// <summary>
/// ISO ön-okumanın tamamlanmış istek tamponu (bir uç nokta için). İçerik: usbipd'nin RET_SUBMIT iletileri
/// (48 bayt başlık + sıkıştırılmış paket verisi + paket tanımları).
///
/// Boyut üst sınır C ile yönetilir. C <see cref="MinCapMs"/>'den (laptop: 5 sn) başlar, en fazla <see cref="LimitMaxMs"/> (laptop: 30 sn) olur.
/// - Takılma: alıcı ≥1 sn hiç veri almadıysa C, takılma × 1,5'a büyür.
/// - Bant açığı: alıcı veri almayı sürdürdüğü halde tampon 2 sn boyunca erimiyorsa bağlantı akışı taşımıyor demektir. Veri
///   atılmaz, tutulur: C tamponun 1,5 katına büyür. Hat hızlanınca birikim alıcının istekleri geldikçe hemen gönderilir.
///   Böylece kısa süreli bant düşüşleri kayıpsız, gecikmeyle atlatılır; açık sürekliyse tampon C'ye dolar ve gecikme kalıcı olur.
/// - Aşılırsa tampon C'nin %90'ına indirilir (en eski veri atılır).
/// - Küçülme: 30 sn takılma yoksa, açık bitmişse ve tampon C'nin dörtte birinin altındaysa 10 sn'de bir %20, en az MinCapMs.
///
/// Atma, UVC akışında bütün kare olarak yapılır: kesim her zaman bir kare sonundan (EOF) sonra başlar. Kare kimliği (FID) biti
/// sonraki karelerde yeniden hizalanır; alıcı atlanan kareyi görmez, sonraki kareyi yeni kare olarak alır. UVC olmayan ISO
/// akışında (ör. ses) en eski istekler atılır.
/// </summary>
public sealed class IsoBuffer
{
    const int Hdr = 48;
    const double DeficitTargetMs = 500, StallGapMs = 1000;
    double _capLogged;
    readonly LinkedList<(byte[] Msg, long Added)> _q = new();
    readonly Queue<(long Ts, int Count)> _depthSamples = new();
    readonly Queue<long> _takeSlots = new(); // alıcının veri aldığı 250 ms'lik dilimlerin başlangıcı
    readonly Action<string> _log;
    readonly string _name;
    double _urbMs = 16, _capMs;
    long _lastAdd, _lastTake, _lastStallEnd, _lastDecay, _lastSample;
    bool? _uvc; int _uvcChecked;
    bool _resync, _midFrame; int _flip, _lastFid = -1;
    bool _deficit; long _deficitClearSince;

    public IsoBuffer(Action<string> log, string name) { _log = log; _name = name; _lastDecay = _lastStallEnd = Stopwatch.GetTimestamp(); }

    public int Count => _q.Count;
    public long Produced, Served, DroppedUrbs, DroppedFrames;
    public int MaxCount;
    public double CapMs => _capMs;
    public double MaxCapMs { get; private set; }
    public double UrbMs => NominalUrbMs > 0 ? NominalUrbMs : _urbMs;
    public bool? IsUvc => _uvc;
    /// <summary>
    /// İstek başına sabit süre (ms). Sunucu tarafında yanıtlar ağdan patlamalı geldiği için varış aralığından tahmin
    /// yanılır; orada paket sayısından (128 × 125 µs = 16 ms) verilir. 0 ise varış aralığından tahmin edilir.
    /// </summary>
    public double NominalUrbMs { get; set; }
    /// <summary>
    /// Tamponun bant açığında indirileceği en düşük düzey (ms). Sunucu tarafında oynatma gecikmesine eşitlenir: düzleştirme
    /// için tutulan veri "açık" sanılıp atılmasın. Üst sınır da bunun en az 1,5 katı tutulur.
    /// </summary>
    public double FloorMs { get; set; }
    /// <summary>Üst sınırın en büyük değeri (ms). Laptop'ta 30 sn: hat yavaşken veri tutulur, hızlanınca gönderilir.</summary>
    public double LimitMaxMs { get; set; } = 30_000;
    /// <summary>Üst sınırın başlangıç ve en küçük değeri (ms). Laptop'ta 5 sn: 5 sn'ye kadarki takılmalar ilk seferden kayıpsız atlatılır.</summary>
    public double MinCapMs { get; set; } = 5000;
    double CMinMs => Math.Min(MinCapMs, LimitMaxMs);

    static double Ms(long from, long to) => (to - from) * 1000.0 / Stopwatch.Frequency;

    /// <summary>Ön-okuma durdu: yeni akış baştan başlar.</summary>
    public void Clear() { _q.Clear(); _depthSamples.Clear(); _takeSlots.Clear(); _resync = false; _midFrame = false; _flip = 0; _lastFid = -1; _lastTake = 0; _deficit = false; }

    /// <summary>Bizim ön-okuma isteğimiz tamamlandı.</summary>
    public void Add(byte[] msg, long now)
    {
        if (_lastAdd != 0)
        {
            var dt = Ms(_lastAdd, now);
            if (dt is > 0 and < 200) _urbMs = _urbMs * 0.95 + dt * 0.05; // üretim hızı (istek başına süre)
        }
        _lastAdd = now;
        if (_capMs == 0) _capMs = _capLogged = MaxCapMs = CMinMs;
        Produced++;
        if (_uvc is null) CheckUvc(msg);
        if (_uvc == true) WatchErr(msg, now);
        _q.AddLast((msg, now));
        MaxCount = Math.Max(MaxCount, _q.Count);
        if (Ms(_lastSample, now) >= 250)
        {
            _depthSamples.Enqueue((now, _q.Count)); _lastSample = now;
            while (_depthSamples.Count > 0 && Ms(_depthSamples.Peek().Ts, now) > 2200) _depthSamples.Dequeue();
        }
        // Takılma ve açık yoksa, tampon da azsa üst sınır yavaşça küçülür
        if (Ms(_lastStallEnd, now) > 30_000 && Ms(_lastDecay, now) > 10_000 && _capMs > CMinMs && !_deficit && _q.Count * UrbMs < _capMs / 4)
        {
            _capMs = Math.Max(CMinMs, _capMs * 0.8); _lastDecay = now; _capLogged = _capMs;
            _log($"{_name}: buffer limit lowered to {_capMs / 1000:0.0} s");
        }
        Enforce(now);
    }

    /// <summary>Alıcının bir isteği karşılanacak: en eski tamamlanmayı verir (UVC'de FID düzeltilmiş).</summary>
    public bool TryTake(long now, out byte[] msg)
    {
        msg = null!;
        if (_q.Count == 0) return false;
        var (m, added) = _q.First!.Value; _q.RemoveFirst();
        if (_lastTake != 0 && Ms(_lastTake, now) >= StallGapMs)
        {
            // Alıcı ≥1 sn hiç veri almadı: takılma bitti. Uzunluğu, en eski verinin beklediği süre.
            var stall = Ms(added, now);
            _lastStallEnd = now;
            var want = Math.Min(LimitMaxMs, Math.Max(_capMs, stall * 1.5));
            if (want > _capMs + 1)
            {
                _capMs = want; MaxCapMs = Math.Max(MaxCapMs, _capMs); _capLogged = _capMs;
                _log($"{_name}: stall of {stall / 1000:0.0} s, buffer limit raised to {_capMs / 1000:0.0} s");
            }
        }
        _lastTake = now;
        if (_takeSlots.Count == 0 || Ms(_takeSlots.Last(), now) >= 250) _takeSlots.Enqueue(now);
        if (_uvc == true) FixFid(m);
        Served++;
        msg = m;
        return true;
    }

    void Enforce(long now)
    {
        var urbMs = UrbMs;
        var depthMs = _q.Count * urbMs;
        var cap = Math.Max(_capMs, FloorMs * 1.5);
        if (depthMs > cap) { Trim((int)(cap * 0.9 / urbMs)); return; }
        // Oynatma (FloorMs > 0, sunucu tarafı): bant açığı orada tampon boşalmasıyla görünür ve oynatıcı gecikmeyi büyütür;
        // patlamadan sonra tamponun gecikmenin üstüne çıkması doğaldır, açık sayılıp kırpılmaz. Yalnız üst sınır uygulanır.
        if (FloorMs > 0) return;
        var deficitTarget = Math.Max(DeficitTargetMs, FloorMs);
        // Bant açığı: alıcı sürekli veri alıyor (son 2 sn'nin 250 ms'lik dilimlerinin en az 6/8'inde ve son 250 ms'de),
        // takılma son 2 sn'de bitmedi, tampon 2 sn'dir erimiyor. Takılmanın başı bu ölçüte 250 ms'de takılır.
        while (_takeSlots.Count > 0 && Ms(_takeSlots.Peek(), now) > 2000) _takeSlots.Dequeue();
        var active = _lastTake != 0 && Ms(_lastTake, now) < 250 && _takeSlots.Count >= 6;
        var notDraining = _depthSamples.Count > 0 && Ms(_depthSamples.Peek().Ts, now) >= 1900 && _q.Count >= _depthSamples.Peek().Count;
        // Alt sınır (FloorMs) varsa tampon onun %25 üstüne çıkmadıkça açık sayılmaz (düzleştirme düzeyi kendiliğinden sabit durur)
        var deficit = active && Ms(_lastStallEnd, now) > 2000 && notDraining && depthMs > (FloorMs > 0 ? deficitTarget * 1.25 : deficitTarget);
        // Durum ancak 3 sn boyunca açık kalmazsa kapanır: kendi kırpmamız tamponu hedefin altına indirince hemen kapanmasın
        if (deficit)
        {
            // Veri atılmaz: sınır tamponun 1,5 katına büyür (en çok LimitMaxMs); hat hızlanınca birikim gönderilir
            _deficitClearSince = 0;
            if (!_deficit) { _deficit = true; _log($"{_name}: link can't keep up; holding data (up to {LimitMaxMs / 1000:0} s) until it speeds up"); }
            var want = Math.Min(LimitMaxMs, Math.Max(_capMs, depthMs * 1.5));
            if (want > _capMs)
            {
                _capMs = want; MaxCapMs = Math.Max(MaxCapMs, _capMs);
                if (_capMs >= _capLogged * 1.5 || _capMs >= LimitMaxMs) { _capLogged = _capMs; _log($"{_name}: buffer limit raised to {_capMs / 1000:0.0} s"); }
            }
        }
        else if (_deficit)
        {
            if (_deficitClearSince == 0) _deficitClearSince = now;
            else if (Ms(_deficitClearSince, now) > 3000) { _deficit = false; _deficitClearSince = 0; _log($"{_name}: link keeping up again"); }
        }
    }

    /// <summary>Tamponu hedef istek sayısına indirir; UVC'de kare sınırından keser.</summary>
    void Trim(int target)
    {
        target = Math.Max(1, target);
        while (_q.Count > target)
        {
            if (_uvc != true || !CutFrame())
            {
                _q.RemoveFirst(); DroppedUrbs++; _resync = true;
            }
        }
    }

    /// <summary>
    /// Bir kare atar. Alıcı şu an bir karenin ortasındaysa o kare bölünmez: ilk EOF'tan sonraki kare atılır. Değilse baştan ilk
    /// EOF'a kadar her şey atılır. Arada kalan istekler tamamen çıkarılır, sınırdaki isteklerde yalnız ilgili paketler boşaltılır.
    /// Gereken EOF tamponda yoksa false.
    /// </summary>
    bool CutFrame()
    {
        var eofs = new List<(LinkedListNode<(byte[] Msg, long Added)> Node, int Pkt)>();
        for (var n = _q.First; n is not null && eofs.Count < 2; n = n.Next)
            foreach (var e in EofPackets(n.Value.Msg)) { eofs.Add((n, e)); if (eofs.Count == 2) break; }
        (LinkedListNode<(byte[] Msg, long Added)> Node, int Pkt) from, to;
        if (_midFrame)
        {
            if (eofs.Count < 2) return false;
            from = (eofs[0].Node, eofs[0].Pkt + 1); to = eofs[1];
        }
        else
        {
            if (eofs.Count < 1) return false;
            from = (_q.First!, 0); to = eofs[0];
        }
        if (from.Node == to.Node)
            from.Node.Value = (BlankRange(from.Node.Value.Msg, from.Pkt, to.Pkt), from.Node.Value.Added);
        else
        {
            var npkFrom = (int)BinaryPrimitives.ReadUInt32BigEndian(from.Node.Value.Msg.AsSpan(32));
            from.Node.Value = (BlankRange(from.Node.Value.Msg, from.Pkt, npkFrom - 1), from.Node.Value.Added);
            for (var n = from.Node.Next; n is not null && n != to.Node;) { var nx = n.Next; _q.Remove(n); DroppedUrbs++; n = nx; }
            to.Node.Value = (BlankRange(to.Node.Value.Msg, 0, to.Pkt), to.Node.Value.Added);
        }
        // Tamamen boşalan baştaki istek gerekmez
        while (_q.Count > 1 && AllEmpty(_q.First!.Value.Msg)) { _q.RemoveFirst(); DroppedUrbs++; }
        DroppedFrames++; _resync = true;
        return true;
    }

    // --- UVC paket işlemleri -------------------------------------------------------------------------------------

    static (int Alen, int Npk, int DescOff) Shape(byte[] m)
    {
        var alen = (int)BinaryPrimitives.ReadUInt32BigEndian(m.AsSpan(24));
        var npk = (int)BinaryPrimitives.ReadUInt32BigEndian(m.AsSpan(32));
        return (alen, npk, Hdr + alen);
    }

    static int Actual(byte[] m, int descOff, int i) => (int)BinaryPrimitives.ReadUInt32BigEndian(m.AsSpan(descOff + i * 16 + 8));

    /// <summary>EOF bayraklı paketlerin indisleri.</summary>
    static List<int> EofPackets(byte[] m)
    {
        var (_, npk, d) = Shape(m); var pos = Hdr; var r = new List<int>();
        for (var i = 0; i < npk; i++)
        {
            var a = Actual(m, d, i);
            if (a >= 2 && m[pos] >= 2 && m[pos] <= a && (m[pos + 1] & 0x02) != 0) r.Add(i);
            pos += a;
        }
        return r;
    }

    static bool AllEmpty(byte[] m)
    {
        var (_, npk, d) = Shape(m);
        for (var i = 0; i < npk; i++) if (Actual(m, d, i) > 0) return false;
        return true;
    }

    /// <summary>first..last paketlerini boşaltılmış (actual_length 0) yeni bir ileti döndürür.</summary>
    static byte[] BlankRange(byte[] m, int first, int last)
    {
        var (alen, npk, d) = Shape(m);
        if (first > last) return m;
        int skip = 0, cut = 0;
        for (var i = 0; i < first; i++) skip += Actual(m, d, i);
        for (var i = first; i <= last; i++) cut += Actual(m, d, i);
        var r = new byte[m.Length - cut];
        Buffer.BlockCopy(m, 0, r, 0, Hdr + skip);
        Buffer.BlockCopy(m, Hdr + skip + cut, r, Hdr + skip, alen - skip - cut);
        Buffer.BlockCopy(m, d, r, Hdr + alen - cut, npk * 16);
        BinaryPrimitives.WriteUInt32BigEndian(r.AsSpan(24), (uint)(alen - cut));
        var nd = Hdr + alen - cut;
        for (var i = first; i <= last; i++) BinaryPrimitives.WriteUInt32BigEndian(r.AsSpan(nd + i * 16 + 8), 0);
        return r;
    }

    /// <summary>
    /// Tanı: kamera paket başlığında UVC hata bitini (0x40) basmaya başladığında ve bıraktığında günlüğe yazar. Kamera tamponu
    /// taşarsa bu bit çıkar; bu kamerada akış yeniden başlatılana kadar sürer (tests/saha/SAHA-TEST.md).
    /// </summary>
    void WatchErr(byte[] m, long now)
    {
        var (_, npk, d) = Shape(m); var pos = Hdr; int err = 0, total = 0, kotu = 0, bos = 0;
        for (var i = 0; i < npk; i++)
        {
            var a = Actual(m, d, i);
            if (BinaryPrimitives.ReadInt32BigEndian(m.AsSpan(d + i * 16 + 12)) != 0) kotu++;
            if (a == 0) bos++;
            if (a >= 2 && m[pos] >= 2 && m[pos] <= a) { total++; if ((m[pos + 1] & 0x40) != 0) err++; }
            pos += a;
        }
        // Son 8 yanıtın özeti: zaman, istek durumu, durumu 0 olmayan paket, boş paket
        _son.Enqueue($"{Ms(_errT0 == 0 ? (_errT0 = now) : _errT0, now):0}ms st={BinaryPrimitives.ReadInt32BigEndian(m.AsSpan(20))} kötü={kotu} boş={bos} err={err}");
        while (_son.Count > 8) _son.Dequeue();
        if (total == 0) return;
        var hata = err * 2 > total;
        if (hata && !_errState)
        {
            _errState = true; ErrEvents++;
            _log($"{_name}: camera reports stream error (UVC ERR) — buffer {_q.Count * UrbMs / 1000:0.0} s, last take {(_lastTake == 0 ? -1 : Ms(_lastTake, now)):0} ms ago; last replies: {string.Join(" | ", _son)}");
        }
        else if (!hata && _errState) { _errState = false; _log($"{_name}: camera stream error cleared"); }
    }
    bool _errState;
    public long ErrEvents;
    readonly Queue<string> _son = new(); long _errT0;

    void CheckUvc(byte[] m)
    {
        var (_, npk, d) = Shape(m); var pos = Hdr;
        for (var i = 0; i < npk && _uvc is null; i++)
        {
            var a = Actual(m, d, i);
            if (a > 0)
            {
                // UVC yük başlığı: uzunluk 2..a; bmHeaderInfo'da EOH (0x80) biti ya da uzunluk PTS/SCR bayraklarıyla tutarlı
                // (2 + 4 + 6). Logitech C920 (046d:08e5) EOH koymuyor: 0C 0C ... FF D8 (12 bayt başlık, ardından JPEG).
                var lenOk = a >= 2 && m[pos] == 2 + ((m[pos + 1] & 0x04) != 0 ? 4 : 0) + ((m[pos + 1] & 0x08) != 0 ? 6 : 0);
                if (a < 2 || m[pos] < 2 || m[pos] > a || ((m[pos + 1] & 0x80) == 0 && !lenOk))
                {
                    _uvc = false;
                    // Tanı: reddedilen paketin yeri, uzunluğu ve ilk baytları (neden tanınmadığı görülsün)
                    _log($"{_name}: not a UVC video stream; whole-frame dropping off (after {_uvcChecked} good packets, packet {i}/{npk}, " +
                         $"length {a}, bytes {Convert.ToHexString(m, pos, Math.Min(a, 16))})");
                }
                else if (++_uvcChecked >= 32) _uvc = true;
            }
            pos += a;
        }
    }

    /// <summary>
    /// Atılan karelerden sonra FID bitini yeniden hizalar: atlamadan sonraki ilk veri paketi, son iletilen kareden farklı FID
    /// taşır. Kamera kare sonundan sonra eski FID'le yalnız başlıklı dolgu paketleri gönderir; karar ilk veri paketinde verilir,
    /// ondan önceki dolgular önceki karenin FID'ini alır.
    /// </summary>
    void FixFid(byte[] m)
    {
        var (_, npk, d) = Shape(m); var pos = Hdr;
        for (var i = 0; i < npk; i++)
        {
            var a = Actual(m, d, i);
            if (a >= 2 && m[pos] >= 2 && m[pos] <= a)
            {
                int hl = m[pos], fid = m[pos + 1] & 1;
                var data = a > hl; var eof = (m[pos + 1] & 0x02) != 0;
                int o;
                if (_resync && _midFrame)
                {
                    // Alıcının o an aldığı kare kesilmedi (ondan sonraki atıldı): o kare EOF'una kadar olduğu gibi sürer
                    o = fid ^ _flip;
                    if (data || eof) _midFrame = !eof;
                }
                else if (_resync && !data && !eof) o = _lastFid >= 0 ? _lastFid : fid; // kare arası dolgu
                else
                {
                    if (_resync) { if ((fid ^ _flip) == _lastFid) _flip ^= 1; _resync = false; }
                    o = fid ^ _flip;
                    if (data || eof) _midFrame = !eof;
                }
                if (o != fid) m[pos + 1] ^= 1;
                _lastFid = o;
            }
            pos += a;
        }
    }
}
