// Ürün kodunun oynatma kipini (IsoPrefetchRelay, pace: true) tek başına çalıştıran deney vekili.
//   playoutproxy DINLE HEDEF DERINLIK SURE_SN
// usbip-win2 -> 127.0.0.1:DINLE (bu vekil) -> 127.0.0.1:HEDEF (ör. patlama vekili ya da sunucunun yerel ucu)
using System.Net;
using System.Net.Sockets;
using Redirector.Tunnel;

int listen = int.Parse(args[0]), target = int.Parse(args[1]), depth = int.Parse(args[2]); double sure = double.Parse(args[3]);
void Log(string m) => Console.WriteLine($"{DateTime.Now:HH:mm:ss} {m}");
var l = new TcpListener(IPAddress.Loopback, listen); l.Start();
Log($"dinleniyor {listen} -> {target}, derinlik {depth}");
using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(sure));
try
{
    while (!cts.IsCancellationRequested)
    {
        var c = await l.AcceptTcpClientAsync(cts.Token);
        _ = Task.Run(async () =>
        {
            var s = new TcpClient(); await s.ConnectAsync(IPAddress.Loopback, target);
            c.NoDelay = s.NoDelay = true;
            Log("baglanti");
            await new IsoPrefetchRelay(c.GetStream(), s.GetStream(), depth, _ => { }, _ => { }, Log, pace: true).RunAsync(cts.Token);
            Log("baglanti kapandi");
        });
    }
}
catch (OperationCanceledException) { }
