using System.Net;
using System.Security.Cryptography;
using System.Text;

namespace ShareNow;

/// <summary>받기 서버의 문지기: 웹 페이지가 브라우저를 시켜 보내는 요청 · 이 PC 의 다른 프로그램이 묻는 것을 가려냄</summary>
public static class Guard
{
    /// <summary>
    /// 브라우저가 보낸 요청이면 이 서버가 내준 페이지에서 온 것만 받음. 아무 웹 사이트나 이 PC 의 PassOver 에 말을 걸어 PIN 을 읽거나 파일을 보낼 수 있었음.
    /// 다른 사이트의 링크를 눌러 여는 것(첫 화면 · 공유 링크)은 됨. PassOver 앱 · 명령줄은 Origin 을 보내지 않음
    /// </summary>
    public static bool OwnPage(Req r)
    {
        // 웹 사이트가 자기 이름을 이 PC 의 주소로 바꿔치기해 '같은 사이트' 인 척하는 것(DNS rebinding): 브라우저가 낯선 이름으로 부르면 거절
        if ((r.H("Origin") != null || r.H("User-Agent")?.Contains("Mozilla", StringComparison.OrdinalIgnoreCase) == true) && !HomeName(r.H("Host"))) return false;
        if (r.H("Origin") is { } o) return o.IndexOf("://") is 4 or 5 && o.StartsWith("http", StringComparison.OrdinalIgnoreCase) && o[(o.IndexOf("://") + 3)..].Equals(r.H("Host")?.Trim(), StringComparison.OrdinalIgnoreCase);
        return r.H("Sec-Fetch-Site") is null or "same-origin" or "none" || r.Method == "GET" && (r.Path is "/" or "/index.html" || r.Path.StartsWith("/s/"));
    }

    /// <summary>이 기기를 부르는 말로 볼 수 있는지: IP 주소 · localhost · 집 안에서만 통하는 이름 · 이 기기 이름 · Tailscale 이름</summary>
    public static bool HomeName(string host)
    {
        if (string.IsNullOrWhiteSpace(host) || !Uri.TryCreate("http://" + host.Trim(), UriKind.Absolute, out var u) || u.UserInfo.Length > 0) return false;
        string h = u.IdnHost.Trim('[', ']').TrimEnd('.').ToLowerInvariant();
        return IPAddress.TryParse(h, out _) || !h.Contains('.') || new[] { ".local", ".lan", ".home", ".internal", ".home.arpa", ".localhost", ".ts.net" }.Any(h.EndsWith);
    }
    /// <summary>JSON 을 받는 곳에는 JSON 이라고 적힌 것만 (웹 페이지가 미리 묻지 않고 보낼 수 있는 형식을 막음)</summary>
    public static bool IsJson(Req r) => r.H("Content-Type")?.Split(';')[0].Trim().Equals("application/json", StringComparison.OrdinalIgnoreCase) == true;

    // ── 짝 열쇠를 보내지 않고 짝지은 기기임을 보이기 (1.11.2~) ──
    //  /api/info 의 chal(받는 쪽이 준 말)을 짝 열쇠로 서명해 X-PassOver-Auth 로 보냄. 물은 주소에만, 30분쯤만 통함
    public const string AuthHeader = "X-PassOver-Auth";
    static readonly byte[] Secret = RandomNumberGenerator.GetBytes(32);
    static string ChalAt(long slot, IPAddress from) => slot + "-" + Convert.ToHexStringLower(HMACSHA256.HashData(Secret, Encoding.UTF8.GetBytes(slot + "|" + from)))[..32];
    static long Slot => DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 900;
    public static string Chal(IPAddress from) => ChalAt(Slot, from);
    static bool ChalOk(string c, IPAddress from) { long s = Slot; return Same(c, ChalAt(s, from)) || Same(c, ChalAt(s - 1, from)) || Same(c, ChalAt(s - 2, from)); }
    public static string Ticket(string key, string id, string chal) => id + ";" + chal + ";" + Sign(key, id, chal);
    static string Sign(string key, string id, string chal) => Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(key), Encoding.UTF8.GetBytes("passover-auth|" + chal + "|" + id)));
    /// <summary>표를 보낸 짝지은 기기 (표가 없거나 맞지 않으면 null)</summary>
    public static TrustedPeer Who(Req r, List<TrustedPeer> trusted)
    {
        var p = r.H(AuthHeader)?.Split(';'); if (p is not { Length: 3 } || r.Remote == null || !ChalOk(p[1], r.Remote)) return null;
        var t = trusted.FirstOrDefault(x => x.Id == p[0]); return t != null && Same(p[2], Sign(t.Key, t.Id, p[1])) ? t : null;
    }

    public const string LocalHeader = "X-PassOver-Local";
    /// <summary>같은 사용자의 명령줄만 읽을 수 있는 열쇠 (설정 폴더의 local.key). 이 PC 의 다른 사용자 · 웹 페이지는 /api/local 을 못 씀</summary>
    public static string LocalKey(string dir, bool make = false)
    {
        string f = Path.Combine(dir, "local.key");
        try { if (File.Exists(f) && File.ReadAllText(f).Trim() is { Length: >= 20 } k) return k; } catch { }
        if (!make) return null;
        string n = Node.NewToken(24);
        try { Directory.CreateDirectory(dir); File.WriteAllText(f, n); if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(f, UnixFileMode.UserRead | UnixFileMode.UserWrite); } catch { }
        return n;
    }
    public static bool Same(string a, string b) => a != null && b != null && CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(a), Encoding.UTF8.GetBytes(b));
}
