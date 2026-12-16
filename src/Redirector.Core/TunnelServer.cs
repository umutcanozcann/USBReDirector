using System.Collections.Concurrent;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using Redirector.Upnp;

namespace Redirector.Tunnel;

public sealed record ServerOptions(
    IPEndPoint TunnelListen, IPEndPoint LocalListen, X509Certificate2 Certificate, IEnumerable<string> AllowedClientPins,
    int UpnpExternalPort, string? TelemetryPath, int IsoPlayoutDepth = 0);

/// <summary>İzin listesinde olmayan, sunucuya bağlanmayı deneyen istemci (kullanıcı onayı bekler).</summary>
public sealed record PendingClient(string Pin, string Name, EndPoint? Remote, DateTimeOffset LastSeen);

/// <summary>
/// Sunucu tarafı (USB burada açılır). İki dinleyici:
///  - TunnelListen: istemcinin dışarıdan açtığı mTLS bağlantıları (kontrol + veri);
///  - LocalListen (127.0.0.1:3240): yerel usbip.exe. Her yerel bağlantı için kontrol kanalından
///    istemciye "OPEN id" gönderilir, istemci yeni bir veri bağlantısı ("DATA id") açar, ikisi birbirine eklenir.
/// </summary>
public sealed class TunnelServer(ServerOptions o, Action<string> log)
{
    readonly Telemetry _tel = new("sunucu");
    /// <summary>Yanıt bekleyen OPEN istekleri ve gönderildikleri kontrol kanalı.</summary>
    readonly ConcurrentDictionary<int, (TaskCompletionSource<(SslStream Stream, EndPoint? Remote)> Tcs, SslStream Ctrl)> _pending = new();
    /// <summary>Açık veri oturumları: hangi istemci adresinden geldiği ve oturumu kapatan eylem.</summary>
    readonly ConcurrentDictionary<int, (IPAddress? Remote, Action Close)> _sessions = new();
    readonly SemaphoreSlim _ctrlWrite = new(1, 1);
    SslStream? _ctrl;
    string? _ctrlName;
    int _nextId;
    ConcurrentDictionary<string, string> _deviceNames = new();

    // Arayüz için durum (zamanlayıcıyla okunur)
    public Telemetry Telemetry => _tel;
    public PortMapKeeper? Upnp { get; private set; }
    public bool IsListening { get; private set; }
    public bool IsClientConnected => _ctrl is not null;
    public string? ClientName { get; private set; }
    public EndPoint? ClientRemote { get; private set; }
    public DateTimeOffset? ClientSince { get; private set; }
    /// <summary>İstemcinin bildirdiği USB cihaz adları (port → ad); eski istemcilerde boş kalır.</summary>
    public IReadOnlyDictionary<string, string> ClientDeviceNames => _deviceNames;
    readonly ConcurrentDictionary<string, (double DepthMs, double LimitMs, DateTime At)> _buffers = new();
    /// <summary>İstemcinin bildirdiği kamera tamponları (port → tampondaki süre ve üst sınır, ms); son 3 sn'de güncellenenler.</summary>
    public IReadOnlyDictionary<string, (double DepthMs, double LimitMs)> ClientBuffers =>
        _buffers.Where(kv => DateTime.UtcNow - kv.Value.At < TimeSpan.FromSeconds(3)).ToDictionary(kv => kv.Key, kv => (kv.Value.DepthMs, kv.Value.LimitMs));
    public string CertificatePin => Certificates.Pin(o.Certificate);
    public ServerOptions Options => o;

    // İstemci izin listesi (sertifika SHA-256 parmak izi). Listede olmayan istemci TLS'i tamamlar ama içeri alınmaz;
    // onay bekleyenler listesine düşer, kullanıcı onaylayınca bir sonraki denemesinde bağlanır.
    readonly HashSet<string> _allowed = new(o.AllowedClientPins, StringComparer.OrdinalIgnoreCase);
    readonly ConcurrentDictionary<string, PendingClient> _waiting = new(StringComparer.OrdinalIgnoreCase);
    public IReadOnlyCollection<PendingClient> PendingClients => _waiting.Values.Where(p => DateTimeOffset.Now - p.LastSeen < TimeSpan.FromMinutes(2)).ToList();
    public bool IsAllowed(string pin) { lock (_allowed) return _allowed.Contains(pin); }
    public void Allow(string pin) { lock (_allowed) _allowed.Add(pin); _waiting.TryRemove(pin, out _); log($"Client approved: {pin[..12]}…"); }
    public void Reject(string pin) { _waiting.TryRemove(pin, out _); log($"Client denied: {pin[..12]}…"); }

    public async Task RunAsync(CancellationToken ct)
    {
        var tunnel = new TcpListener(o.TunnelListen);
        var local = new TcpListener(o.LocalListen);
        tunnel.Start(); local.Start();
        IsListening = true;
        log($"Tunnel listening on {o.TunnelListen}; local usbip on {o.LocalListen}");
        log($"Server certificate fingerprint {Certificates.Pin(o.Certificate)}");
        var tasks = new List<Task>
        {
            AcceptLoopAsync(tunnel, HandleTunnelAsync, ct),
            AcceptLoopAsync(local, HandleLocalAsync, ct),
            _tel.RunAsync(o.TelemetryPath, log, ct),
        };
        if (o.UpnpExternalPort > 0)
        {
            Upnp = new PortMapKeeper(o.UpnpExternalPort, o.TunnelListen.Port, "TCP", "usbredirector", 3600, m => log("UPnP: " + m));
            tasks.Add(Upnp.RunAsync(ct));
        }
        try { await Task.WhenAll(tasks); }
        finally { IsListening = false; _ctrl?.Dispose(); }
    }

    async Task AcceptLoopAsync(TcpListener l, Func<TcpClient, CancellationToken, Task> handler, CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested)
            {
                var c = await l.AcceptTcpClientAsync(ct);
                _ = Task.Run(async () =>
                {
                    try { await handler(c, ct); }
                    catch (Exception e) when (e is not OperationCanceledException) { log($"Connection error: {e.Message}"); c.Dispose(); }
                }, ct);
            }
        }
        catch (OperationCanceledException) { }
        finally { l.Stop(); }
    }

    async Task HandleTunnelAsync(TcpClient c, CancellationToken ct)
    {
        Relay.Configure(c);
        var remote = c.Client.RemoteEndPoint;
        var ssl = new SslStream(c.GetStream(), leaveInnerStreamOpen: false);
        using (var hs = CancellationTokenSource.CreateLinkedTokenSource(ct))
        {
            hs.CancelAfter(TimeSpan.FromSeconds(10));
            try
            {
                await ssl.AuthenticateAsServerAsync(new SslServerAuthenticationOptions
                {
                    ServerCertificate = o.Certificate,
                    ClientCertificateRequired = true,
                    EnabledSslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13,
                    // Sertifika zorunlu; kimin olduğu el sıkışmadan sonra izin listesiyle denetlenir (onay akışı için)
                    RemoteCertificateValidationCallback = (_, cert, _, _) => cert is not null,
                }, hs.Token);
            }
            catch (Exception e)
            {
                log($"{remote}: TLS handshake rejected ({e.GetType().Name}: {e.Message})");
                ssl.Dispose(); return;
            }
        }

        string? hello;
        using (var hs = CancellationTokenSource.CreateLinkedTokenSource(ct))
        {
            hs.CancelAfter(TimeSpan.FromSeconds(10));
            hello = await Relay.ReadLineAsync(ssl, hs.Token);
        }
        var parts = hello?.Split(' ', 2);
        var pin = ssl.RemoteCertificate is { } rc ? Certificates.Pin(rc) : "";
        if (!IsAllowed(pin))
        {
            if (parts is ["CTRL", var who])
            {
                var isNew = !_waiting.ContainsKey(pin);
                _waiting[pin] = new PendingClient(pin, who, remote, DateTimeOffset.Now);
                if (isNew) log($"Client waiting for approval: '{who}' {remote} (fingerprint {pin[..12]}…)");
                try { await Relay.WriteLineAsync(ssl, "RED ONAY", ct); } catch { }
            }
            ssl.Dispose();
            return;
        }
        switch (parts)
        {
            case ["CTRL", var name]:
                await RunControlAsync(ssl, name, remote, ct);
                break;
            case ["DATA", var idText] when int.TryParse(idText, out var id) && _pending.TryRemove(id, out var p):
                p.Tcs.TrySetResult((ssl, remote)); // akışın sahipliği yerel oturuma geçer
                break;
            default:
                log($"{remote}: invalid greeting '{hello}'");
                ssl.Dispose();
                break;
        }
    }

    async Task RunControlAsync(SslStream ssl, string name, EndPoint? remote, CancellationToken ct)
    {
        var old = Interlocked.Exchange(ref _ctrl, ssl);
        old?.Dispose();
        _ctrlName = name;
        ClientName = name; ClientRemote = remote; ClientSince = DateTimeOffset.Now;
        _deviceNames = new();
        log($"Client connected: '{name}' {remote} ({ssl.SslProtocol}, {ssl.NegotiatedCipherSuite})");
        CloseSessionsNotFrom(Address(remote));
        FailPendingExcept(ssl);
        var lastSeen = DateTime.UtcNow;
        long pingSent = 0; // PING gönderim anı (Stopwatch); PONG gelince kontrol kanalı RTT'si ölçülür
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var pinger = Task.Run(async () =>
        {
            while (!cts.IsCancellationRequested)
            {
                // İlk PING hemen gider: istemci bunu "kabul edildin" olarak da kullanır
                if (DateTime.UtcNow - lastSeen > TimeSpan.FromSeconds(45)) { log("Client didn't respond for 45 s"); cts.Cancel(); break; }
                Interlocked.Exchange(ref pingSent, System.Diagnostics.Stopwatch.GetTimestamp());
                await SendControlAsync(ssl, "PING", cts.Token);
                await Task.Delay(TimeSpan.FromSeconds(5), cts.Token);
            }
        }, cts.Token);
        try
        {
            while (!cts.IsCancellationRequested)
            {
                var line = await Relay.ReadLineAsync(ssl, cts.Token);
                if (line is null) break;
                lastSeen = DateTime.UtcNow;
                switch (line.Split(' ', 3))
                {
                    case ["PONG"]:
                        var sent = Interlocked.Exchange(ref pingSent, 0);
                        if (sent != 0) _tel.Rtt(System.Diagnostics.Stopwatch.GetElapsedTime(sent).TotalMilliseconds);
                        break;
                    case ["DEVS"]: _deviceNames = new(); break; // ardından gelen DEV satırları yeni listeyi doldurur
                    case ["DEV", var bus, var enc]: _deviceNames[bus] = Uri.UnescapeDataString(enc); break;
                    case ["BUF", var bus, var rest] when rest.Split(' ') is [var d, var l] && double.TryParse(d, out var dms) && double.TryParse(l, out var lms):
                        _buffers[bus] = (dms, lms, DateTime.UtcNow); break;
                }
            }
        }
        catch (Exception e) when (e is OperationCanceledException or IOException or ObjectDisposedException) { }
        finally
        {
            cts.Cancel();
            if (Interlocked.CompareExchange(ref _ctrl, null, ssl) == ssl)
            {
                log($"Client disconnected: '{name}'");
                ClientSince = null;
            }
            FailPendingExcept(_ctrl);
            ssl.Dispose();
            try { await pinger; } catch { }
        }
    }

    async Task SendControlAsync(SslStream ssl, string line, CancellationToken ct)
    {
        await _ctrlWrite.WaitAsync(ct);
        try { await Relay.WriteLineAsync(ssl, line, ct); }
        finally { _ctrlWrite.Release(); }
    }

    async Task HandleLocalAsync(TcpClient local, CancellationToken ct)
    {
        Relay.Configure(local);
        var ctrl = _ctrl;
        if (ctrl is null) { log("Local usbip connected, but no client is connected; closing"); local.Dispose(); return; }

        var id = Interlocked.Increment(ref _nextId);
        var tcs = new TaskCompletionSource<(SslStream, EndPoint?)>(TaskCreationOptions.RunContinuationsAsynchronously);
        _pending[id] = (tcs, ctrl);
        SslStream data; EndPoint? dataRemote;
        try
        {
            await SendControlAsync(ctrl, $"OPEN {id}", ct);
            (data, dataRemote) = await tcs.Task.WaitAsync(TimeSpan.FromSeconds(15), ct);
        }
        catch (Exception e)
        {
            _pending.TryRemove(id, out _);
            log($"Session {id}: couldn't open the client data connection ({e.Message})");
            local.Dispose(); return;
        }

        _tel.SessionStarted();
        _sessions[id] = (Address(dataRemote), () => { data.Dispose(); local.Dispose(); });
        var sw = System.Diagnostics.Stopwatch.StartNew(); var bytes = new long[1];
        try
        {
            // yerel = usbip.exe (sunucu), data = istemci yönü
            Action<int> toClient = n => { _tel.AddServerToClient(n); Interlocked.Add(ref bytes[0], n); };
            Action<int> fromClient = n => { _tel.AddClientToServer(n); Interlocked.Add(ref bytes[0], n); };
            if (o.IsoPlayoutDepth > 0)
                // Kamera verisi ağdan patlamalı gelir; usbip-win2'ye düzgün aralıkla verilir (IsoPrefetchRelay, oynatma kipi)
                await new IsoPrefetchRelay(local.GetStream(), data, o.IsoPlayoutDepth, toClient, fromClient, m => log($"Session {id}: {m}"), pace: true).RunAsync(ct);
            else
                await Relay.PipeAsync(local.GetStream(), data, toClient, fromClient, 0, _tel);
        }
        finally
        {
            _sessions.TryRemove(id, out _);
            _tel.SessionEnded();
            local.Dispose();
            // Liste/yoklama oturumları saniyenin altında biter; günlüğe yalnız cihaz bağlantısı gibi anlamlı oturumlar yazılır
            if (sw.Elapsed.TotalSeconds >= 2)
                log($"Session {id} closed ({_ctrlName}, {sw.Elapsed.TotalSeconds:0.0} s, {bytes[0] / 1048576.0:0.0} MB)");
        }
    }

    static IPAddress? Address(EndPoint? ep) =>
        ep is IPEndPoint ip ? (ip.Address.IsIPv4MappedToIPv6 ? ip.Address.MapToIPv4() : ip.Address) : null;

    /// <summary>
    /// İstemci yeni bir adresten bağlandıysa (ağ değişti: ev Wi-Fi → mobil vb.) eski adresten açılmış veri oturumları
    /// ölüdür ama TCP keepalive onları ancak dakikalar sonra düşürür; bu sürede usbip cihazı bağlı sanır.
    /// Burada hemen kapatılırlar; yerel usbip.exe bağlantısı kapanınca cihaz ayrılır ve yeni yoldan yeniden bağlanabilir.
    /// Adres değişmediyse (yalnız kontrol kanalı yeniden kurulduysa) sağlam oturumlara dokunulmaz.
    /// </summary>
    /// <summary>
    /// Kontrol kanalı değişti ya da koptu: eski kanaldan gönderilmiş OPEN'lar asla yanıtlanmaz.
    /// 15 sn zaman aşımı beklemek yerine hemen başarısız sayılır; usbip.exe hata alır ve yeniden deneme hızlanır.
    /// </summary>
    void FailPendingExcept(SslStream? current)
    {
        foreach (var (id, p) in _pending)
            if (!ReferenceEquals(p.Ctrl, current) && _pending.TryRemove(id, out var removed))
                removed.Tcs.TrySetException(new IOException("Control channel changed"));
    }

    void CloseSessionsNotFrom(IPAddress? current)
    {
        if (current is null) return;
        foreach (var (id, s) in _sessions)
        {
            if (s.Remote is null || s.Remote.Equals(current)) continue;
            log($"Network changed: closing session {id} (old address {s.Remote}, new {current})");
            try { s.Close(); } catch { }
        }
    }
}
