using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Text.Json.Nodes;

namespace ShareNow;

public sealed class Peer
{
    public string Id, Name, Os, Ver;
    public string Addr;      // host 또는 IP
    public int Port;
    public bool Manual;      // 직접 넣은 주소 (Tailscale 등)
    public DateTime Seen;
    public string BaseUrl => Net.ToBaseUrl(Addr.Contains(':') && !Addr.StartsWith('[') ? $"[{Addr}]:{Port}" : $"{Addr}:{Port}");
    public override string ToString() => $"{Name} ({Addr})";
}

/// <summary>같은 망의 ShareNow 찾기: UDP 47291 멀티캐스트 239.255.72.91 + 브로드캐스트</summary>
public sealed class Discovery : IDisposable
{
    public const int UdpPort = 47291;
    static readonly IPAddress Group = IPAddress.Parse("239.255.72.91");
    readonly Settings _s;
    UdpClient _u;
    int _port;
    readonly Dictionary<string, Peer> _peers = new();
    readonly CancellationTokenSource _cts = new();
    public event Action Changed;

    public Discovery(Settings s) { _s = s; }

    public List<Peer> Peers
    {
        get
        {
            lock (_peers)
            {
                foreach (var k in _peers.Where(p => !p.Value.Manual && (DateTime.Now - p.Value.Seen).TotalSeconds > 95).Select(p => p.Key).ToList()) _peers.Remove(k);
                return _peers.Values.OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
            }
        }
    }

    public void Start(int httpPort)
    {
        _port = httpPort;
        try
        {
            _u = new UdpClient(AddressFamily.InterNetwork);
            _u.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
            _u.Client.Bind(new IPEndPoint(IPAddress.Any, UdpPort));
            _u.EnableBroadcast = true;
            _u.MulticastLoopback = false;
            foreach (var ip in Net.LocalAddresses())
                try { _u.JoinMulticastGroup(Group, ip); } catch { }
            try { _u.JoinMulticastGroup(Group); } catch { }
        }
        catch { _u = null; }
        if (_u != null) _ = Task.Run(RecvLoop);
        _ = Task.Run(async () =>
        {
            while (!_cts.IsCancellationRequested)
            {
                Announce("hi");
                await ProbeManual();
                try { await Task.Delay(30000, _cts.Token); } catch { break; }
            }
        });
    }

    /// <summary>지금 다시 찾기</summary>
    public void Refresh() { Announce("hi"); _ = ProbeManual(); }

    byte[] Packet(string t) => Encoding.UTF8.GetBytes(new JsonObject { ["app"] = "ShareNow", ["t"] = t, ["id"] = _s.Id, ["name"] = _s.Name, ["os"] = Net.OsName, ["ver"] = Settings.Version, ["port"] = _port }.ToJsonString());

    void Announce(string t)
    {
        var data = Packet(t);
        // 인터페이스마다 (여러 랜카드 · VPN 이 있어도 원하는 망으로 나가게)
        foreach (var ip in Net.LocalAddresses().Where(a => !Net.IsTailscale(a)))
        {
            try
            {
                using var s = new UdpClient(new IPEndPoint(ip, 0)) { EnableBroadcast = true };
                s.Send(data, data.Length, new IPEndPoint(Group, UdpPort));
                s.Send(data, data.Length, new IPEndPoint(IPAddress.Broadcast, UdpPort));
                var dir = DirectedBroadcast(ip);
                if (dir != null) s.Send(data, data.Length, new IPEndPoint(dir, UdpPort));
            }
            catch { }
        }
    }

    static IPAddress DirectedBroadcast(IPAddress ip)
    {
        try
        {
            foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
                foreach (var ua in ni.GetIPProperties().UnicastAddresses)
                    if (ua.Address.Equals(ip) && ua.IPv4Mask != null)
                    {
                        var a = ip.GetAddressBytes(); var m = ua.IPv4Mask.GetAddressBytes();
                        for (int i = 0; i < 4; i++) a[i] = (byte)(a[i] | ~m[i]);
                        return new IPAddress(a);
                    }
        }
        catch { }
        return null;
    }

    async Task RecvLoop()
    {
        while (!_cts.IsCancellationRequested)
        {
            UdpReceiveResult r;
            try { r = await _u.ReceiveAsync(_cts.Token); } catch { break; }
            try
            {
                if (JsonNode.Parse(Encoding.UTF8.GetString(r.Buffer)) is not JsonObject o || (string)o["app"] != "ShareNow") continue;
                string id = (string)o["id"];
                if (string.IsNullOrEmpty(id) || id == _s.Id) continue;
                Upsert(id, (string)o["name"], (string)o["os"], (string)o["ver"], r.RemoteEndPoint.Address.ToString(), (int?)o["port"] ?? Settings.DefaultPort, false);
                if ((string)o["t"] == "hi")
                {
                    var data = Packet("here");
                    // 보낸 쪽의 임시 포트가 아니라 찾기 포트로 (그쪽 수신 소켓이 받도록)
                    try { await _u.SendAsync(data, data.Length, new IPEndPoint(r.RemoteEndPoint.Address, UdpPort)); } catch { }
                }
            }
            catch { }
        }
    }

    void Upsert(string id, string name, string os, string ver, string addr, int port, bool manual)
    {
        bool changed;
        lock (_peers)
        {
            _peers.TryGetValue(id, out var p);
            changed = p == null || p.Name != name || p.Addr != addr;
            p ??= new Peer { Id = id };
            if (p.Manual && !manual && changed == false) { }
            p.Name = name ?? addr; p.Os = os; p.Ver = ver; p.Port = port; p.Seen = DateTime.Now;
            if (!p.Manual || manual) { p.Addr = addr; p.Manual = manual; }
            _peers[id] = p;
        }
        if (changed) Changed?.Invoke();
    }

    /// <summary>직접 넣은 주소 · 짝지은 기기의 마지막 주소를 HTTP 로 확인 (Tailscale 처럼 멀티캐스트가 안 되는 망)</summary>
    async Task ProbeManual()
    {
        var addrs = _s.ManualPeers.ToList();
        await Task.WhenAll(addrs.Select(async a =>
        {
            try
            {
                var info = await Client.Info(Net.ToBaseUrl(a), TimeSpan.FromSeconds(4));
                string id = (string)info["id"];
                if (id == null || id == _s.Id) return;
                var u = new Uri(Net.ToBaseUrl(a));
                Upsert(id, (string)info["name"], (string)info["os"], (string)info["ver"], u.Host, u.Port, true);
            }
            catch { }
        }));
    }

    public void Dispose() { _cts.Cancel(); try { _u?.Dispose(); } catch { } }
}
