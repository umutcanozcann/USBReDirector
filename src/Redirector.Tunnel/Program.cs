using System.Net;
using Redirector.Tunnel;

// tunel sertifika --klasor <dizin>
//     sunucu.pfx + istemci.pfx üretir ve parmak izlerini yazar (parmakizleri.txt).
// tunel sunucu --sertifika sunucu.pfx --istemci-pin <hex>[,<hex>...] [--dinle 0.0.0.0:47240] [--yerel 127.0.0.1:3240]
//              [--upnp-dis-port N] [--telemetri dosya.json]
//     USB'nin açılacağı taraf. --upnp-dis-port router'da port açar (router ayarı değiştirir).
// tunel istemci --sunucu host:47240 --sertifika istemci.pfx --sunucu-pin <hex> [--hedef 127.0.0.1:3240]
//               [--ad istemci-adi] [--ek-rtt-ms N] [--telemetri dosya.json] [--iso-onokuma N]
//     USB'nin takılı olduğu taraf. --ek-rtt-ms test için yapay gecikme ekler (her yönde N/2 ms).
Console.OutputEncoding = System.Text.Encoding.UTF8;
if (args.Length == 0) { Usage(); return 2; }
var opt = ParseOptions(args.Skip(1).ToArray());
string? Get(string k) => opt.TryGetValue(k, out var v) ? v : null;
string Req(string k) => Get(k) ?? throw new ArgumentException($"--{k} is required");
void Log(string m) => Console.WriteLine($"{DateTime.Now:HH:mm:ss.fff} {m}");

using var cts = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); };

try
{
    switch (args[0])
    {
        case "sertifika":
        {
            var dir = Req("klasor");
            Directory.CreateDirectory(dir);
            var lines = new List<string>();
            foreach (var (file, cn) in new[] { ("sunucu.pfx", "usbredirector-sunucu"), ("istemci.pfx", "usbredirector-istemci") })
            {
                var path = Path.Combine(dir, file);
                if (File.Exists(path)) throw new IOException($"{path} already exists; not overwritten");
                using var cert = Certificates.Create(cn);
                await File.WriteAllBytesAsync(path, cert.Export(System.Security.Cryptography.X509Certificates.X509ContentType.Pfx));
                lines.Add($"{file} {Certificates.Pin(cert)}");
            }
            await File.WriteAllLinesAsync(Path.Combine(dir, "parmakizleri.txt"), lines);
            lines.ForEach(Console.WriteLine);
            return 0;
        }
        case "sunucu":
        {
            var o = new ServerOptions(
                IPEndPoint.Parse(Get("dinle") ?? "0.0.0.0:47240"),
                IPEndPoint.Parse(Get("yerel") ?? "127.0.0.1:3240"),
                Certificates.Load(Req("sertifika")), Req("istemci-pin").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
                int.Parse(Get("upnp-dis-port") ?? "0"), Get("telemetri"), int.Parse(Get("iso-duzlestir") ?? "0"));
            await new TunnelServer(o, Log).RunAsync(cts.Token);
            return 0;
        }
        case "istemci":
        {
            var server = Req("sunucu"); var target = Get("hedef") ?? "127.0.0.1:3240";
            var (sh, sp) = SplitHostPort(server); var (th, tp) = SplitHostPort(target);
            var o = new ClientOptions(sh, sp, th, tp, Certificates.Load(Req("sertifika")), Req("sunucu-pin"),
                Get("ad") ?? Environment.MachineName, int.Parse(Get("ek-rtt-ms") ?? "0"), Get("telemetri"),
                int.Parse(Get("iso-onokuma") ?? "0"));
            await new TunnelClient(o, Log).RunAsync(cts.Token);
            return 0;
        }
        default: Usage(); return 2;
    }
}
catch (Exception e) when (e is ArgumentException or IOException or FormatException)
{
    Console.Error.WriteLine("Error: " + e.Message);
    return 1;
}

static (string Host, int Port) SplitHostPort(string s)
{
    var i = s.LastIndexOf(':');
    return (s[..i], int.Parse(s[(i + 1)..]));
}

static Dictionary<string, string> ParseOptions(string[] a)
{
    var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    for (var i = 0; i < a.Length; i++)
    {
        if (!a[i].StartsWith("--")) continue;
        var k = a[i][2..];
        d[k] = i + 1 < a.Length && !a[i + 1].StartsWith("--") ? a[++i] : "true";
    }
    return d;
}

static void Usage() => Console.WriteLine(
    "Usage:\n" +
    "tunel sertifika --klasor <folder>\n" +
    "    Creates sunucu.pfx (server) + istemci.pfx (client) and writes their fingerprints (parmakizleri.txt).\n" +
    "tunel sunucu --sertifika sunucu.pfx --istemci-pin <hex> [--dinle 0.0.0.0:47240] [--yerel 127.0.0.1:3240] [--upnp-dis-port N] [--telemetri f.json]\n" +
    "    Server: the side where USB devices open. --upnp-dis-port opens an external port on the router.\n" +
    "tunel istemci --sunucu host:47240 --sertifika istemci.pfx --sunucu-pin <hex> [--hedef 127.0.0.1:3240] [--ad client-name] [--ek-rtt-ms N] [--telemetri f.json] [--iso-onokuma N]\n" +
    "    Client: the side where USB devices are plugged in. --ek-rtt-ms adds artificial delay for testing (N/2 ms each way).\n" +
    "    --iso-onokuma N keeps N isochronous IN requests queued locally for webcams (default 0 = off; the app uses 32).");
