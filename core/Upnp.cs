using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace ShareNow;

/// <summary>
/// UPnP IGD: 공유기에 받기 포트를 자동으로 열어 인터넷에서도 닿게 함 (기본 꺼짐).
/// SSDP 로 공유기를 찾고 WANIPConnection / WANPPPConnection 의 AddPortMapping 을 부름. 1시간 임대를 30분마다 갱신, 끄거나 끝낼 때 DeletePortMapping.
/// 모르는 기기는 여전히 묻고 받으며, 인터넷 구간은 암호화되지 않음 (민감한 파일은 Tailscale 권장).
/// </summary>
public sealed class Upnp : IDisposable
{
    readonly Settings _s;
    int _local;
    string _ctrl, _svc, _myIp;
    CancellationTokenSource _cts;
    static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(6) };
    /// <summary>열어 둔 바깥 주소 "IP:포트" (없으면 null)</summary>
    public string External { get; private set; }
    /// <summary>사람이 읽는 상태 (UI 에 표시)</summary>
    public string Status { get; private set; } = "";
    public event Action Changed;

    public Upnp(Settings s) { _s = s; }

    /// <summary>켜기: 공유기를 찾고 포트를 열고, 30분마다 다시 염</summary>
    public void Start(int localPort)
    {
        Stop(false);
        _local = localPort; _cts = new CancellationTokenSource(); var ct = _cts.Token;
        _ = Task.Run(async () =>
        {
            while (!ct.IsCancellationRequested)
            {
                try { await Map(ct); }
                catch (Exception ex) { Set(null, L("UPnP 실패: ", "UPnP failed: ") + ex.Message); }
                try { await Task.Delay(External != null ? TimeSpan.FromMinutes(30) : TimeSpan.FromMinutes(5), ct); } catch { break; }
            }
        });
    }

    /// <summary>끄기: 연 포트를 닫음 (unmap=false 면 갱신만 멈춤)</summary>
    public void Stop(bool unmap = true)
    {
        _cts?.Cancel(); _cts = null;
        if (unmap && _s.UpnpPort > 0)
        {
            try { RemoveAsync(_s, CancellationToken.None).Wait(TimeSpan.FromSeconds(8)); } catch { }
        }
        Set(null, "");
    }

    void Set(string ext, string status) { External = ext; Net.External = ext; Status = status; Changed?.Invoke(); }

    async Task Map(CancellationToken ct)
    {
        if (_ctrl == null) await Find(ct);
        if (_ctrl == null) { Set(null, L("공유기에서 UPnP 를 찾지 못했습니다 (공유기 설정에서 UPnP 를 켜야 합니다)", "No UPnP router found (turn on UPnP in the router's settings)")); return; }
        string err = null;
        // 같은 바깥 포트를 다른 기기가 쓰고 있으면 다음 포트로 (최대 10개)
        int start = _s.UpnpPort > 0 ? _s.UpnpPort : _local;
        for (int ext = start; ext < start + 10; ext++)
        {
            foreach (int lease in new[] { 3600, 0 })   // 임대 시간을 못 받는 공유기는 0 (영구)
            {
                try
                {
                    await Soap("AddPortMapping", $"<NewRemoteHost></NewRemoteHost><NewExternalPort>{ext}</NewExternalPort><NewProtocol>TCP</NewProtocol><NewInternalPort>{_local}</NewInternalPort><NewInternalClient>{_myIp}</NewInternalClient><NewEnabled>1</NewEnabled><NewPortMappingDescription>ShareNow</NewPortMappingDescription><NewLeaseDuration>{lease}</NewLeaseDuration>", ct);
                    var ipx = await Soap("GetExternalIPAddress", "", ct);
                    string ip = Regex.Match(ipx, @"<NewExternalIPAddress>([^<]+)<").Groups[1].Value.Trim();
                    if (_s.UpnpPort != ext) { _s.UpnpPort = ext; _s.Save(); }
                    bool cgnat = IPAddress.TryParse(ip, out var a) && IsPrivateOrCgnat(a);
                    Set(cgnat ? null : $"{ip}:{ext}", cgnat
                        ? L($"포트는 열었지만 공유기의 바깥 주소({ip})가 사설 · 통신사 공유 주소라 인터넷에서는 닿지 않습니다", $"The port is open, but the router's outside address ({ip}) is private / carrier-shared, so the internet can't reach it")
                        : L($"인터넷에서 {ip}:{ext} 로 닿습니다", $"Reachable from the internet at {ip}:{ext}"));
                    return;
                }
                catch (Exception ex) { err = ex.Message; if (ex.Message.Contains("718")) break; }   // 718 = 다른 기기가 이미 씀 → 다음 포트
            }
        }
        Set(null, L("공유기가 포트 열기를 거절했습니다: ", "The router refused to open the port: ") + err);
    }

    static bool IsPrivateOrCgnat(IPAddress a)
    {
        var b = a.GetAddressBytes(); if (b.Length != 4) return false;
        return b[0] == 10 || b[0] == 192 && b[1] == 168 || b[0] == 172 && b[1] >= 16 && b[1] < 32 || b[0] == 100 && b[1] >= 64 && b[1] < 128 || b[0] == 0;
    }

    /// <summary>SSDP 로 공유기(IGD) 찾기 → 설명 XML 에서 WANIPConnection / WANPPPConnection 의 controlURL</summary>
    async Task Find(CancellationToken ct)
    {
        var locs = new HashSet<string>();
        using (var u = new UdpClient(AddressFamily.InterNetwork))
        {
            u.Client.Bind(new IPEndPoint(IPAddress.Any, 0));
            foreach (var st in new[] { "urn:schemas-upnp-org:device:InternetGatewayDevice:1", "urn:schemas-upnp-org:device:InternetGatewayDevice:2", "urn:schemas-upnp-org:service:WANIPConnection:1" })
            {
                var msg = Encoding.ASCII.GetBytes($"M-SEARCH * HTTP/1.1\r\nHOST: 239.255.255.250:1900\r\nMAN: \"ssdp:discover\"\r\nMX: 2\r\nST: {st}\r\n\r\n");
                try { await u.SendAsync(msg, msg.Length, new IPEndPoint(IPAddress.Parse("239.255.255.250"), 1900)); } catch { }
            }
            var until = DateTime.Now.AddSeconds(3);
            while (DateTime.Now < until && !ct.IsCancellationRequested)
            {
                var rt = u.ReceiveAsync(ct).AsTask();
                if (await Task.WhenAny(rt, Task.Delay(until - DateTime.Now, ct)) != rt) break;
                var m = Regex.Match(Encoding.ASCII.GetString(rt.Result.Buffer), @"(?im)^location:\s*(\S+)");
                if (m.Success) locs.Add(m.Groups[1].Value);
            }
        }
        foreach (var loc in locs)
        {
            try
            {
                var x = XDocument.Parse(await Http.GetStringAsync(loc, ct));
                XNamespace ns = x.Root.Name.Namespace;
                var svc = x.Descendants(ns + "service").FirstOrDefault(s => ((string)s.Element(ns + "serviceType") ?? "").Contains("WANIPConnection"))
                       ?? x.Descendants(ns + "service").FirstOrDefault(s => ((string)s.Element(ns + "serviceType") ?? "").Contains("WANPPPConnection"));
                if (svc == null) continue;
                string baseUrl = (string)x.Root.Element(ns + "URLBase") ?? loc;
                _ctrl = new Uri(new Uri(baseUrl), (string)svc.Element(ns + "controlURL")).ToString();
                _svc = (string)svc.Element(ns + "serviceType");
                // 공유기 쪽으로 나가는 이 PC 의 주소 (포트를 이 주소로 넘김)
                using var probe = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
                probe.Connect(new Uri(loc).Host, 1900);
                _myIp = ((IPEndPoint)probe.LocalEndPoint).Address.ToString();
                return;
            }
            catch { }
        }
    }

    async Task<string> Soap(string action, string args, CancellationToken ct)
    {
        string body = $"<?xml version=\"1.0\"?><s:Envelope xmlns:s=\"http://schemas.xmlsoap.org/soap/envelope/\" s:encodingStyle=\"http://schemas.xmlsoap.org/soap/encoding/\"><s:Body><u:{action} xmlns:u=\"{_svc}\">{args}</u:{action}></s:Body></s:Envelope>";
        var req = new HttpRequestMessage(HttpMethod.Post, _ctrl) { Content = new StringContent(body, Encoding.UTF8, "text/xml") };
        req.Headers.TryAddWithoutValidation("SOAPAction", $"\"{_svc}#{action}\"");
        using var res = await Http.SendAsync(req, ct);
        string t = await res.Content.ReadAsStringAsync(ct);
        if (!res.IsSuccessStatusCode)
        {
            string code = Regex.Match(t, @"<errorCode>(\d+)<").Groups[1].Value, desc = Regex.Match(t, @"<errorDescription>([^<]+)<").Groups[1].Value;
            throw new IOException($"{(int)res.StatusCode} {code} {desc}".Trim());
        }
        return t;
    }

    /// <summary>열어 둔 포트 닫기 (끄기 · 끝내기 · 제거할 때)</summary>
    public static async Task RemoveAsync(Settings s, CancellationToken ct)
    {
        if (s.UpnpPort <= 0) return;
        var u = new Upnp(s);
        await u.Find(ct);
        if (u._ctrl != null)
            try { await u.Soap("DeletePortMapping", $"<NewRemoteHost></NewRemoteHost><NewExternalPort>{s.UpnpPort}</NewExternalPort><NewProtocol>TCP</NewProtocol>", ct); } catch { }
        s.UpnpPort = 0; s.Save();
        Net.External = null;
    }

    static string L(string ko, string en) => System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ko" ? ko : en;
    public void Dispose() => Stop();
}
