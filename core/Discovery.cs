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
    public string Via = "";  // 같은 Wi-Fi 가 아니면 어떤 길로 닿았는지: Tailscale · VPN · 인터넷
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
                foreach (var k in _peers.Where(p => (!p.Value.Manual || _s.Trusted.Any(t => t.Id == p.Key)) /* 짝지은 기기는 주소를 직접 넣었어도 꺼지면 빼서 '켜지면 보내기' 로 */ && (DateTime.Now - p.Value.Seen).TotalSeconds > 95).Select(p => p.Key).ToList()) _peers.Remove(k);
                return _peers.Values.OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
            }
        }
    }

    /// <summary>받는 포트가 바뀜: 다음 알림부터 새 번호로</summary>
    public void SetPort(int httpPort) => _port = httpPort;

    public void Start(int httpPort)
    {
        _port = httpPort;
        if (!MiniHttp.LocalOnly) try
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
        // 시험용(SHARENOW_LOCAL): 망에 알리지 않고, 직접 넣은 주소만 확인
        if (_u != null) _ = Task.Run(RecvLoop);
        // 노트북이 다른 Wi-Fi · 도크로 옮김: 새 망에도 끼고 바로 알림 (30초를 기다리지 않게)
        if (_u != null) { _moved = new Timer(_ => { foreach (var ip in Net.LocalAddresses()) try { _u.JoinMulticastGroup(Group, ip); } catch { } Refresh(); }, null, -1, -1); NetworkChange.NetworkAddressChanged += Moved; }
        _ = Task.Run(async () =>
        {
            while (!_cts.IsCancellationRequested)
            {
                Announce("hi");
                await ProbeManual();
                // 업데이트한 뒤 처음 만나는 짝: 열쇠로 확인할 줄 아는 기기인지 미리 알아 둠
                foreach (var p in Peers.Where(p => _s.Trusted.Any(t => t.Id == p.Id && (!t.Proves || !t.Locks && Lockable(p.Ver))))) try { await Client.Meet(_s, p.BaseUrl, p.Id, _cts.Token); } catch { }
                try { await Task.Delay(30000, _cts.Token); } catch { break; }
            }
        });
    }

    static bool Lockable(string v) => Version.TryParse(v, out var x) && x >= new Version(1, 12);
    Timer _moved; void Moved(object s, EventArgs e) { try { _moved?.Change(2000, -1); } catch (ObjectDisposedException) { } }
    /// <summary>(검수용) 화면을 그려 볼 때의 지어낸 기기</summary>
    internal void Fake(params Peer[] l) { lock (_peers) foreach (var p in l) _peers[p.Id] = p; }

    /// <summary>지금 다시 찾기</summary>
    public void Refresh() { Announce("hi"); _ = ProbeManual(); }

    byte[] Packet(string t) => Encoding.UTF8.GetBytes(new JsonObject { ["app"] = "ShareNow" /* 옛 이름 그대로: 옛 버전을 쓰는 기기와 주고받는 이름표 */, ["t"] = t, ["id"] = _s.Id, ["name"] = Masked ? "PassOver" : _s.Name, ["hid"] = Masked, ["os"] = Net.OsName, ["ver"] = Settings.Version, ["port"] = _port, ["addrs"] = Net.MyAddrs(_port) }.ToJsonString());

    string NameOf(string id, JsonObject info) => (bool?)info["hid"] == true && _s.Trusted.FirstOrDefault(t => t.Id == id) is { } t ? t.Name : Net.OneLine((string)info["name"], 60);
    readonly Dictionary<string, long> _noted = new();
    /// <summary>기기가 알려 준 주소들을 저장 (짝지은 기기만 · 기기마다 8개까지). 같은 Wi-Fi 를 떠나도 이 주소들로 찾음</summary>
    void Remember(string id, JsonNode addrs)
    {
        if (addrs is not JsonArray a || !_s.Trusted.Any(t => t.Id == id)) return;
        var list = a.Select(x => (string)x).Where(x => x is { Length: > 0 and < 100 } && Uri.TryCreate(Net.ToBaseUrl(x), UriKind.Absolute, out var u) && u.UserInfo.Length == 0 && u.AbsolutePath == "/").Take(8).ToList();
        if (list.Count == 0) return;
        lock (_s.PeerAddrs)
        {
            if (_s.PeerAddrs.TryGetValue(id, out var old) && old.SequenceEqual(list)) return;
            if (old != null && _noted.TryGetValue(id, out long at) && Environment.TickCount64 - at < 20_000) return; _noted[id] = Environment.TickCount64;   // 누가 짝의 번호로 알림을 쏟아부어도 디스크에 쉬지 않고 쓰지 않게
            _s.PeerAddrs[id] = list;
        }
        _s.Save();
    }

    void Announce(string t)
    {
        if (MiniHttp.LocalOnly) return;
        var data = Packet(t);
        if (Masked)
        {
            // 짝지은 기기에만 보이기: 온 망에 알리지 않고, 짝지은 기기가 마지막으로 있던 같은 망의 주소에만
            if (_u != null) foreach (var ip in Known()) try { _u.Send(data, data.Length, new IPEndPoint(ip, UdpPort)); } catch (SocketException) { }
            return;
        }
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

    /// <summary>짝지은 기기에만 보이는 중 (PIN 을 띄운 동안은 아님: Node 가 정함)</summary>
    public Func<bool> Hide; bool Masked => Hide?.Invoke() == true;
    List<IPAddress> Known()
    {
        var l = new List<string>(); lock (_s.PeerAddrs) foreach (var t in _s.Trusted) { if (_s.PeerAddrs.TryGetValue(t.Id, out var a)) l.AddRange(a); if (!string.IsNullOrEmpty(t.Addr)) l.Add(t.Addr); }
        return l.Select(a => Uri.TryCreate(Net.ToBaseUrl(a), UriKind.Absolute, out var u) && IPAddress.TryParse(u.Host, out var ip) && ip.AddressFamily == AddressFamily.InterNetwork && Net.Via(u.Host) == "" ? ip : null).Where(x => x != null).Distinct().Take(40).ToList();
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
                if (JsonNode.Parse(Encoding.UTF8.GetString(r.Buffer)) is not JsonObject o || (string)o["app"] is not ("ShareNow" or "PassOver")) continue;
                string id = (string)o["id"];
                if (!Node.GoodId(id) || id == _s.Id) continue;
                var mine = _s.Trusted.FirstOrDefault(t => t.Id == id);
                Upsert(id, mine != null && (bool?)o["hid"] == true ? mine.Name : Net.OneLine((string)o["name"], 60), Net.OneLine((string)o["os"], 20), Net.OneLine((string)o["ver"], 20), r.RemoteEndPoint.Address.ToString(), (int?)o["port"] ?? Settings.DefaultPort, false);
                Remember(id, o["addrs"]);
                if ((string)o["t"] == "hi" && (mine != null || !Masked))
                {
                    var data = Packet("here");
                    // 보낸 쪽의 임시 포트가 아니라 찾기 포트로 (그쪽 수신 소켓이 받도록)
                    try { await _u.SendAsync(data, data.Length, new IPEndPoint(r.RemoteEndPoint.Address, UdpPort)); } catch { }
                }
            }
            catch { }
        }
    }

    void Upsert(string id, string name, string os, string ver, string addr, int port, bool manual, string via = "")
    {
        bool changed;
        lock (_peers)
        {
            _peers.TryGetValue(id, out var p); if (p == null && _peers.Count >= 300 && !_s.Trusted.Any(t => t.Id == id)) return;   // 지어낸 기기로 목록을 채우지 못하게
            // 같은 Wi-Fi 로 막 보인 기기는 다른 길(Tailscale · VPN · 인터넷)로 덮어쓰지 않음
            bool lanFresh = p != null && p.Via == "" && !p.Manual && p.Addr != null && (DateTime.Now - p.Seen).TotalSeconds < 60;
            bool take = p == null || ((!p.Manual || manual) && !(via != "" && lanFresh));
            changed = p == null || p.Name != name || (take && (p.Addr != addr || p.Via != via));
            p ??= new Peer { Id = id };
            p.Name = name ?? addr; p.Os = os; p.Ver = ver;
            if (take) { p.Addr = addr; p.Port = port; p.Manual = manual; p.Via = via; }
            if (take || via == "") p.Seen = DateTime.Now;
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
                var info = await Client.Info(Net.ToBaseUrl(a), TimeSpan.FromSeconds(4), _s);
                string id = (string)info["id"];
                if (!Node.GoodId(id) || id == _s.Id) return;
                var u = new Uri(Net.ToBaseUrl(a));
                Upsert(id, NameOf(id, info), Net.OneLine((string)info["os"], 20), Net.OneLine((string)info["ver"], 20), u.Host, u.Port, true, Net.Via(u.Host));
                Remember(id, info["addrs"]);
            }
            catch { }
        }));
        // 짝지은 기기가 같은 Wi-Fi 에 안 보이면: 그 기기가 알려 준 다른 주소(Tailscale · VPN · UPnP 바깥 주소)를 차례로 확인
        List<(string id, List<string> addrs)> saved;
        lock (_s.PeerAddrs) saved = _s.PeerAddrs.Where(kv => _s.Trusted.Any(t => t.Id == kv.Key)).Select(kv => (kv.Key, kv.Value.ToList())).ToList();
        await Task.WhenAll(saved.Select(async x =>
        {
            Peer cur; lock (_peers) _peers.TryGetValue(x.id, out cur);
            if (cur != null && cur.Via == "" && (DateTime.Now - cur.Seen).TotalSeconds < 60) return;
            foreach (var a in x.addrs.OrderBy(a => Rank(a)))
            {
                try
                {
                    var info = await Client.Info(Net.ToBaseUrl(a), TimeSpan.FromSeconds(Rank(a) == 0 ? 1.5 : 3), _s);
                    if ((string)info["id"] != x.id) continue;
                    var u = new Uri(Net.ToBaseUrl(a));
                    Upsert(x.id, NameOf(x.id, info), Net.OneLine((string)info["os"], 20), Net.OneLine((string)info["ver"], 20), u.Host, u.Port, false, Net.Via(u.Host) is { Length: > 0 } v ? v : "VPN");
                    Remember(x.id, info["addrs"]);
                    return;
                }
                catch { }
            }
        }));
    }
    /// <summary>먼저 시도할 길: 같은 망 → Tailscale → VPN → 인터넷 (UPnP)</summary>
    internal static int Rank(string a) { var h = new Uri(Net.ToBaseUrl(a)).Host; return Net.Via(h) switch { "" => 0, "Tailscale" => 1, "VPN" => 2, _ => 3 }; }

    public void Dispose() { if (_moved != null) { NetworkChange.NetworkAddressChanged -= Moved; _moved.Dispose(); } _cts.Cancel(); try { _u?.Dispose(); } catch { } }
}
