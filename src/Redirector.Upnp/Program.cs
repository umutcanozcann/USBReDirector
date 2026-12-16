using Redirector.Upnp;

// upnp probe                                   -> salt okunur: router, dış IP, CGNAT, mevcut eşlemeler
// upnp map   --external N [--internal M] [--proto TCP] [--lease 3600] [--desc metin] --onay
//                                              -> eşlemeyi açar ve Ctrl+C'ye kadar açık tutar, çıkışta siler
// upnp unmap --external N [--proto TCP] --onay -> eşlemeyi siler
Console.OutputEncoding = System.Text.Encoding.UTF8;
if (args.Length == 0) { Usage(); return 2; }

var opt = ParseOptions(args.Skip(1).ToArray());
string Get(string k, string d) => opt.TryGetValue(k, out var v) ? v : d;
void Log(string m) => Console.WriteLine($"{DateTime.Now:HH:mm:ss} {m}");

switch (args[0])
{
    case "probe":
    {
        var gw = await UpnpGateway.DiscoverAsync(TimeSpan.FromSeconds(3));
        if (gw is null) { Console.WriteLine("No UPnP router found (UPnP may be turned off)."); return 1; }
        Console.WriteLine($"Router     : {gw.Manufacturer} {gw.ModelName}");
        Console.WriteLine($"Description: {gw.Location}");
        Console.WriteLine($"Service    : {gw.ServiceType}");
        Console.WriteLine($"Control    : {gw.ControlUrl}");
        Console.WriteLine($"Local IP   : {gw.LocalAddress}");
        var ext = await gw.GetExternalIPAsync();
        Console.WriteLine($"WAN IP     : {ext?.ToString() ?? "unavailable"}");
        if (ext is not null)
            Console.WriteLine(UpnpGateway.IsNonPublic(ext)
                ? "Result     : WAN IP is NOT public (CGNAT/double NAT) — this end can't be the listener"
                : "Result     : WAN IP is public — this end can listen via UPnP (external verification still needed)");
        var maps = await gw.GetMappingsAsync();
        Console.WriteLine($"Mappings   : {maps.Count}");
        foreach (var m in maps)
            Console.WriteLine($"  {m.Protocol,-3} {m.ExternalPort,5} -> {m.InternalClient}:{m.InternalPort}  \"{m.Description}\" lease={m.LeaseSeconds}");
        return 0;
    }
    case "map":
    {
        if (!opt.ContainsKey("onay")) { Console.WriteLine("This changes router settings; it won't run without --onay."); return 2; }
        var ext = int.Parse(Get("external", "0"));
        if (ext is < 1 or > 65535) { Usage(); return 2; }
        var keeper = new PortMapKeeper(ext, int.Parse(Get("internal", ext.ToString())), Get("proto", "TCP").ToUpperInvariant(),
            Get("desc", "usbredirector"), int.Parse(Get("lease", "3600")), Log);
        using var cts = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); };
        Log("Mapping keeper started; press Ctrl+C to stop and remove the mapping");
        await keeper.RunAsync(cts.Token);
        return 0;
    }
    case "unmap":
    {
        if (!opt.ContainsKey("onay")) { Console.WriteLine("This changes router settings; it won't run without --onay."); return 2; }
        var gw = await UpnpGateway.DiscoverAsync(TimeSpan.FromSeconds(3));
        if (gw is null) { Console.WriteLine("No UPnP router found."); return 1; }
        try { await gw.DeleteMappingAsync(int.Parse(Get("external", "0")), Get("proto", "TCP").ToUpperInvariant()); }
        catch (UpnpException e) when (e.Code == UpnpException.NoSuchEntryInArray) { Log("No such mapping"); return 0; }
        Log("Removed");
        return 0;
    }
    default:
        Usage(); return 2;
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
    "upnp probe\n" +
    "    Read-only: router, external IP, CGNAT check, existing mappings.\n" +
    "upnp map --external N [--internal M] [--proto TCP|UDP] [--lease 3600] [--desc text] --onay\n" +
    "    Opens the mapping and keeps it open until Ctrl+C; removes it on exit. --onay confirms the router change.\n" +
    "upnp unmap --external N [--proto TCP|UDP] --onay\n" +
    "    Removes the mapping.");
