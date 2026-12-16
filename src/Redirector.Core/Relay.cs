using System.Diagnostics;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;

namespace Redirector.Tunnel;

/// <summary>
/// Bayt sayaçları. Veri yolundaki akışta sayılır; ayrıntılı paket log'u tutulmaz.
/// Küçük tek dosyalık telemetry JSON'u periyodik olarak üzerine yazılır (önceki prototip modeli).
/// </summary>
public sealed class Telemetry(string role)
{
    long _clientToServer, _serverToClient, _sessions, _sessionsTotal, _delayErrTicks, _delayCount;

    public void AddClientToServer(int n) => Interlocked.Add(ref _clientToServer, n);
    public void AddServerToClient(int n) => Interlocked.Add(ref _serverToClient, n);
    public void SessionStarted() { Interlocked.Increment(ref _sessions); Interlocked.Increment(ref _sessionsTotal); }
    public void SessionEnded() => Interlocked.Decrement(ref _sessions);
    public void DelayError(long ticks) { Interlocked.Add(ref _delayErrTicks, ticks); Interlocked.Increment(ref _delayCount); }

    // Kontrol kanalı PING/PONG gidiş-dönüş süresi (TLS + uygulama dahil, gerçek ağ RTT'sinin üst sınırı)
    readonly object _rttLock = new();
    double _rttLast = double.NaN, _rttMin = double.MaxValue, _rttMax, _rttSum; long _rttCount;
    public void Rtt(double ms)
    {
        lock (_rttLock) { _rttLast = ms; _rttMin = Math.Min(_rttMin, ms); _rttMax = Math.Max(_rttMax, ms); _rttSum += ms; _rttCount++; }
    }
    (double? Last, double? Min, double? Avg, double? Max, long N) RttSnapshot()
    {
        lock (_rttLock)
            return _rttCount == 0 ? (null, null, null, null, 0)
                : (Math.Round(_rttLast, 1), Math.Round(_rttMin, 1), Math.Round(_rttSum / _rttCount, 1), Math.Round(_rttMax, 1), _rttCount);
    }

    /// <summary>Son saniyelik ölçüm; arayüz bunu okur (RunAsync her saniye günceller).</summary>
    public TelemetrySnapshot? Current { get; private set; }

    static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

    public async Task RunAsync(string? path, Action<string> log, CancellationToken ct)
    {
        long lastUp = 0, lastDown = 0; var sw = Stopwatch.StartNew(); var lastT = 0.0; var lastLog = 0.0;
        try
        {
            while (!ct.IsCancellationRequested)
            {
                await Task.Delay(1000, ct);
                var t = sw.Elapsed.TotalSeconds;
                var up = Interlocked.Read(ref _clientToServer); var down = Interlocked.Read(ref _serverToClient);
                var dt = t - lastT;
                var upRate = (up - lastUp) / dt; var downRate = (down - lastDown) / dt;
                var cnt = Interlocked.Read(ref _delayCount);
                var rtt = RttSnapshot();
                var snap = new TelemetrySnapshot(
                    role, DateTimeOffset.Now, Interlocked.Read(ref _sessions), Interlocked.Read(ref _sessionsTotal),
                    up, down, Math.Round(upRate), Math.Round(downRate),
                    rtt.Last, rtt.Min, rtt.Avg, rtt.Max, rtt.N,
                    cnt > 0 ? Math.Round(TimeSpan.FromTicks(Interlocked.Read(ref _delayErrTicks) / cnt).TotalMilliseconds, 2) : null);
                Current = snap;
                if (path is not null)
                    try { await File.WriteAllTextAsync(path, JsonSerializer.Serialize(snap, Json), ct); } catch (IOException) { }
                if ((upRate >= 10_000 || downRate >= 10_000) && t - lastLog >= 5) // yoklama trafiği günlüğe düşmesin
                {
                    log($"Throughput client→server {upRate / 1e6:F2} MB/s, server→client {downRate / 1e6:F2} MB/s, sessions {snap.Oturum}" +
                        (rtt.N > 0 ? $", RTT last {rtt.Last} / avg {rtt.Avg} ms" : ""));
                    lastLog = t;
                }
                lastUp = up; lastDown = down; lastT = t;
            }
        }
        catch (OperationCanceledException) { }
    }
}

/// <summary>JSON alan adları snake_case: rol, oturum_toplam, istemci_to_sunucu_bps, rtt_ms_ort, gecikme_sapma_ms_ort ...</summary>
public sealed record TelemetrySnapshot(
    string Rol, DateTimeOffset Zaman, long Oturum, long OturumToplam,
    long IstemciToSunucuBayt, long SunucuToIstemciBayt, double IstemciToSunucuBps, double SunucuToIstemciBps,
    double? RttMsSon, double? RttMsMin, double? RttMsOrt, double? RttMsMax, long RttOlcum,
    double? GecikmeSapmaMsOrt);

public static class Relay
{
    public static void Configure(TcpClient c)
    {
        c.NoDelay = true; // USB/IP küçük istek/yanıtlardan oluşur; Nagle gecikmesi kabul edilemez
        c.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.KeepAlive, true);
        c.Client.SetSocketOption(SocketOptionLevel.Tcp, SocketOptionName.TcpKeepAliveTime, 30);
        c.Client.SetSocketOption(SocketOptionLevel.Tcp, SocketOptionName.TcpKeepAliveInterval, 10);
        c.Client.SetSocketOption(SocketOptionLevel.Tcp, SocketOptionName.TcpKeepAliveRetryCount, 6);
    }

    /// <summary>Satır okur ('\n' ile biten, en fazla 128 bayt). Fazladan bayt OKUMAZ: ardından gelen USB/IP verisi akışta kalır.</summary>
    public static async Task<string?> ReadLineAsync(Stream s, CancellationToken ct)
    {
        var buf = new byte[1]; var sb = new StringBuilder();
        while (sb.Length < 128)
        {
            if (await s.ReadAsync(buf, ct) == 0) return null;
            if (buf[0] == (byte)'\n') return sb.ToString();
            sb.Append((char)buf[0]);
        }
        throw new InvalidDataException("Line too long");
    }

    public static async Task WriteLineAsync(Stream s, string line, CancellationToken ct)
    {
        await s.WriteAsync(Encoding.ASCII.GetBytes(line + "\n"), ct);
        await s.FlushAsync(ct);
    }

    /// <summary>
    /// İki akışı iki yönlü bağlar; biri kapanınca ikisini de kapatır. delayOneWayMs > 0 ise her yönde
    /// her parçayı o kadar bekletir (yapay gecikme: toplam RTT'ye 2×delay eklenir; sıra korunur, bant sınırı yok).
    /// </summary>
    public static async Task PipeAsync(Stream a, Stream b, Action<int> countAtoB, Action<int> countBtoA,
        int delayOneWayMs, Telemetry tel)
    {
        using var cts = new CancellationTokenSource();
        var t1 = CopyAsync(a, b, countAtoB, delayOneWayMs, tel, cts.Token);
        var t2 = CopyAsync(b, a, countBtoA, delayOneWayMs, tel, cts.Token);
        await Task.WhenAny(t1, t2);
        cts.Cancel();
        a.Dispose(); b.Dispose();
        try { await Task.WhenAll(t1, t2); } catch { /* kapanış */ }
    }

    static async Task CopyAsync(Stream src, Stream dst, Action<int> count, int delayMs, Telemetry tel, CancellationToken ct)
    {
        var buf = new byte[64 * 1024];
        if (delayMs <= 0)
        {
            int n;
            while ((n = await src.ReadAsync(buf, ct)) > 0)
            {
                await dst.WriteAsync(buf.AsMemory(0, n), ct);
                await dst.FlushAsync(ct);
                count(n);
            }
            return;
        }

        var delayTicks = Stopwatch.Frequency * delayMs / 1000;
        var ch = Channel.CreateUnbounded<(byte[] Data, long Due)>(new UnboundedChannelOptions { SingleReader = true, SingleWriter = true });
        var reader = Task.Run(async () =>
        {
            try
            {
                int n;
                while ((n = await src.ReadAsync(buf, ct)) > 0)
                    ch.Writer.TryWrite((buf.AsSpan(0, n).ToArray(), Stopwatch.GetTimestamp() + delayTicks));
            }
            finally { ch.Writer.TryComplete(); }
        }, ct);

        await foreach (var (data, due) in ch.Reader.ReadAllAsync(ct))
        {
            var wait = due - Stopwatch.GetTimestamp();
            if (wait > 0) await Task.Delay(TimeSpan.FromSeconds((double)wait / Stopwatch.Frequency), ct);
            tel.DelayError(Math.Max(0, Stopwatch.GetTimestamp() - due) * TimeSpan.TicksPerSecond / Stopwatch.Frequency);
            await dst.WriteAsync(data, ct);
            await dst.FlushAsync(ct);
            count(data.Length);
        }
        await reader;
    }

    [DllImport("winmm.dll")] static extern uint timeBeginPeriod(uint ms);

    /// <summary>Yapay gecikmede Task.Delay çözünürlüğü için Windows zamanlayıcısını 1 ms'ye indirir.</summary>
    public static void HighResolutionTimer()
    {
        if (OperatingSystem.IsWindows()) timeBeginPeriod(1);
    }
}
