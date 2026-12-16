using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Xml.Linq;

namespace Redirector.Upnp;

/// <summary>UPnP IGD hatası: router SOAP Fault içinde errorCode döndürdü.</summary>
public sealed class UpnpException(int code, string description, string action)
    : Exception($"{action}: UPnP error {code} {description}")
{
    public int Code { get; } = code;
    public string Description { get; } = description;

    public const int SpecifiedArrayIndexInvalid = 713;
    public const int NoSuchEntryInArray = 714;
    public const int ConflictInMappingEntry = 718;
    public const int OnlyPermanentLeasesSupported = 725;
}

public sealed record PortMapping(
    string Protocol, int ExternalPort, string InternalClient, int InternalPort,
    bool Enabled, string Description, int LeaseSeconds);

/// <summary>
/// Yerel ağdaki Internet Gateway Device (router) ile WANIPConnection / WANPPPConnection
/// servisi üzerinden konuşur. SSDP keşfi + SOAP. Platformdan bağımsızdır (Windows / Linux / Pi).
/// </summary>
public sealed class UpnpGateway
{
    static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(5) };

    static readonly string[] SearchTargets =
    [
        "urn:schemas-upnp-org:device:InternetGatewayDevice:1",
        "urn:schemas-upnp-org:device:InternetGatewayDevice:2",
        "urn:schemas-upnp-org:service:WANIPConnection:1",
        "urn:schemas-upnp-org:service:WANIPConnection:2",
        "urn:schemas-upnp-org:service:WANPPPConnection:1",
    ];

    public Uri Location { get; }
    public string ServiceType { get; }
    public Uri ControlUrl { get; }
    public string? Manufacturer { get; }
    public string? ModelName { get; }
    /// <summary>Bu makinenin router'a giderken kullandığı yerel IPv4 adresi (eşlemenin InternalClient'ı).</summary>
    public IPAddress LocalAddress { get; }

    UpnpGateway(Uri location, string serviceType, Uri controlUrl, string? manufacturer, string? model, IPAddress local)
    {
        Location = location; ServiceType = serviceType; ControlUrl = controlUrl;
        Manufacturer = manufacturer; ModelName = model; LocalAddress = local;
    }

    public static async Task<UpnpGateway?> DiscoverAsync(TimeSpan timeout, CancellationToken ct = default)
    {
        var locations = await SearchAsync(timeout, ct);
        foreach (var loc in locations)
        {
            try
            {
                var gw = await FromDescriptionAsync(loc, ct);
                if (gw is not null) return gw;
            }
            catch (Exception) when (!ct.IsCancellationRequested) { /* sıradaki konuma geç */ }
        }
        return null;
    }

    // Çok arayüzlü makinede (Hyper-V, Bluetooth, VPN adaptörleri) IPAddress.Any'den gönderilen
    // multicast yanlış arayüzden çıkabiliyor (HopeBK'de ölçüldü: yanıt gelmedi). Bu yüzden her
    // IPv4 arayüzünden ayrı soketle multicast, ayrıca o arayüzün ağ geçidine doğrudan unicast gönderilir.
    static async Task<List<Uri>> SearchAsync(TimeSpan timeout, CancellationToken ct)
    {
        var found = new List<Uri>();
        var group = new IPEndPoint(IPAddress.Parse("239.255.255.250"), 1900);
        var sockets = new List<UdpClient>();
        try
        {
            foreach (var nic in System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces())
            {
                if (nic.OperationalStatus != System.Net.NetworkInformation.OperationalStatus.Up) continue;
                var props = nic.GetIPProperties();
                var gateways = props.GatewayAddresses.Select(g => g.Address)
                    .Where(a => a.AddressFamily == AddressFamily.InterNetwork && !a.Equals(IPAddress.Any)).ToList();
                foreach (var ua in props.UnicastAddresses)
                {
                    var local = ua.Address;
                    if (local.AddressFamily != AddressFamily.InterNetwork || IPAddress.IsLoopback(local)) continue;
                    if (local.GetAddressBytes() is [169, 254, ..]) continue;
                    var udp = new UdpClient(new IPEndPoint(local, 0));
                    udp.Client.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.MulticastInterface, local.GetAddressBytes());
                    sockets.Add(udp);
                    foreach (var st in SearchTargets)
                    {
                        var msg = Encoding.ASCII.GetBytes(
                            "M-SEARCH * HTTP/1.1\r\nHOST: 239.255.255.250:1900\r\nMAN: \"ssdp:discover\"\r\n" +
                            $"MX: 2\r\nST: {st}\r\n\r\n");
                        try { await udp.SendAsync(msg, group, ct); } catch (SocketException) { }
                        foreach (var gw in gateways)
                            try { await udp.SendAsync(msg, new IPEndPoint(gw, 1900), ct); } catch (SocketException) { }
                    }
                }
            }

            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(timeout);
            await Task.WhenAll(sockets.Select(async udp =>
            {
                try
                {
                    while (true)
                    {
                        var r = await udp.ReceiveAsync(cts.Token);
                        foreach (var line in Encoding.ASCII.GetString(r.Buffer).Split("\r\n"))
                        {
                            if (!line.StartsWith("LOCATION:", StringComparison.OrdinalIgnoreCase)) continue;
                            if (Uri.TryCreate(line[9..].Trim(), UriKind.Absolute, out var u))
                                lock (found) if (!found.Contains(u)) found.Add(u);
                        }
                    }
                }
                catch (OperationCanceledException) when (!ct.IsCancellationRequested) { }
                catch (SocketException) { }
            }));
        }
        finally
        {
            foreach (var s in sockets) s.Dispose();
        }
        return found;
    }

    static async Task<UpnpGateway?> FromDescriptionAsync(Uri location, CancellationToken ct)
    {
        var xml = XDocument.Parse(await Http.GetStringAsync(location, ct));
        string? Val(XElement e, string name) => e.Elements().FirstOrDefault(x => x.Name.LocalName == name)?.Value.Trim();

        var root = xml.Root!;
        var baseText = root.Elements().FirstOrDefault(x => x.Name.LocalName == "URLBase")?.Value.Trim();
        var baseUri = Uri.TryCreate(baseText, UriKind.Absolute, out var b) ? b : location;
        var rootDevice = root.Elements().First(x => x.Name.LocalName == "device");

        foreach (var svc in xml.Descendants().Where(x => x.Name.LocalName == "service"))
        {
            var type = Val(svc, "serviceType");
            var control = Val(svc, "controlURL");
            if (type is null || control is null) continue;
            if (!type.Contains(":WANIPConnection:") && !type.Contains(":WANPPPConnection:")) continue;
            var controlUri = new Uri(baseUri, control);
            return new UpnpGateway(location, type, controlUri,
                Val(rootDevice, "manufacturer"), Val(rootDevice, "modelName"), LocalAddressFor(controlUri.Host));
        }
        return null;
    }

    static IPAddress LocalAddressFor(string host)
    {
        using var s = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
        s.Connect(IPAddress.Parse(host), 1900); // UDP connect paket göndermez; yalnız rota seçer
        return ((IPEndPoint)s.LocalEndPoint!).Address;
    }

    async Task<Dictionary<string, string>> SoapAsync(string action, params (string Name, string Value)[] args)
    {
        var sb = new StringBuilder();
        sb.Append("<?xml version=\"1.0\"?><s:Envelope xmlns:s=\"http://schemas.xmlsoap.org/soap/envelope/\" ")
          .Append("s:encodingStyle=\"http://schemas.xmlsoap.org/soap/encoding/\"><s:Body>")
          .Append($"<u:{action} xmlns:u=\"{ServiceType}\">");
        foreach (var (n, v) in args) sb.Append($"<{n}>{System.Security.SecurityElement.Escape(v)}</{n}>");
        sb.Append($"</u:{action}></s:Body></s:Envelope>");

        using var req = new HttpRequestMessage(HttpMethod.Post, ControlUrl)
        {
            Content = new StringContent(sb.ToString(), Encoding.UTF8, "text/xml")
        };
        req.Headers.TryAddWithoutValidation("SOAPAction", $"\"{ServiceType}#{action}\"");
        using var resp = await Http.SendAsync(req);
        var body = await resp.Content.ReadAsStringAsync();
        XDocument? doc = null;
        // Huawei EchoLife DeletePortMapping yanıtında ad alanı bildirilmemiş "u:" öneki döndürüyor (2026-10-18'de ölçüldü);
        // XML bozuksa yanıt düz metin olarak ayrıştırılır.
        try { doc = XDocument.Parse(body); } catch (System.Xml.XmlException) { }
        if (!resp.IsSuccessStatusCode)
        {
            var code = doc?.Descendants().FirstOrDefault(x => x.Name.LocalName == "errorCode")?.Value ?? Tag(body, "errorCode");
            var desc = doc?.Descendants().FirstOrDefault(x => x.Name.LocalName == "errorDescription")?.Value ?? Tag(body, "errorDescription") ?? resp.ReasonPhrase ?? "";
            throw new UpnpException(int.TryParse(code, out var c) ? c : (int)resp.StatusCode, desc, action);
        }
        var result = doc?.Descendants().FirstOrDefault(x => x.Name.LocalName == action + "Response");
        if (result is not null) return result.Elements().ToDictionary(x => x.Name.LocalName, x => x.Value);
        return System.Text.RegularExpressions.Regex.Matches(body, @"<(New\w+)>([^<]*)</\1>")
            .GroupBy(m => m.Groups[1].Value).ToDictionary(g => g.Key, g => g.First().Groups[2].Value);

        static string? Tag(string text, string name)
        {
            var m = System.Text.RegularExpressions.Regex.Match(text, $@"<(?:\w+:)?{name}>([^<]*)<");
            return m.Success ? m.Groups[1].Value : null;
        }
    }

    public async Task<IPAddress?> GetExternalIPAsync()
    {
        var r = await SoapAsync("GetExternalIPAddress");
        return IPAddress.TryParse(r.GetValueOrDefault("NewExternalIPAddress"), out var ip) ? ip : null;
    }

    public async Task<IReadOnlyList<PortMapping>> GetMappingsAsync(int max = 256)
    {
        var list = new List<PortMapping>();
        for (var i = 0; i < max; i++)
        {
            try { list.Add(ToMapping(await SoapAsync("GetGenericPortMappingEntry", ("NewPortMappingIndex", i.ToString())))); }
            catch (UpnpException e) when (e.Code is UpnpException.SpecifiedArrayIndexInvalid or UpnpException.NoSuchEntryInArray or 500) { break; }
        }
        return list;
    }

    public async Task<PortMapping?> GetMappingAsync(int externalPort, string protocol)
    {
        try
        {
            var r = await SoapAsync("GetSpecificPortMappingEntry",
                ("NewRemoteHost", ""), ("NewExternalPort", externalPort.ToString()), ("NewProtocol", protocol));
            r["NewExternalPort"] = externalPort.ToString();
            r["NewProtocol"] = protocol;
            return ToMapping(r);
        }
        catch (UpnpException e) when (e.Code is UpnpException.NoSuchEntryInArray) { return null; }
    }

    public Task AddMappingAsync(int externalPort, string protocol, int internalPort, string description, int leaseSeconds) =>
        SoapAsync("AddPortMapping",
            ("NewRemoteHost", ""), ("NewExternalPort", externalPort.ToString()), ("NewProtocol", protocol),
            ("NewInternalPort", internalPort.ToString()), ("NewInternalClient", LocalAddress.ToString()),
            ("NewEnabled", "1"), ("NewPortMappingDescription", description), ("NewLeaseDuration", leaseSeconds.ToString()));

    public Task DeleteMappingAsync(int externalPort, string protocol) =>
        SoapAsync("DeletePortMapping", ("NewRemoteHost", ""), ("NewExternalPort", externalPort.ToString()), ("NewProtocol", protocol));

    static PortMapping ToMapping(Dictionary<string, string> r) => new(
        r.GetValueOrDefault("NewProtocol", ""),
        int.TryParse(r.GetValueOrDefault("NewExternalPort"), out var ep) ? ep : 0,
        r.GetValueOrDefault("NewInternalClient", ""),
        int.TryParse(r.GetValueOrDefault("NewInternalPort"), out var ip) ? ip : 0,
        r.GetValueOrDefault("NewEnabled") is "1" or "true",
        r.GetValueOrDefault("NewPortMappingDescription", ""),
        int.TryParse(r.GetValueOrDefault("NewLeaseDuration"), out var l) ? l : 0);

    /// <summary>Özel ağ, CGNAT (100.64/10), loopback veya link-local adresi mi? Router WAN IP'si böyleyse dışarıdan ulaşılamaz.</summary>
    public static bool IsNonPublic(IPAddress ip)
    {
        var b = ip.GetAddressBytes();
        if (b.Length != 4) return false;
        return b[0] == 10
            || (b[0] == 172 && b[1] >= 16 && b[1] <= 31)
            || (b[0] == 192 && b[1] == 168)
            || (b[0] == 100 && b[1] >= 64 && b[1] <= 127)
            || b[0] == 127
            || (b[0] == 169 && b[1] == 254);
    }
}
