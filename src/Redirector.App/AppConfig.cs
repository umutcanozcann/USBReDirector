using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Redirector.Tunnel;

namespace Redirector.App;

/// <summary>Programın yanındaki usbredirector.json. Göreli yollar program klasörüne göre çözülür.</summary>
public sealed class AppConfig
{
    /// <summary>"sunucu" (USB bu bilgisayarda açılır, UPnP ile port açar) ya da "istemci" (USB buraya takılır, sunucuya bağlanır).</summary>
    public string Rol { get; set; } = "";
    public ServerSettings Sunucu { get; set; } = new();
    public ClientSettings Istemci { get; set; } = new();
    public string UsbipExe { get; set; } = @"usbip\usbip.exe";
    public string UsbipdExe { get; set; } = @"C:\Program Files\usbipd-win\usbipd.exe";

    public static string FilePath => Path.Combine(AppContext.BaseDirectory, "usbredirector.json");
    static readonly JsonSerializerOptions Json = new() { WriteIndented = true, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };

    public static AppConfig Load() => LoadFrom(FilePath);

    /// <summary>Belirtilen ayar dosyasını okur (kurulum, kurulacak klasördeki dosyayı günceller).</summary>
    public static AppConfig LoadFrom(string path)
    {
        AppConfig cfg;
        try { cfg = File.Exists(path) ? JsonSerializer.Deserialize<AppConfig>(File.ReadAllText(path)) ?? new() : new(); }
        catch (JsonException) { cfg = new(); }
        // Eski biçim: tek istemci parmak izi → izin listesine taşı
        if (!string.IsNullOrWhiteSpace(cfg.Sunucu.IstemciPin))
        {
            if (cfg.Sunucu.IzinliIstemciler.All(c => !c.Pin.Equals(cfg.Sunucu.IstemciPin, StringComparison.OrdinalIgnoreCase)))
                cfg.Sunucu.IzinliIstemciler.Add(new KnownClient { Ad = "previous client", Pin = cfg.Sunucu.IstemciPin });
            cfg.Sunucu.IstemciPin = null;
        }
        return cfg;
    }

    public void Save() => SaveTo(FilePath);
    public void SaveTo(string path) => File.WriteAllText(path, JsonSerializer.Serialize(this, Json));

    public static string Resolve(string path) => Path.IsPathRooted(path) ? path : Path.Combine(AppContext.BaseDirectory, path);

    /// <summary>Sertifika dosyası yoksa ilk açılışta üretir (ECDSA P-256, 10 yıl); kullanıcı sertifikayla uğraşmaz.</summary>
    public static X509Certificate2 EnsureCertificate(string path, string commonName, Action<string> log)
    {
        var full = Resolve(path);
        if (!File.Exists(full))
        {
            using var created = Certificates.Create(commonName);
            File.WriteAllBytes(full, created.Export(X509ContentType.Pfx));
            log($"New certificate created: {Path.GetFileName(full)} ({Certificates.Pin(created)[..12]}…)");
        }
        return Certificates.Load(full);
    }
}

public sealed class ServerSettings
{
    public string Dinle { get; set; } = "0.0.0.0:47240";
    public string Yerel { get; set; } = "127.0.0.1:3240";
    public string Sertifika { get; set; } = "sunucu.pfx";
    /// <summary>Onaylanmış istemciler (sertifika SHA-256 parmak izi).</summary>
    public List<KnownClient> IzinliIstemciler { get; set; } = [];
    /// <summary>Eski biçim (tek parmak izi); okunurken izin listesine taşınır.</summary>
    public string? IstemciPin { get; set; }
    /// <summary>0 ise UPnP kullanılmaz (yalnız yerel ağ).</summary>
    public int UpnpDisPort { get; set; } = 47240;
    /// <summary>
    /// Kamera verisini düzgün aralıkla verme (oynatma) için ağa açık tutulan istek sayısı; 0 = kapalı. Windows toplu gelen
    /// kareleri atıyor; bu tampon onları usbip-win2'ye eşit aralıkla verir (bedeli birkaç yüz ms ek gecikme).
    /// </summary>
    public int IsoDuzlestirme { get; set; } = 64;
    public bool OtomatikBagla { get; set; } = true;
}

public sealed class KnownClient
{
    public string Ad { get; set; } = "";
    public string Pin { get; set; } = "";
    public DateTimeOffset Eklendi { get; set; } = DateTimeOffset.Now;
}

public sealed class ClientSettings
{
    /// <summary>Sunucu adresi: IP:port (sunucu penceresindeki bağlantı kodundan gelir).</summary>
    public string Sunucu { get; set; } = "";
    public string Hedef { get; set; } = "127.0.0.1:3240";
    public string Sertifika { get; set; } = "istemci.pfx";
    public string SunucuPin { get; set; } = "";
    public string Ad { get; set; } = Environment.MachineName;
    /// <summary>
    /// Kamera gibi isochronous aygıtlar için ön-okuma derinliği (istek sayısı; 0 = kapalı). Ağ takılsa da kamera
    /// burada servis edilmeye devam eder; tampon dolarsa en eski veri atılır.
    /// </summary>
    public int IsoOnOkuma { get; set; } = 32;
}

/// <summary>
/// Sunucunun verdiği tek satırlık bağlantı kodu: usbredir://IP:PORT/PARMAKİZİ.
/// İstemci bu kodla hem adresi hem de sunucunun sertifika parmak izini (mTLS pin) alır.
/// </summary>
public static partial class ConnectionCode
{
    public static string Format(string hostPort, string pin) => $"usbredir://{hostPort}/{pin}";

    [GeneratedRegex(@"^\s*(?:usbredir://)?(?<hp>[A-Za-z0-9.\-]+:\d{1,5})(?:/(?<pin>[0-9A-Fa-f]{64}))?\s*$")]
    private static partial Regex CodeRegex();

    public static bool TryParse(string text, out string hostPort, out string? pin)
    {
        var m = CodeRegex().Match(text ?? "");
        hostPort = m.Success ? m.Groups["hp"].Value : "";
        pin = m.Success && m.Groups["pin"].Success ? m.Groups["pin"].Value.ToUpperInvariant() : null;
        return m.Success;
    }
}
