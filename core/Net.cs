using System.Text.Json.Nodes;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace ShareNow;

public static class Net
{
    /// <summary>창 언어가 영어인지 (앱 · 명령줄이 정함)</summary>
    public static bool En;
    public static string T(string ko, string en) => En ? en : ko;
    /// <summary>다른 기기가 보낸 짧은 글: 줄바꿈 · 제어 문자를 빼고 길이를 자름. 비면 null</summary>
    public static string OneLine(string t, int max) { t = t == null ? "" : new string(t.Select(c => char.IsControl(c) ? ' ' : c).ToArray()).Trim(); return t.Length == 0 ? null : t.Length > max ? t[..max].TrimEnd() : t; }
    public static string Clip(string t, int max) { t = t == null ? "" : new string(t.Replace("\r", "").Where(c => c == '\n' || !char.IsControl(c)).ToArray()).Trim(); return t.Length == 0 ? null : t.Length > max ? t[..max].TrimEnd() : t; }

    static readonly HashSet<string> Reserved = new(StringComparer.OrdinalIgnoreCase) { "CON", "PRN", "AUX", "NUL", "CONIN$", "CONOUT$", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9", "COM¹", "COM²", "COM³", "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9", "LPT¹", "LPT²", "LPT³" };
    /// <summary>Windows 가 장치로 여기는 이름 (CON · NUL.txt · COM1 …)</summary>
    public static bool IsReserved(string name) => Reserved.Contains(name.Split('.')[0].TrimEnd());

    /// <summary>이 기기의 LAN 주소들 (사설망 우선, Tailscale 100.64/10 포함, 루프백 · 링크 로컬 제외)</summary>
    public static List<IPAddress> LocalAddresses()
    {
        if (MiniHttp.LocalOnly) return new() { IPAddress.Loopback };
        var list = new List<(IPAddress ip, int rank)>();
        try
        {
            foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != OperationalStatus.Up || ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                string n = (ni.Name + " " + ni.Description).ToLowerInvariant();
                bool virt = n.Contains("vethernet") || n.Contains("virtualbox") || n.Contains("vmware") || n.Contains("hyper-v") || n.Contains("docker") || n.Contains("wsl");
                foreach (var ua in ni.GetIPProperties().UnicastAddresses)
                {
                    var ip = ua.Address;
                    if (ip.AddressFamily != AddressFamily.InterNetwork || IPAddress.IsLoopback(ip)) continue;
                    var b = ip.GetAddressBytes();
                    if (b[0] == 169 && b[1] == 254) continue;
                    bool gw = ni.GetIPProperties().GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any));
                    var bb = ip.GetAddressBytes();
                    bool home = bb[0] == 192 && bb[1] == 168 || bb[0] == 172 && bb[1] >= 16 && bb[1] < 32 || bb[0] == 10;
                    int rank = IsTailscale(ip) ? 3 : virt ? 4 : gw && home ? 0 : gw ? 1 : 2;
                    list.Add((ip, rank));
                }
            }
        }
        catch { }
        return list.OrderBy(x => x.rank).Select(x => x.ip).Distinct().ToList();
    }

    /// <summary>UPnP 로 연 바깥 주소 "IP:포트" (없으면 null)</summary>
    public static string External;
    /// <summary>다른 기기에 알려 줄 이 기기의 주소들: 같은 망 · Tailscale · (UPnP) 바깥 주소. "IP:포트"</summary>
    public static JsonArray MyAddrs(int port)
    {
        var a = new JsonArray();
        foreach (var ip in LocalAddresses().Take(6)) a.Add((JsonNode)HostPort(ip, port));
        if (External != null) a.Add((JsonNode)External);
        return a;
    }
    /// <summary>주소가 어떤 길인지: "" 같은 망 · "Tailscale" · "VPN" · "인터넷"</summary>
    public static string Via(string host)
    {
        if (!IPAddress.TryParse(host.Trim('[', ']'), out var ip)) return host.EndsWith(".ts.net") ? "Tailscale" : "VPN";
        if (IsTailscale(ip)) return "Tailscale";
        var b = ip.GetAddressBytes();
        if (b.Length != 4) return "";
        bool priv = b[0] is 10 or 127 || b[0] == 192 && b[1] == 168 || b[0] == 172 && b[1] >= 16 && b[1] < 32;
        return priv ? "" : "인터넷";
    }

    public static bool IsTailscale(IPAddress ip) { var b = ip.GetAddressBytes(); return b.Length == 4 && b[0] == 100 && b[1] >= 64 && b[1] < 128; }

    public static string OsName =>
        OperatingSystem.IsWindows() ? "windows" : OperatingSystem.IsAndroid() ? "android" : OperatingSystem.IsMacOS() ? "macos" : OperatingSystem.IsLinux() ? "linux" : "other";

    public static string HostPort(IPAddress ip, int port) => ip.AddressFamily == AddressFamily.InterNetworkV6 ? $"[{ip}]:{port}" : $"{ip}:{port}";

    /// <summary>"192.168.0.5", "pc.tailnet.ts.net:47290", "http://..." → 기본 URL</summary>
    public static string ToBaseUrl(string addr)
    {
        addr = addr.Trim().TrimEnd('/');
        if (addr.StartsWith("http://") || addr.StartsWith("https://")) return addr;
        bool hasPort = addr.StartsWith('[') ? addr.Contains("]:") : addr.Count(c => c == ':') == 1;
        return "http://" + (hasPort ? addr : (addr.Contains(':') && !addr.StartsWith('[') ? $"[{addr}]" : addr) + ":" + Settings.DefaultPort);
    }

    public static string NiceSize(long b) => b < 1024 ? b + " B" : b < 1 << 20 ? (b / 1024.0).ToString("0.#") + " KB" : b < 1L << 30 ? (b / 1048576.0).ToString("0.#") + " MB" : (b / 1073741824.0).ToString("0.##") + " GB";

    static readonly int MaxNameBytes = OperatingSystem.IsWindows() ? 540 : 230;
    /// <summary>받은 파일 이름: 경로 · 금지 문자 제거, 겹치면 (2) (3) …
    /// loose: 리눅스에서 받을 때 "회의 10:30.txt" · "CON" 처럼 Windows 만 못 쓰는 이름은 그대로 둠 (경로 구분 · 제어 문자는 언제나 뺌)</summary>
    public static string SafeName(string name, bool loose = false)
    {
        name = Path.GetFileName((name ?? "").Replace('\\', '/').Split('/').Last());
        if (loose) { name = new string(name.Select(c => char.IsControl(c) ? '_' : c).ToArray()); if (string.IsNullOrWhiteSpace(name) || name is "." or "..") name = "file"; return Shorten(name); }
        foreach (var c in Path.GetInvalidFileNameChars().Concat(new[] { '<', '>', ':', '"', '|', '?', '*' })) name = name.Replace(c, '_');
        name = name.Trim().TrimEnd('.', ' ');
        if (name.Length == 0 || name == "." || name == "..") name = "file";
        name = Shorten(name);
        if (IsReserved(name)) name = "_" + name;
        return name;
    }
    /// <summary>이 기기에서 누가 듣고 있는 포트인지. Windows 는 아무도 없는 포트에 이어 보는 데만 2초가 걸리므로 먼저 봄 (알 수 없으면 true)</summary>
    public static bool Listening(int port)
    {
        try { return System.Net.NetworkInformation.IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Any(e => e.Port == port); } catch (Exception) { return true; }
    }
    static string Shorten(string name)
    {
        // 너무 긴 이름: 확장자는 남기고 줄임. Linux · 폰은 글자가 아니라 바이트(255)로 재므로 한글은 80자쯤에서 막힘 (" (2)" · ".part" 가 붙을 자리도 남김)
        string e = Path.GetExtension(name); if (e.Length > 40) e = "";
        string stem = name[..(name.Length - e.Length)]; int cut = Math.Min(stem.Length, 180 - e.Length);
        while (cut > 1 && (System.Text.Encoding.UTF8.GetByteCount(stem.AsSpan(0, cut)) + System.Text.Encoding.UTF8.GetByteCount(e) > MaxNameBytes || char.IsHighSurrogate(stem[cut - 1]))) cut--;
        return cut < stem.Length ? stem[..cut].TrimEnd('.', ' ') + e : name;
    }

    /// <summary>보내는 쪽이 준 상대 경로("사진/2024/a.jpg")의 폴더 부분: 칸마다 SafeName, '..' · 빈 칸 버림, 16단계까지. 없으면 ""</summary>
    public static string SafeRelDir(string name, bool loose = false)
    {
        var parts = (name ?? "").Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries);
        var dirs = parts.Take(Math.Max(0, parts.Length - 1)).Select(x => loose ? x : x.Trim()).Where(x => x.Trim() is not ("" or "." or "..")).Select(x => SafeName(x, loose)).Take(16);
        return string.Join(Path.DirectorySeparatorChar, dirs);
    }

    /// <summary>같은 이름의 폴더가 이미 있으면 "이름 (2)" …</summary>
    public static string UniqueDir(string parent, string name)
    {
        string p = Path.Combine(parent, name);
        for (int i = 2; Directory.Exists(p) || File.Exists(p); i++) p = Path.Combine(parent, $"{name} ({i})");
        return Path.GetFileName(p);
    }

    /// <summary>그 폴더가 있는 저장 장치 (Linux · macOS 는 가장 안쪽 마운트)</summary>
    public static DriveInfo DriveOf(string dir)
    {
        dir = Path.GetFullPath(dir); if (OperatingSystem.IsWindows()) return new DriveInfo(Path.GetPathRoot(dir));
        return DriveInfo.GetDrives().Where(d => dir == d.Name || dir.StartsWith(d.Name.TrimEnd('/') + "/")).OrderByDescending(d => d.Name.Length).First();
    }

    /// <summary>남은 시간 "12초" · "3분 5초"</summary>
    public static string NiceEta(double sec, bool en) => sec < 0 || double.IsNaN(sec) || double.IsInfinity(sec) ? "" : sec < 60 ? (en ? $"{sec:0}s" : $"{sec:0}초") : sec < 3600 ? (en ? $"{(int)sec / 60}m {(int)sec % 60}s" : $"{(int)sec / 60}분 {(int)sec % 60}초") : (en ? $"{(int)sec / 3600}h {(int)sec % 3600 / 60}m" : $"{(int)sec / 3600}시간 {(int)sec % 3600 / 60}분");

    /// <summary>taken: 지금 저장하는 중이라 아직 디스크에는 없는 이름들</summary>
    public static string UniquePath(string dir, string name, HashSet<string> taken = null)
    {
        string p = Path.Combine(dir, name);
        string stem = Path.GetFileNameWithoutExtension(name), ext = Path.GetExtension(name);
        for (int i = 2; File.Exists(p) || File.Exists(p + ".part") || taken?.Contains(p) == true; i++) p = Path.Combine(dir, $"{stem} ({i}){ext}");
        return p;
    }
}
