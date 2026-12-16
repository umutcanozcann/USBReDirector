using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;

namespace Redirector.Tunnel;

public sealed record ClientOptions(
    string ServerHost, int ServerPort, string TargetHost, int TargetPort, X509Certificate2 Certificate,
    string ServerPin, string Name, int ExtraRttMs, string? TelemetryPath, int IsoPrefetchDepth = 0);

/// <summary>
/// İstemci tarafı (USB buraya takılır). Sunucuya dışarı doğru sürekli bir kontrol bağlantısı tutar (istemcide port açmak gerekmez).
/// Sunucu "OPEN id" dediğinde yeni bir mTLS veri bağlantısı açar, onu yerel usbipd'ye (127.0.0.1:3240) ekler.
/// </summary>
public sealed class TunnelClient(ClientOptions o, Action<string> log)
{
    readonly Telemetry _tel = new("istemci");
    /// <summary>Açık veri oturumları: hangi yerel adresten açıldığı ve oturumu kapatan eylem.</summary>
    readonly System.Collections.Concurrent.ConcurrentDictionary<int, (System.Net.IPAddress? Local, Action Close)> _sessions = new();
    static readonly int[] Backoff = [1, 2, 5, 10, 30];

    // Arayüz için durum
    public Telemetry Telemetry => _tel;
    public bool Connected { get; private set; }
    public DateTimeOffset? ConnectedSince { get; private set; }
    public string? LastError { get; private set; }
    public DateTimeOffset? NextAttempt { get; private set; }
    public ClientOptions Options => o;
    /// <summary>Bu bilgisayardaki USB cihaz adları (port → ad). Değişince kontrol kanalından sunucuya gönderilir; sunucu bu adları gösterir.</summary>
    public IReadOnlyList<KeyValuePair<string, string>> DeviceNames { get; set; } = [];

    public async Task RunAsync(CancellationToken ct)
    {
        if (o.ExtraRttMs > 0)
        {
            Relay.HighResolutionTimer();
            log($"ARTIFICIAL DELAY: {o.ExtraRttMs / 2} ms each way (+{o.ExtraRttMs} ms RTT)");
        }
        log($"Client certificate fingerprint {Certificates.Pin(o.Certificate)}");
        var tel = _tel.RunAsync(o.TelemetryPath, log, ct);
        var attempt = 0;
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await RunControlAsync(ct);
                attempt = 0;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
            catch (UnauthorizedAccessException e)
            {
                // Onay beklerken sık dene: kullanıcı "İzin ver" deyince en geç 5 sn'de bağlanılır
                if (LastError != Friendly(e)) log("Waiting for server approval");
                LastError = Friendly(e); Connected = false; ConnectedSince = null;
                NextAttempt = DateTimeOffset.Now.AddSeconds(5);
                try { await Task.Delay(TimeSpan.FromSeconds(5), ct); } catch (OperationCanceledException) { break; }
                continue;
            }
            catch (Exception e) { LastError = Friendly(e); log($"Couldn't connect to the server, or the connection dropped: {LastError} ({e.Message})"); }
            finally { Connected = false; ConnectedSince = null; }
            var wait = Backoff[Math.Min(attempt++, Backoff.Length - 1)];
            NextAttempt = DateTimeOffset.Now.AddSeconds(wait);
            log($"Retrying in {wait} s");
            try { await Task.Delay(TimeSpan.FromSeconds(wait), ct); } catch (OperationCanceledException) { break; }
        }
        await tel;
    }

    /// <summary>Teknik olmayan kullanıcı için kısa Türkçe açıklama (ayrıntı günlükte kalır).</summary>
    static string Friendly(Exception e) => e switch
    {
        UnauthorizedAccessException => "Waiting for approval on the server (\"Allow\" in the server window)",
        OperationCanceledException => "Server unreachable (timed out)",
        SocketException { SocketErrorCode: SocketError.ConnectionRefused } => "Server app isn't running",
        SocketException { SocketErrorCode: SocketError.AccessDenied } => "Firewall blocked the connection",
        SocketException { SocketErrorCode: SocketError.HostUnreachable or SocketError.NetworkUnreachable } => "No internet connection",
        SocketException { SocketErrorCode: SocketError.HostNotFound or SocketError.TryAgain } => "Server address not found",
        System.Security.Authentication.AuthenticationException => "Security check failed (certificate)",
        TimeoutException => "Server isn't responding",
        IOException => "Connection lost",
        _ => e.Message,
    };

    async Task<(SslStream Stream, System.Net.IPAddress? Local)> ConnectAsync(CancellationToken ct)
    {
        var c = new TcpClient();
        using (var cts = CancellationTokenSource.CreateLinkedTokenSource(ct))
        {
            cts.CancelAfter(TimeSpan.FromSeconds(10));
            await c.ConnectAsync(o.ServerHost, o.ServerPort, cts.Token);
        }
        Relay.Configure(c);
        var local = (c.Client.LocalEndPoint as System.Net.IPEndPoint)?.Address;
        var ssl = new SslStream(c.GetStream(), leaveInnerStreamOpen: false);
        using (var cts = CancellationTokenSource.CreateLinkedTokenSource(ct))
        {
            cts.CancelAfter(TimeSpan.FromSeconds(10));
            await ssl.AuthenticateAsClientAsync(new SslClientAuthenticationOptions
            {
                TargetHost = "usbredirector-sunucu",
                ClientCertificates = [o.Certificate],
                EnabledSslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13,
                RemoteCertificateValidationCallback = Certificates.PinValidator(o.ServerPin, log),
                CertificateRevocationCheckMode = System.Security.Cryptography.X509Certificates.X509RevocationMode.NoCheck,
            }, cts.Token);
        }
        return (ssl, local);
    }

    async Task RunControlAsync(CancellationToken ct)
    {
        var (ssl, localAddr) = await ConnectAsync(ct);
        using var ctrlStream = ssl;
        await Relay.WriteLineAsync(ssl, $"CTRL {o.Name}", ct);
        // Ağ değiştiyse (yeni yerel adres) eski arayüzden açılmış veri oturumları ölüdür; hemen kapat
        if (localAddr is not null)
            foreach (var (id, s) in _sessions)
                if (s.Local is not null && !s.Local.Equals(localAddr))
                {
                    log($"Network changed: closing session {id} (old local address {s.Local}, new {localAddr})");
                    try { s.Close(); } catch { }
                }
        log($"Connected to server {o.ServerHost}:{o.ServerPort} ({ssl.SslProtocol}, {ssl.NegotiatedCipherSuite})");
        // "Bağlı" sayılmak için sunucunun ilk PING'i beklenir: onaysız istemciye sunucu PING değil RED gönderir
        string? sentNames = null; // bu kanaldan en son gönderilen cihaz adları
        // Kamera tamponu durumu saniyede bir gönderilir ("BUF port ms üst-sınır-ms"); sunucu haritada gösterir, eski sunucu yok sayar
        using var bufCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var bufTask = Task.Run(async () =>
        {
            try
            {
                while (true)
                {
                    await Task.Delay(1000, bufCts.Token);
                    if (!Connected) continue;
                    foreach (var (bus, depth, limit) in BufferStatus)
                        await WriteControlAsync(ssl, $"BUF {bus} {(int)depth} {(int)limit}", bufCts.Token);
                }
            }
            catch (Exception e) when (e is OperationCanceledException or IOException or ObjectDisposedException) { }
        }, bufCts.Token);
        try
        {
        while (!ct.IsCancellationRequested)
        {
            string? line;
            using (var idle = CancellationTokenSource.CreateLinkedTokenSource(ct))
            {
                idle.CancelAfter(TimeSpan.FromSeconds(45)); // sunucu 15 sn'de bir PING atar
                try { line = await Relay.ReadLineAsync(ssl, idle.Token); }
                catch (OperationCanceledException) when (!ct.IsCancellationRequested) { throw new TimeoutException("No response from the server for 45 s"); }
            }
            switch (line?.Split(' ', 2))
            {
                case null: throw new IOException("The server closed the connection");
                case ["PING"]:
                    if (!Connected) { Connected = true; ConnectedSince = DateTimeOffset.Now; LastError = null; NextAttempt = null; log("Server accepted the connection"); }
                    await WriteControlAsync(ssl, "PONG", ct);
                    sentNames = await SendDeviceNamesAsync(ssl, sentNames, ct);
                    break;
                case ["RED", _]: throw new UnauthorizedAccessException("The server hasn't approved this client yet");
                case ["OPEN", var idText] when int.TryParse(idText, out var id):
                    _ = Task.Run(() => OpenDataAsync(id, ct), ct); break;
                default: log($"Unknown command '{line}'"); break;
            }
        }
        }
        finally { bufCts.Cancel(); try { await bufTask; } catch { } }
    }

    readonly SemaphoreSlim _ctrlWrite = new(1, 1);

    /// <summary>Kontrol kanalına satır yazar; yanıtlar (PONG, DEV) ile tampon durumu (BUF) ayrı iş parçacığından yazılabildiği için kilitli.</summary>
    async Task WriteControlAsync(Stream ssl, string line, CancellationToken ct)
    {
        await _ctrlWrite.WaitAsync(ct);
        try { await Relay.WriteLineAsync(ssl, line, ct); }
        finally { _ctrlWrite.Release(); }
    }

    readonly System.Collections.Concurrent.ConcurrentDictionary<int, IsoPrefetchRelay> _relays = new();

    /// <summary>Kamera tamponu olan veri oturumları: port, tampondaki süre (ms), üst sınırın en büyüğü (ms).</summary>
    public IReadOnlyList<(string BusId, double DepthMs, double LimitMs)> BufferStatus =>
        _relays.Values.Select(r => (r.BusId, r.BufferStatus)).Where(x => x.BusId is not null && x.BufferStatus is not null)
            .Select(x => (x.BusId!, x.BufferStatus!.Value.DepthMs, x.BufferStatus!.Value.LimitMs)).ToList();

    /// <summary>
    /// Cihaz adları değiştiyse "DEVS" ve her cihaz için "DEV port ad" satırlarını gönderir. Satır sınırı 128 bayt olduğu için
    /// ad URL kodlamasıyla ASCII'ye çevrilip kısaltılır; eski sunucular bu satırları yok sayar.
    /// </summary>
    async Task<string?> SendDeviceNamesAsync(Stream ssl, string? sent, CancellationToken ct)
    {
        var names = DeviceNames;
        var key = string.Join("\n", names.Select(n => n.Key + " " + n.Value));
        if (key == sent) return sent;
        await WriteControlAsync(ssl, "DEVS", ct);
        foreach (var (bus, name) in names)
            if (!bus.Contains(' ')) await WriteControlAsync(ssl, $"DEV {bus} {Fit(name, 120 - bus.Length)}", ct);
        return key;

        static string Fit(string s, int max)
        {
            var t = s.Replace('\r', ' ').Replace('\n', ' ');
            while (true)
            {
                var e = Uri.EscapeDataString(t);
                if (e.Length <= max || t.Length == 0) return e;
                t = t[..^1];
            }
        }
    }

    async Task OpenDataAsync(int id, CancellationToken ct)
    {
        SslStream? data = null; TcpClient? target = null;
        try
        {
            System.Net.IPAddress? dataLocal;
            (data, dataLocal) = await ConnectAsync(ct);
            await Relay.WriteLineAsync(data, $"DATA {id}", ct);
            target = new TcpClient();
            await target.ConnectAsync(o.TargetHost, o.TargetPort, ct);
            Relay.Configure(target);
            _tel.SessionStarted();
            var (d, t) = (data, target);
            _sessions[id] = (dataLocal, () => { d.Dispose(); t.Dispose(); });
            var sw = System.Diagnostics.Stopwatch.StartNew(); var bytes = new long[1];
            try
            {
                // data = sunucu yönü, target = yerel usbipd (istemci)
                Action<int> down = n => { _tel.AddServerToClient(n); Interlocked.Add(ref bytes[0], n); };
                Action<int> up = n => { _tel.AddClientToServer(n); Interlocked.Add(ref bytes[0], n); };
                if (o.IsoPrefetchDepth > 0 && o.ExtraRttMs == 0)
                {
                    var relay = new IsoPrefetchRelay(data, target.GetStream(), o.IsoPrefetchDepth, down, up, m => log($"Session {id}: {m}"));
                    _relays[id] = relay;
                    try { await relay.RunAsync(ct); }
                    finally { _relays.TryRemove(id, out _); }
                }
                else
                    await Relay.PipeAsync(data, target.GetStream(), down, up, o.ExtraRttMs / 2, _tel);
            }
            finally { _tel.SessionEnded(); _sessions.TryRemove(id, out _); }
            if (sw.Elapsed.TotalSeconds >= 2)
                log($"Session {id} closed ({sw.Elapsed.TotalSeconds:0.0} s, {bytes[0] / 1048576.0:0.0} MB)");
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            log($"Session {id} error: {e.Message}");
        }
        finally
        {
            data?.Dispose(); target?.Dispose();
        }
    }
}
