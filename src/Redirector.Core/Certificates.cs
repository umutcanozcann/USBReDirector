using System.Net.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace Redirector.Tunnel;

/// <summary>
/// Kendinden imzalı sertifika üretimi ve parmak izi sabitleme (pinning). Bir CA yok: her uç
/// karşı tarafın sertifikasının SHA-256 parmak izini bilir ve yalnız onu kabul eder.
/// </summary>
public static class Certificates
{
    public static X509Certificate2 Create(string commonName)
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var req = new CertificateRequest($"CN={commonName}", key, HashAlgorithmName.SHA256);
        req.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature, critical: true));
        req.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(
            [new Oid("1.3.6.1.5.5.7.3.1"), new Oid("1.3.6.1.5.5.7.3.2")], critical: false)); // serverAuth + clientAuth
        req.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
        var now = DateTimeOffset.UtcNow;
        return req.CreateSelfSigned(now.AddDays(-1), now.AddYears(10));
    }

    public static X509Certificate2 Load(string pfxPath) =>
        // SChannel sunucu tarafı geçici (ephemeral) anahtarla çalışmaz; varsayılan bayraklarla yüklenir.
        X509CertificateLoader.LoadPkcs12FromFile(pfxPath, password: null);

    public static string Pin(X509Certificate cert) => Convert.ToHexString(SHA256.HashData(cert.GetRawCertData()));

    /// <summary>Karşı tarafın sertifikası beklenen parmak iziyle birebir aynı mı? Zincir/ad hatası önemsenmez, pin esastır.</summary>
    public static RemoteCertificateValidationCallback PinValidator(string expectedPin, Action<string> log) =>
        (_, cert, _, _) =>
        {
            if (cert is null) { log("The other side didn't send a certificate"); return false; }
            var pin = Pin(cert);
            if (string.Equals(pin, expectedPin, StringComparison.OrdinalIgnoreCase)) return true;
            log($"Certificate fingerprint mismatch: {pin}");
            return false;
        };
}
