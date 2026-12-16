using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;

namespace Redirector.App;

public sealed record ToolResult(int ExitCode, string Output, string Error)
{
    public bool Ok => ExitCode == 0;
    public string Message => (string.IsNullOrWhiteSpace(Error) ? Output : Error).Trim();
}

public static class Tool
{
    public static async Task<ToolResult> RunAsync(string exe, string args, TimeSpan timeout)
    {
        var psi = new ProcessStartInfo(exe, args)
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8,
        };
        using var p = Process.Start(psi) ?? throw new InvalidOperationException($"Couldn't start {exe}");
        var outTask = p.StandardOutput.ReadToEndAsync();
        var errTask = p.StandardError.ReadToEndAsync();
        using var cts = new CancellationTokenSource(timeout);
        try { await p.WaitForExitAsync(cts.Token); }
        catch (OperationCanceledException) { try { p.Kill(true); } catch { } return new(-1, "", $"{Path.GetFileName(exe)} didn't finish within {timeout.TotalSeconds:0} s"); }
        return new(p.ExitCode, await outTask, await errTask);
    }

    /// <summary>Yönetici yetkisiyle (UAC) çalıştırır; çıktı alınamaz, yalnız çıkış kodu.</summary>
    public static Task<int> RunElevatedAsync(string exe, string args) => Task.Run(() =>
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden });
            p!.WaitForExit();
            return p.ExitCode;
        }
        catch (System.ComponentModel.Win32Exception e) when (e.NativeErrorCode == 1223) { return -1223; } // kullanıcı UAC'yi reddetti
    });
}

/// <summary>İstemciden gelen (uzak) cihaz — usbip.exe list -r çıktısından.</summary>
public sealed record RemoteDevice(string BusId, string Vendor, string Product, string Vid, string Pid, string InstanceId, string ClassText, IReadOnlyList<string> Interfaces)
{
    public bool Faulty => Vid == "0000";
    /// <summary>Tür ve harita simgesi (VID + ad + arayüz sınıfları).</summary>
    public DeviceType Type => DeviceTypes.Classify(Vid, $"{Vendor} {Product}", Interfaces.Append(ClassText));
    public string Kind => Type.Kind;
}

/// <summary>Bu PC'ye bağlı (içe aktarılmış) cihaz — usbip.exe port çıktısından.</summary>
public sealed record ImportedPort(int Port, string Host, int TcpPort, string BusId, string Name, string Speed);

/// <summary>Sunucu tarafı: usbip-win2 istemci aracı (usbip.exe).</summary>
public sealed class UsbIpClient(string exe)
{
    public string Exe => exe;
    public bool Exists => File.Exists(exe);

    static readonly Regex DeviceLine = new(@"^\s+(?<bus>\d+-[\d.]+)\s+:\s+(?<vendor>.*?)\s+:\s+(?<product>.*?)\s+\((?<vid>[0-9a-fA-F]{4}):(?<pid>[0-9a-fA-F]{4})\)\s*$");
    static readonly Regex PortLine = new(@"^Port\s+(?<port>\d+):.*?\bat\s+(?<speed>.+)$");
    static readonly Regex UrlLine = new(@"usbip://(?<host>[^:/\s]+):(?<tcp>\d+)/(?<bus>\S+)");

    public async Task<(IReadOnlyList<RemoteDevice> Devices, string? Error)> ListAsync(string host, int tcpPort)
    {
        var r = await Tool.RunAsync(exe, $"-t {tcpPort} list -r {host}", TimeSpan.FromSeconds(30));
        if (!r.Ok) return ([], r.Message);
        var list = new List<RemoteDevice>();
        var lines = r.Output.Replace("\r", "").Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            var m = DeviceLine.Match(lines[i]);
            if (!m.Success) continue;
            string Field(int k) => i + k < lines.Length && lines[i + k].TrimStart().StartsWith(':') ? lines[i + k].Trim().TrimStart(':').Trim() : "";
            var interfaces = new List<string>();
            for (var k = i + 3; k < lines.Length && lines[k].TrimStart().StartsWith(':'); k++) interfaces.Add(lines[k].Trim().TrimStart(':').Trim());
            list.Add(new RemoteDevice(m.Groups["bus"].Value, m.Groups["vendor"].Value, m.Groups["product"].Value,
                m.Groups["vid"].Value.ToLowerInvariant(), m.Groups["pid"].Value.ToLowerInvariant(), Field(1), Field(2), interfaces));
        }
        return (list, null);
    }

    public async Task<IReadOnlyList<ImportedPort>> PortsAsync()
    {
        var r = await Tool.RunAsync(exe, "port", TimeSpan.FromSeconds(15));
        var list = new List<ImportedPort>();
        var lines = r.Output.Replace("\r", "").Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            var m = PortLine.Match(lines[i].Trim());
            if (!m.Success) continue;
            var name = i + 1 < lines.Length ? lines[i + 1].Trim() : "";
            for (var k = i + 1; k < Math.Min(lines.Length, i + 6); k++)
            {
                var u = UrlLine.Match(lines[k]);
                if (!u.Success) continue;
                list.Add(new ImportedPort(int.Parse(m.Groups["port"].Value), u.Groups["host"].Value, int.Parse(u.Groups["tcp"].Value),
                    u.Groups["bus"].Value, name, m.Groups["speed"].Value.Trim()));
                break;
            }
        }
        return list;
    }

    /// <summary>--once: bağlanamazsa sürücünün kendi yeniden deneme döngüsü başlamaz (bilinen stop_attach_attempts hatası); yeniden denemeyi arayüz yapar.</summary>
    public Task<ToolResult> AttachAsync(string host, int tcpPort, string busId) =>
        Tool.RunAsync(exe, $"-t {tcpPort} attach -r {host} -b {busId} --once --terse", TimeSpan.FromSeconds(60));

    public Task<ToolResult> DetachAsync(int port) => Tool.RunAsync(exe, $"detach -p {port}", TimeSpan.FromSeconds(30));
}

/// <summary>İstemci tarafındaki yerel USB aygıtı — usbipd list çıktısından.</summary>
public sealed record LocalDevice(string BusId, string VidPid, string Description, string State)
{
    public bool Faulty => VidPid.StartsWith("0000:") || Description.Contains("Request Failed", StringComparison.OrdinalIgnoreCase);
    public bool InUse => State.StartsWith("Attached", StringComparison.OrdinalIgnoreCase);
    public bool Shared => State.StartsWith("Shared", StringComparison.OrdinalIgnoreCase);
    public bool Allowed => State.StartsWith("Allowed", StringComparison.OrdinalIgnoreCase);
    /// <summary>usbipd "Shared (forced)" / "Attached (forced)": cihaz bu bilgisayarın sürücülerine hiç verilmez.</summary>
    public bool Forced => State.Contains("forced", StringComparison.OrdinalIgnoreCase);
    public DeviceType Type => DeviceTypes.Classify(VidPid.Split(':')[0], Description, []);
}

public sealed record PolicyRule(string Guid, string Effect, string Operation, string BusId, string VidPid);

/// <summary>İstemci tarafı: usbipd-win (usbipd.exe).</summary>
public sealed class UsbipdHost(string exe)
{
    public string Exe => exe;
    public bool Exists => File.Exists(exe);

    static readonly Regex Row = new(@"^(?<bus>\d+-[\d.]+)\s+(?<vidpid>[0-9a-fA-F]{4}:[0-9a-fA-F]{4})\s+(?<desc>.+?)\s{2,}(?<state>\S.*?)\s*$");
    static readonly Regex Rule = new(@"^(?<guid>[0-9a-fA-F-]{36})\s+(?<effect>\S+)\s+(?<op>\S+)\s*(?<rest>.*)$");

    public async Task<(IReadOnlyList<LocalDevice> Devices, string? Error)> ListAsync()
    {
        var r = await Tool.RunAsync(exe, "list", TimeSpan.FromSeconds(20));
        if (r.ExitCode != 0) return ([], r.Message);
        var list = new List<LocalDevice>();
        var inConnected = false;
        foreach (var raw in r.Output.Replace("\r", "").Split('\n'))
        {
            if (raw.StartsWith("Connected:")) { inConnected = true; continue; }
            if (raw.StartsWith("Persisted:")) { inConnected = false; continue; }
            if (!inConnected) continue;
            var m = Row.Match(raw);
            if (m.Success) list.Add(new LocalDevice(m.Groups["bus"].Value, m.Groups["vidpid"].Value.ToLowerInvariant(), m.Groups["desc"].Value, m.Groups["state"].Value));
        }
        return (list, null);
    }

    public async Task<IReadOnlyList<PolicyRule>> PoliciesAsync()
    {
        var r = await Tool.RunAsync(exe, "policy list", TimeSpan.FromSeconds(20));
        var list = new List<PolicyRule>();
        foreach (var raw in r.Output.Replace("\r", "").Split('\n'))
        {
            var m = Rule.Match(raw.Trim());
            if (!m.Success) continue;
            var rest = m.Groups["rest"].Value.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var bus = rest.FirstOrDefault(x => Regex.IsMatch(x, @"^\d+-[\d.]+$")) ?? "";
            var vp = rest.FirstOrDefault(x => x.Contains(':')) ?? "";
            list.Add(new PolicyRule(m.Groups["guid"].Value, m.Groups["effect"].Value, m.Groups["op"].Value, bus, vp));
        }
        return list;
    }

    public Task<int> AllowPortAsync(string busId) => Tool.RunElevatedAsync(exe, $"policy add --effect Allow --operation AutoBind --busid {busId}");

    public async Task<int> DisallowPortAsync(string busId)
    {
        var rules = (await PoliciesAsync()).Where(p => p.BusId == busId).ToList();
        var code = 0;
        foreach (var rule in rules) code = await Tool.RunElevatedAsync(exe, $"policy remove --guid {rule.Guid}");
        return code;
    }

    public Task<int> UnbindAsync(string busId) => Tool.RunElevatedAsync(exe, $"unbind --busid {busId}");

    /// <summary>
    /// Zorla paylaşım: cihazın sürücüsü aktarım sürücüsüyle (VBoxUSB) değiştirilir; bu bilgisayardaki uygulamalar
    /// (ör. Apple Mobile Device Service) cihazı açıp aktarımı engelleyemez. Etkisi için çoğu zaman cihazın çıkarılıp takılması gerekir.
    /// </summary>
    public Task<int> ForceBindAsync(string busId) => Tool.RunElevatedAsync(exe, $"bind --force --busid {busId}");
}
