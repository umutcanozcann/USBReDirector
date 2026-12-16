namespace Redirector.Upnp;

/// <summary>
/// Router'da bir port eşlemesini açık tutar: açar, kira dolmadan yeniler, router yeniden
/// başlarsa ya da eşleme kaybolursa yeniden keşfedip yeniden açar; kapanışta siler.
/// </summary>
public sealed class PortMapKeeper(int externalPort, int internalPort, string protocol, string description, int leaseSeconds, Action<string> log)
{
    public int ExternalPort => externalPort;
    public UpnpGateway? Gateway { get; private set; }
    public System.Net.IPAddress? ExternalIP { get; private set; }
    /// <summary>Arayüz için tek satır durum: "discovering", "open", "error: ..." ya da "removed".</summary>
    public string Status { get; private set; } = "discovering";
    public DateTimeOffset? LastRenewed { get; private set; }
    public int LeaseSeconds => _lease;

    int _lease = leaseSeconds;

    public async Task RunAsync(CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested)
            {
                try
                {
                    Gateway ??= await UpnpGateway.DiscoverAsync(TimeSpan.FromSeconds(3), ct)
                        ?? throw new InvalidOperationException("No UPnP router found");
                    await EnsureAsync();
                    // Kira süreliyse yarısında yenile; kalıcıysa (0) yine 10 dk'da bir var mı diye bak.
                    var wait = _lease > 0 ? TimeSpan.FromSeconds(Math.Max(30, _lease / 2)) : TimeSpan.FromMinutes(10);
                    await Task.Delay(wait, ct);
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
                catch (Exception e)
                {
                    Status = "error: " + e.Message;
                    log($"Error: {e.Message}; rediscovering in 30 s");
                    Gateway = null;
                    await Task.Delay(TimeSpan.FromSeconds(30), ct);
                }
            }
        }
        catch (OperationCanceledException) { }
        finally
        {
            if (Gateway is not null)
            {
                try { await Gateway.DeleteMappingAsync(externalPort, protocol); Status = "removed"; log($"Mapping removed: {protocol} {externalPort}"); }
                catch (Exception e) { log($"Couldn't remove mapping: {e.Message}"); }
            }
        }
    }

    async Task EnsureAsync()
    {
        var gw = Gateway!;
        ExternalIP = await gw.GetExternalIPAsync();
        if (ExternalIP is not null && UpnpGateway.IsNonPublic(ExternalIP))
            log($"WARNING: the router's WAN IP {ExternalIP} isn't public (CGNAT/double NAT); the mapping won't allow access from outside");

        var existing = await gw.GetMappingAsync(externalPort, protocol);
        if (existing is not null && existing.InternalClient != gw.LocalAddress.ToString())
            throw new InvalidOperationException(
                $"{protocol} {externalPort} is already mapped to another machine ({existing.InternalClient}:{existing.InternalPort}, \"{existing.Description}\"); not overwritten");

        try
        {
            await gw.AddMappingAsync(externalPort, protocol, internalPort, description, _lease);
        }
        catch (UpnpException e) when (e.Code == UpnpException.OnlyPermanentLeasesSupported && _lease != 0)
        {
            log("Router accepts only permanent mappings; opening with lease 0 (removed on exit)");
            _lease = 0;
            await gw.AddMappingAsync(externalPort, protocol, internalPort, description, 0);
        }
        Status = "open"; LastRenewed = DateTimeOffset.Now;
        log($"Mapping open: {ExternalIP}:{externalPort}/{protocol} -> {gw.LocalAddress}:{internalPort} (lease {_lease} s)");
    }
}
