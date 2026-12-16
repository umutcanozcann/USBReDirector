using System.Buffers.Binary;
using System.Diagnostics;
using System.Threading.Channels;

namespace Redirector.Tunnel;

/// <summary>
/// İstemci tarafında (USB'nin takılı olduğu bilgisayar) USB/IP veri oturumunu ileti ileti aktarır ve isochronous IN
/// uç noktaları için ön-okuma yapar.
///
/// Sorun: alıcının (usbip-win2 + usbvideo) kuyruğu yalnız ~256 ms'lik ISO isteği açık tutar. Ağ bundan uzun takılırsa
/// burada kameraya istek kalmaz, kameranın tamponu taşar; bazı kameralar (ör. Chicony 04f2:b711) bundan sonra akış
/// yeniden başlatılana kadar her pakete UVC hata bitini basar ve görüntü donar (tests/saha/SAHA-TEST.md, "kök neden").
///
/// Çözüm: alıcının ISO IN istekleri usbipd'ye iletilmez. Bunun yerine aynı biçimde kendi isteklerimizden sabit derinlikte
/// bir kuyruk açık tutulur; her tamamlanmada hemen yenisi gönderilir. Kamera böylece ağdan bağımsız olarak hep servis edilir.
/// Tamamlanan veri tamponda (<see cref="IsoBuffer"/>: takılmaya göre 1–4 sn, bant açığında bütün kare atarak) bekler ve alıcının
/// istekleri geldikçe sıra numarası değiştirilerek yanıtlanır. SET_INTERFACE / CLEAR_FEATURE görülünce ön-okuma durur; alıcının
/// bekleyen istekleri olduğu gibi usbipd'ye iletilir.
/// </summary>
/// <remarks>
/// <b>Oynatma (pace = true), sunucu tarafı:</b> aynı sınıf sunucuda usbip-win2 (alıcı) ile tünel ("aygıt" = laptop) arasında
/// çalışır. Ağa kendi isteklerinden <c>depth</c> tanesini açık tutar; ağdan patlamalı gelen kamera verisi tamponda bekler ve
/// usbip-win2'ye <b>düzgün aralıkla</b> (istek süresi kadar, 128 paket = 16 ms) verilir. Windows, toplu gelen karelerin çoğunu
/// atıyor; düzgün aralıkla ve gecikmeli gelenleri atmıyor (tests/saha/SAHA-TEST.md, "5G'de az kare gösterilmesi").
/// Oynatma hızı, ağdan gelen verinin son 4 sn'lik ortalama hızına uyar (bant açığında laptop bütün kare attığı için üretimden
/// düşük olabilir) ve tampon düzeyini oynatma gecikmesinde tutacak biçimde ±%50 ayarlanır. Gecikme 300 ms'den başlar; tampon
/// 10 sn içinde iki kez boşalırsa büyür (en çok 2 sn), 30 sn boşalmaz ve gereğinden doluysa küçülür (en az 200 ms).
/// Yalnız UVC akışına uygulanır.
/// </remarks>
public sealed class IsoPrefetchRelay(Stream server, Stream usbipd, int depth, Action<int> countFromServer, Action<int> countToServer, Action<string> log,
    bool pace = false)
{
    const int Hdr = 48;
    const double PlayStartMs = 300, PlayMinMs = 200, PlayMaxMs = 2000;
    readonly string _name = pace ? "ISO playout" : "ISO prefetch";
    long _upLast, _upMaxGap, _upMaxWait; // tanı (Stopwatch tıkı)

    /// <summary>İçe aktarılan cihazın port numarası (OP_REQ_IMPORT'tan, ör. "2-5").</summary>
    public string? BusId { get; private set; }

    /// <summary>
    /// Arayüz için tampon durumu: etkin ISO uçlarından tamponu en derin olanın tampondaki süresi ve üst sınırın en büyük değeri
    /// (ms); UVC görüntü ucu varsa o seçilir. UVC olarak tanınmayan akış (ör. başlığı farklı kamera) da gösterilir: veri orada
    /// da tutulur. Etkin uç yoksa null. Başka iş parçacığından okunur; yaklaşık değerdir.
    /// </summary>
    public (double DepthMs, double LimitMs)? BufferStatus
    {
        get
        {
            try
            {
                Pipe? best = null;
                foreach (var p in _pipes.Values.ToArray())
                {
                    if (!p.Active) continue;
                    bool pu = p.Buf.IsUvc == true, bu = best?.Buf.IsUvc == true;
                    if (best is null || (pu != bu ? pu : p.Buf.Count * p.Buf.UrbMs > best.Buf.Count * best.Buf.UrbMs)) best = p;
                }
                if (best is not null) return (best.Buf.Count * best.Buf.UrbMs, best.Buf.LimitMaxMs);
            }
            catch (InvalidOperationException) { }
            return null;
        }
    }
    const uint CmdSubmit = 1, CmdUnlink = 2, RetSubmit = 3, RetUnlink = 4;
    const int ECONNRESET = -104, EXDEV = -18;
    static readonly TimeSpan IdleStop = TimeSpan.FromSeconds(60);
    readonly SemaphoreSlim _lock = new(1, 1);
    readonly Channel<byte[]> _toServer = Channel.CreateUnbounded<byte[]>(new UnboundedChannelOptions { SingleReader = true });
    readonly Dictionary<uint, Pipe> _pipes = [];                          // uç nokta → durum
    readonly Dictionary<uint, (bool In, bool Iso)> _forwarded = [];       // olduğu gibi iletilen isteklerin yanıt biçimi
    readonly Dictionary<uint, (Pipe Pipe, int Gen)> _ours = [];           // bizim ön-okuma isteklerimiz
    readonly Dictionary<uint, uint> _ourUnlinks = [];                     // bizim UNLINK sıra no → hedef
    // Kendi sıra numaralarımız: alıcınınkiler küçük. Laptop (ön-okuma) ve sunucu (oynatma) ayrı aralık kullanır; laptop sunucunun
    // isteklerini de görür, kendi aralığı dışındakileri yabancı saymamalı.
    readonly uint _seqBase = pace ? 0x6000_0000u : 0x7000_0000u;
    uint _nextSeq = pace ? 0x6000_0000u : 0x7000_0000u;
    bool Own(uint seq) => seq >= _seqBase && seq < _seqBase + 0x1000_0000u;

    sealed class Pipe(uint ep, Action<string> log, string name)
    {
        public readonly uint Ep = ep;
        public readonly IsoBuffer Buf = new(log, $"{name} ep {ep}");
        // Oynatma (yalnız pace)
        public bool Playing;
        public double DMs = PlayStartMs, MaxDMs = PlayStartMs, NextDue, LastUnderrun, LastDDecay, MinDepthMs = double.MaxValue, PlayStart;
        public readonly Queue<double> Arrivals = new(); // ağdan gelen tamamlanmaların zamanı (ms)
        public long Underruns;
        // Laptop: birikim gönderme hızı sınırı (jeton kovası)
        public double Tokens = CatchUpBurst; public long TokenTs;
        public byte[]? Template;
        public bool Active, Disabled;
        public int Gen, ErrorRun;
        public readonly HashSet<uint> Outstanding = [];
        public readonly LinkedList<(uint Seq, byte[] Msg)> Pending = new();
        public long LastReceiverSubmit;
    }

    public async Task RunAsync(CancellationToken ct)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        try
        {
            var first = new byte[8];
            if (!await ReadExactAsync(server, first, cts.Token)) return;
            countFromServer(8);
            if (BinaryPrimitives.ReadUInt16BigEndian(first) != 0x0111 || BinaryPrimitives.ReadUInt16BigEndian(first.AsSpan(2)) != 0x8003)
            {
                // İçe aktarma değil (ör. cihaz listesi): ham aktar
                await usbipd.WriteAsync(first, cts.Token);
                await RawAsync(cts);
                return;
            }
            var req = new byte[40]; first.CopyTo(req, 0);
            if (!await ReadExactAsync(server, req.AsMemory(8), cts.Token)) return;
            BusId = System.Text.Encoding.ASCII.GetString(req, 8, 32).TrimEnd('\0');
            countFromServer(32);
            await usbipd.WriteAsync(req, cts.Token);
            var rep = new byte[8];
            if (!await ReadExactAsync(usbipd, rep, cts.Token)) return;
            var ok = BinaryPrimitives.ReadUInt32BigEndian(rep.AsSpan(4)) == 0;
            var repAll = new byte[ok ? 320 : 8]; rep.CopyTo(repAll, 0);
            if (ok && !await ReadExactAsync(usbipd, repAll.AsMemory(8), cts.Token)) return;
            await server.WriteAsync(repAll, cts.Token); countToServer(repAll.Length);
            if (!ok) return;

            var tasks = new List<Task> { DownAsync(cts.Token), UpAsync(cts.Token), WriterAsync(cts.Token), IdleAsync(cts.Token) };
            if (pace) { Relay.HighResolutionTimer(); tasks.Add(PacerAsync(cts.Token)); }
            var done = await Task.WhenAny(tasks);
            cts.Cancel();
            try { await Task.WhenAll(tasks); } catch { /* kapanış */ }
            if (done.IsFaulted && done.Exception?.GetBaseException() is { } e and not OperationCanceledException and not IOException and not ObjectDisposedException)
                log($"{_name}: session error: {e.Message}");
        }
        finally
        {
            cts.Cancel();
            server.Dispose(); usbipd.Dispose();
            foreach (var p in _pipes.Values.Where(p => p.Buf.Produced > 0))
                log($"{_name} ep {p.Ep}: {p.Buf.Produced} completions, {p.Buf.Served} served, {p.Buf.DroppedFrames} frames / {p.Buf.DroppedUrbs} requests dropped, " +
                    $"buffer max {p.Buf.MaxCount} ({p.Buf.MaxCount * p.Buf.UrbMs / 1000:0.0} s), limit max {p.Buf.MaxCapMs / 1000:0.0} s, UVC {p.Buf.IsUvc}" +
                    (pace ? $", playout delay max {p.MaxDMs:0} ms, ran empty {p.Underruns}x" : ""));
        }
    }

    /// <summary>Alıcı (sunucu yönü) → usbipd: CMD_SUBMIT / CMD_UNLINK.</summary>
    async Task DownAsync(CancellationToken ct)
    {
        var h = new byte[Hdr];
        while (await ReadExactAsync(server, h, ct))
        {
            var cmd = U32(h, 0); var seq = U32(h, 4);
            if (cmd == CmdSubmit)
            {
                var dir = U32(h, 12); var ep = U32(h, 16); var blen = (int)U32(h, 24); var npk = U32(h, 32);
                var iso = npk != 0 && npk != 0xFFFF_FFFF;
                var msg = new byte[Hdr + (dir == 0 ? blen : 0) + (iso ? (int)npk * 16 : 0)];
                h.CopyTo(msg, 0);
                if (msg.Length > Hdr && !await ReadExactAsync(server, msg.AsMemory(Hdr), ct)) return;
                countFromServer(msg.Length);
                await _lock.WaitAsync(ct);
                try
                {
                    if (iso && dir == 1 && depth > 0) { await OnReceiverIsoAsync(ep, seq, msg, ct); continue; }
                    if (ep == 0 && StopsStream(msg)) await StopAllAsync(ct);
                    _forwarded[seq] = (dir == 1, iso);
                    await usbipd.WriteAsync(msg, ct);
                }
                finally { _lock.Release(); }
            }
            else if (cmd == CmdUnlink)
            {
                countFromServer(Hdr);
                var target = U32(h, 20);
                await _lock.WaitAsync(ct);
                try
                {
                    var node = _pipes.Values.SelectMany(p => EnumerateNodes(p.Pending)).FirstOrDefault(n => n.Value.Seq == target);
                    if (node is not null)
                    {
                        // Henüz yanıtlanmamış (bizde bekleyen) istek: yerinde iptal et, usbipd'ye hiç gitmedi
                        node.List!.Remove(node);
                        var r = new byte[Hdr];
                        BinaryPrimitives.WriteUInt32BigEndian(r, RetUnlink);
                        BinaryPrimitives.WriteUInt32BigEndian(r.AsSpan(4), seq);
                        BinaryPrimitives.WriteInt32BigEndian(r.AsSpan(20), ECONNRESET);
                        _toServer.Writer.TryWrite(r);
                    }
                    else await usbipd.WriteAsync(h.ToArray(), ct);
                }
                finally { _lock.Release(); }
            }
            else throw new InvalidDataException($"Unknown USB/IP command {cmd}");
        }
    }

    /// <summary>usbipd → alıcı: RET_SUBMIT / RET_UNLINK.</summary>
    async Task UpAsync(CancellationToken ct)
    {
        var h = new byte[Hdr];
        while (await ReadExactAsync(usbipd, h, ct))
        {
            var cmd = U32(h, 0); var seq = U32(h, 4);
            // Tanı: usbipd'den ardışık iki yanıt arası ve kilit bekleme (en büyükleri IdleAsync günlüğe yazar)
            var t = Stopwatch.GetTimestamp();
            if (_upLast != 0) _upMaxGap = Math.Max(_upMaxGap, t - _upLast);
            _upLast = t;
            if (cmd == RetSubmit)
            {
                var alen = (int)U32(h, 24); var npk = U32(h, 32);
                var iso = npk != 0 && npk != 0xFFFF_FFFF;
                bool dirIn; (Pipe Pipe, int Gen) own = default; var isOurs = false;
                await _lock.WaitAsync(ct);
                _upMaxWait = Math.Max(_upMaxWait, Stopwatch.GetTimestamp() - t);
                try
                {
                    if (_ours.Remove(seq, out own)) { isOurs = true; dirIn = true; }
                    else if (_forwarded.Remove(seq, out var f)) dirIn = f.In;
                    else dirIn = alen > 0; // bilinmeyen: veri varsa IN say
                }
                finally { _lock.Release(); }
                var msg = new byte[Hdr + (dirIn ? alen : 0) + (iso ? (int)npk * 16 : 0)];
                h.CopyTo(msg, 0);
                if (msg.Length > Hdr && !await ReadExactAsync(usbipd, msg.AsMemory(Hdr), ct)) return;
                if (!isOurs)
                {
                    // Kaydı silinmiş kendi isteğimizin geç yanıtı (UNLINK yarışı): alıcı bu sıra numarasını hiç vermedi, iletme
                    if (Own(seq)) continue;
                    _toServer.Writer.TryWrite(msg); continue;
                }

                await _lock.WaitAsync(ct);
                try
                {
                    var p = own.Pipe;
                    p.Outstanding.Remove(seq);
                    if (!p.Active || own.Gen != p.Gen) continue; // durdurulmuş ön-okumanın artığı
                    var status = BinaryPrimitives.ReadInt32BigEndian(msg.AsSpan(20));
                    p.ErrorRun = status != 0 && status != EXDEV ? p.ErrorRun + 1 : 0;
                    { var ts = Stopwatch.GetTimestamp(); p.Buf.Add(msg, ts); if (pace) p.Arrivals.Enqueue(ts * 1000.0 / Stopwatch.Frequency); }
                    Deliver(p);
                    if (p.ErrorRun >= 8)
                    {
                        log($"{_name} ep {p.Ep}: {p.ErrorRun} failed completions in a row (status {status}); passing requests through");
                        await StopPipeAsync(p, ct);
                        p.Disabled = true;
                    }
                    else await TopUpAsync(p, ct);
                }
                finally { _lock.Release(); }
            }
            else if (cmd == RetUnlink)
            {
                if (Own(seq) && !_ourUnlinks.ContainsKey(seq)) continue;
                await _lock.WaitAsync(ct);
                try
                {
                    if (_ourUnlinks.Remove(seq, out var target))
                    {
                        // İptal başarılıysa hedefin RET_SUBMIT'i gelmez
                        if (BinaryPrimitives.ReadInt32BigEndian(h.AsSpan(20)) == ECONNRESET) _ours.Remove(target);
                        continue;
                    }
                }
                finally { _lock.Release(); }
                _toServer.Writer.TryWrite(h.ToArray());
            }
            else throw new InvalidDataException($"Unknown USB/IP reply {cmd}");
        }
    }

    /// <summary>Alıcıya giden her şey tek kuyruktan yazılır; ağ yavaşlasa da yerel ön-okuma döngüsü beklemez.</summary>
    async Task WriterAsync(CancellationToken ct)
    {
        await foreach (var m in _toServer.Reader.ReadAllAsync(ct))
        {
            await server.WriteAsync(m, ct);
            countToServer(m.Length);
        }
    }

    /// <summary>
    /// Alıcı 60 sn boyunca hiç ISO isteği göndermediyse (akışı SET_INTERFACE'siz bıraktıysa) ön-okumayı durdur.
    /// 5G'de iki istek arasında 7,5 sn'lik boşluk ölçüldü; kısa bir süre, ön-okumayı tam gerektiği anda kapatırdı.
    /// </summary>
    async Task IdleAsync(CancellationToken ct)
    {
        while (true)
        {
            await Task.Delay(500, ct);
            await _lock.WaitAsync(ct);
            try
            {
                double gapMs = _upMaxGap * 1000.0 / Stopwatch.Frequency, waitMs = _upMaxWait * 1000.0 / Stopwatch.Frequency;
                if (_pipes.Values.Any(p => p.Active) && (gapMs > 150 || waitMs > 50))
                    log($"{_name}: usbipd reply gap up to {gapMs:0} ms, lock wait up to {waitMs:0} ms (last 0.5 s)");
                _upMaxGap = _upMaxWait = 0;
                foreach (var p in _pipes.Values)
                    if (p.Active && p.Pending.Count == 0 && Stopwatch.GetElapsedTime(p.LastReceiverSubmit) > IdleStop)
                    {
                        log($"{_name} ep {p.Ep}: no requests from the server for {IdleStop.TotalSeconds:0} s; stopped");
                        await StopPipeAsync(p, ct);
                    }
            }
            finally { _lock.Release(); }
        }
    }

    /// <summary>
    /// Oynatıcı (pace): UVC akışında tamponu oynatma gecikmesi kadar doldurur, sonra alıcının isteklerini istek süresi aralığıyla
    /// yanıtlar. Tampon boşalırsa yeniden doldurur ve gecikmeyi büyütür; tampon gecikmenin iki katını aşarsa %10 hızlı oynatır.
    /// </summary>
    async Task PacerAsync(CancellationToken ct)
    {
        double f = Stopwatch.Frequency;
        while (true)
        {
            await Task.Delay(2, ct);
            await _lock.WaitAsync(ct);
            try
            {
                var now = Stopwatch.GetTimestamp(); var nowMs = now * 1000.0 / f;
                foreach (var p in _pipes.Values)
                {
                    if (!p.Active || p.Buf.IsUvc != true) continue;
                    var urbMs = p.Buf.UrbMs; var depthMs = p.Buf.Count * urbMs;
                    p.Buf.FloorMs = p.DMs;
                    // Gelen verinin ortalama aralığı (son 4 sn). Bant açığında laptop bütün kare attığı için üretimden seyrek olabilir;
                    // oynatma bu hıza uyar, yoksa tampon sürekli boşalır.
                    while (p.Arrivals.Count > 0 && nowMs - p.Arrivals.Peek() > 4000) p.Arrivals.Dequeue();
                    var span = Math.Min(4000, nowMs - p.PlayStart);
                    var inMs = p.Arrivals.Count >= 8 && span > 500 ? span / p.Arrivals.Count : urbMs;
                    inMs = Math.Clamp(inMs, urbMs, urbMs * 6);
                    if (!p.Playing)
                    {
                        if (depthMs < p.DMs * (p.Underruns > 0 ? 0.5 : 1)) continue; // boşalmadan sonra yarı dolunca sürdür
                        p.Playing = true; p.NextDue = nowMs;
                    }
                    if (nowMs - p.NextDue > 100) p.NextDue = nowMs - urbMs; // alıcı istek vermediyse borç biriktirme
                    // Tampon düzeyini hedefte tut: üstündeyse hızlan, altındaysa yavaşla
                    var step = Math.Max(urbMs * 0.6, inMs * Math.Clamp(1 - 0.5 * (depthMs - p.DMs) / p.DMs, 0.6, 1.5));
                    for (var n = 0; nowMs >= p.NextDue && p.Pending.Count > 0 && n < 4; n++)
                    {
                        if (!p.Buf.TryTake(now, out var r))
                        {
                            // Tampon boşaldı: yarı dolana kadar bekle. 10 sn içinde ikinci kez boşalırsa gecikmeyi büyüt.
                            p.Playing = false; p.Underruns++;
                            if (nowMs - p.LastUnderrun < 10_000 && p.DMs < PlayMaxMs)
                            {
                                p.DMs = Math.Min(PlayMaxMs, p.DMs * 1.25);
                                p.MaxDMs = Math.Max(p.MaxDMs, p.DMs);
                                log($"{_name} ep {p.Ep}: buffer ran empty again, playout delay raised to {p.DMs:0} ms");
                            }
                            p.LastUnderrun = nowMs;
                            break;
                        }
                        var seq = p.Pending.First!.Value.Seq; p.Pending.RemoveFirst();
                        BinaryPrimitives.WriteUInt32BigEndian(r.AsSpan(4), seq);
                        _toServer.Writer.TryWrite(r);
                        p.NextDue += step;
                    }
                    // Gecikme yalnız gereğinden büyükse küçülür: 30 sn boşalma yok ve tampon bu sürede gecikmenin %30'unun altına inmedi
                    if (p.Playing) p.MinDepthMs = Math.Min(p.MinDepthMs, p.Buf.Count * urbMs);
                    if (nowMs - p.LastUnderrun > 30_000 && nowMs - p.LastDDecay > 30_000 && p.DMs > PlayMinMs)
                    {
                        if (p.MinDepthMs > p.DMs * 0.3)
                        {
                            p.DMs = Math.Max(PlayMinMs, p.DMs * 0.85);
                            log($"{_name} ep {p.Ep}: playout delay lowered to {p.DMs:0} ms");
                        }
                        p.LastDDecay = nowMs; p.MinDepthMs = double.MaxValue;
                    }
                }
            }
            finally { _lock.Release(); }
        }
    }

    async Task OnReceiverIsoAsync(uint ep, uint seq, byte[] msg, CancellationToken ct)
    {
        if (!_pipes.TryGetValue(ep, out var p)) _pipes[ep] = p = new Pipe(ep, log, _name);
        p.LastReceiverSubmit = Stopwatch.GetTimestamp();
        if (p.Disabled)
        {
            _forwarded[seq] = (true, true);
            await usbipd.WriteAsync(msg, ct);
            return;
        }
        if (!p.Active || !SameShape(p.Template!, msg))
        {
            if (p.Active) await StopPipeAsync(p, ct);
            p.Template = msg; p.Active = true; p.ErrorRun = 0; p.Gen++;
            // Yüksek hızlı ISO: paket başına bir mikroçerçeve (125 µs). Sunucuda varış aralığı patlamalı olduğu için sabit verilir.
            // Sunucuda tampon yalnız düzleştirme içindir (en çok 4 sn); asıl birikim laptop'ta, hattın önünde tutulur.
            if (pace) { p.Buf.NominalUrbMs = U32(msg, 32) / 8.0; p.Buf.LimitMaxMs = 4000; p.Buf.MinCapMs = 1000; }
            p.Playing = false;
            p.LastUnderrun = p.LastDDecay = p.PlayStart = Stopwatch.GetTimestamp() * 1000.0 / Stopwatch.Frequency; p.MinDepthMs = double.MaxValue;
            p.Arrivals.Clear(); p.Underruns = 0;
            log($"{_name} ep {ep}: started ({U32(msg, 32)} packets per request, {depth} requests ahead" + (pace ? $", playout delay {p.DMs:0} ms)" : ")"));
        }
        p.Pending.AddLast((seq, msg));
        Deliver(p);
        await TopUpAsync(p, ct);
    }

    /// <summary>
    /// Laptop (ön-okuma): birikim gerçek zamanın en çok <see cref="CatchUpRate"/> katı hızla gönderilir. Birikim bir anda
    /// boşaltılınca bu kamera (Chicony 04f2:b711) hataya girip takılıyordu; ölçülü boşaltmada girmedi
    /// (tests/saha/SAHA-TEST.md, "30 sn tampon"). Normal akışta (birikim yokken) sınır hissedilmez.
    /// </summary>
    const double CatchUpRate = 2.0, CatchUpBurst = 16;

    void Deliver(Pipe p)
    {
        if (pace && p.Buf.IsUvc == true) return; // oynatıcı düzgün aralıkla verir
        var now = Stopwatch.GetTimestamp();
        if (!pace)
        {
            // Jeton kovası: istek süresinin yarısında bir jeton (2 kat hız), en çok 16 birikir
            var ms = p.TokenTs == 0 ? 0 : (now - p.TokenTs) * 1000.0 / Stopwatch.Frequency;
            p.TokenTs = now;
            p.Tokens = Math.Min(CatchUpBurst, p.Tokens + ms * CatchUpRate / p.Buf.UrbMs);
        }
        while (p.Pending.Count > 0 && (pace || p.Tokens >= 1) && p.Buf.TryTake(now, out var r))
        {
            var seq = p.Pending.First!.Value.Seq; p.Pending.RemoveFirst();
            BinaryPrimitives.WriteUInt32BigEndian(r.AsSpan(4), seq);
            _toServer.Writer.TryWrite(r);
            if (!pace) p.Tokens -= 1;
        }
    }

    async Task TopUpAsync(Pipe p, CancellationToken ct)
    {
        while (p.Active && p.Outstanding.Count < depth)
        {
            var seq = _nextSeq++;
            var m = (byte[])p.Template!.Clone();
            BinaryPrimitives.WriteUInt32BigEndian(m.AsSpan(4), seq);
            BinaryPrimitives.WriteUInt32BigEndian(m.AsSpan(28), 0); // start_frame: ASAP
            p.Outstanding.Add(seq);
            _ours[seq] = (p, p.Gen);
            await usbipd.WriteAsync(m, ct);
        }
    }

    async Task StopPipeAsync(Pipe p, CancellationToken ct)
    {
        p.Active = false;
        foreach (var target in p.Outstanding)
        {
            var u = new byte[Hdr];
            var useq = _nextSeq++;
            BinaryPrimitives.WriteUInt32BigEndian(u, CmdUnlink);
            BinaryPrimitives.WriteUInt32BigEndian(u.AsSpan(4), useq);
            Buffer.BlockCopy(p.Template!, 8, u, 8, 12); // devid, direction, ep
            BinaryPrimitives.WriteUInt32BigEndian(u.AsSpan(20), target);
            _ourUnlinks[useq] = target;
            await usbipd.WriteAsync(u, ct);
        }
        p.Outstanding.Clear();
        p.Buf.Clear(); p.Playing = false;
        // Alıcının bekleyen istekleri olduğu gibi usbipd'ye gider (iptal ederse UNLINK'i de oraya gider)
        foreach (var (seq, msg) in p.Pending) { _forwarded[seq] = (true, true); await usbipd.WriteAsync(msg, ct); }
        p.Pending.Clear();
    }

    async Task StopAllAsync(CancellationToken ct)
    {
        foreach (var p in _pipes.Values)
        {
            if (p.Active) await StopPipeAsync(p, ct);
            p.Disabled = false;
        }
    }

    /// <summary>Akışı başlatan/durduran denetim istekleri: SET_INTERFACE (arayüze) ve CLEAR_FEATURE (uç noktaya).</summary>
    static bool StopsStream(byte[] m) => (m[40] == 0x01 && m[41] == 0x0B) || (m[40] == 0x02 && m[41] == 0x01);

    static bool SameShape(byte[] a, byte[] b)
    {
        if (a.Length != b.Length) return false;
        // flags, buffer uzunluğu, paket sayısı, aralık ve paket tanımları aynı olmalı; start_frame (28..31) önemsiz
        return a.AsSpan(8, 20).SequenceEqual(b.AsSpan(8, 20)) && a.AsSpan(32).SequenceEqual(b.AsSpan(32));
    }

    static IEnumerable<LinkedListNode<(uint Seq, byte[] Msg)>> EnumerateNodes(LinkedList<(uint Seq, byte[] Msg)> l)
    {
        for (var n = l.First; n is not null; n = n.Next) yield return n;
    }

    static uint U32(byte[] b, int o) => BinaryPrimitives.ReadUInt32BigEndian(b.AsSpan(o));

    static async Task<bool> ReadExactAsync(Stream s, Memory<byte> buf, CancellationToken ct)
    {
        var got = 0;
        while (got < buf.Length)
        {
            var n = await s.ReadAsync(buf[got..], ct);
            if (n == 0) return false;
            got += n;
        }
        return true;
    }

    async Task RawAsync(CancellationTokenSource cts)
    {
        var a = Copy(server, usbipd, countFromServer, cts.Token);
        var b = Copy(usbipd, server, countToServer, cts.Token);
        await Task.WhenAny(a, b);
        cts.Cancel();
        try { await Task.WhenAll(a, b); } catch { /* kapanış */ }

        static async Task Copy(Stream src, Stream dst, Action<int> count, CancellationToken ct)
        {
            var buf = new byte[64 * 1024]; int n;
            while ((n = await src.ReadAsync(buf, ct)) > 0) { await dst.WriteAsync(buf.AsMemory(0, n), ct); count(n); }
        }
    }
}
