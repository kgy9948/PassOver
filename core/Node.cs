using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json.Nodes;

namespace ShareNow;

public enum XferState { Asking, Receiving, Done, Rejected, Failed }

/// <summary>받는 묶음 (보내는 쪽의 /api/ask 하나)</summary>
public sealed class Incoming
{
    public string Token = Node.NewToken(16);
    public string FromId, FromName, FromOs;
    public IPAddress FromIp;
    public bool Trusted, Browser;
    public List<InFile> Files = new();
    public string Text;
    public XferState State;
    public long Total => Files.Sum(f => f.Size);
    public long Received => Files.Sum(f => f.Got);
    public DateTime Started = DateTime.Now;
    /// <summary>실제로 받기 시작한 때 (속도 · 남은 시간 계산)</summary>
    public DateTime RecvStarted;
    /// <summary>이 묶음을 저장할 폴더 (저장 폴더, 실험실 '보낸 기기별 폴더'면 그 아래 기기 이름)</summary>
    public string BaseDir;
    public double Speed => State == XferState.Receiving && RecvStarted != default && (DateTime.Now - RecvStarted).TotalSeconds > 0.5 ? Received / (DateTime.Now - RecvStarted).TotalSeconds : 0;
    public double EtaSec => Speed > 0 ? (Total - Received) / Speed : -1;
    public string Error;
    public string Title => Files.Count == 1 ? Files[0].Name : $"{Files.Count}개 파일";
}
public sealed class InFile { public string Name, Dir = ""; public long Size, Got; public string SavedPath; public bool Done; }

/// <summary>공유 링크 (QR · 링크로 받는 쪽은 브라우저만 있으면 됨)</summary>
public sealed class Share
{
    public string Token = Node.NewToken(10);
    public List<string> Files = new();
    public string Text;
    public DateTime Expires;
    public int Downloads;
    public string Title => Text != null && Files.Count == 0 ? "텍스트" : Files.Count == 1 ? Path.GetFileName(Files[0]) : $"{Files.Count}개 파일";
}

public sealed class TextMsg { public string FromId, FromName; public string Text; public bool Clip, Trusted; public DateTime Time = DateTime.Now; }

/// <summary>LAN 노드: HTTP 서버 + 찾기. PC 앱 · CLI · 데몬이 함께 씀</summary>
public sealed class Node : IDisposable
{
    public readonly Settings S;
    public readonly Discovery Disc;
    /// <summary>UPnP: 공유기에 받기 포트 열기 (Settings.Upnp 일 때)</summary>
    public readonly Upnp Upnp;
    MiniHttp _http;
    public int Port => _http?.Port ?? S.Port;
    readonly Dictionary<string, Incoming> _in = new();
    readonly Dictionary<string, Share> _shares = new();
    public readonly List<TextMsg> Inbox = new();
    readonly object _lock = new();

    /// <summary>모르는 기기에서 온 파일을 받을지 (UI · 콘솔이 정함). null 이면 거절</summary>
    public Func<Incoming, Task<bool>> Ask;
    /// <summary>false = 새 파일 · 글을 받지 않음 (받고 있던 것은 끝까지). 앱을 다시 켜면 다시 받음</summary>
    public volatile bool Receiving = true;
    public event Action<Incoming> InChanged;
    public event Action<TextMsg> TextReceived;
    public event Action<TrustedPeer> Paired;
    public event Action<string> Log;

    public Node(Settings s) { S = s; Disc = new Discovery(s); Upnp = new Upnp(s); }
    /// <summary>UPnP 켜기 · 끄기 (설정 저장)</summary>
    /// <summary>받을 폴더: 저장 폴더 (보낸 기기별 폴더면 그 아래 기기 이름)</summary>
    public string SaveDirFor(string root, string from) => S.SenderFolders ? Path.Combine(root, Net.SafeName(from ?? "device")) : root;
    public void SetUpnp(bool on) { S.Upnp = on; S.Save(); if (on) Upnp.Start(Port); else Upnp.Stop(); }

    public void Start()
    {
        _http = new MiniHttp(Handle);
        _http.Log += m => Log?.Invoke(m);
        int p = _http.Start(S.Port);
        Disc.Start(p);
        if (S.Upnp) Upnp.Start(p);
        Log?.Invoke($"PassOver {Settings.Version} · {S.Name} · 포트 {p}");
    }

    /// <summary>받는 포트 바꾸기: 그 번호를 정말 열 수 있을 때만 옮김 (못 열면 쓰던 번호 그대로)</summary>
    public bool Rebind(int port)
    {
        if (port == Port && _http != null) { S.Port = port; S.Save(); return true; }
        var h = new MiniHttp(Handle); h.Log += m => Log?.Invoke(m);
        try { if (h.Start(port) != port) { h.Dispose(); return false; } } catch { h.Dispose(); return false; }
        var old = _http; _http = h; S.Port = port; S.Save();
        Disc.SetPort(port); old?.Dispose();
        if (S.Upnp) { Upnp.Stop(); Upnp.Start(port); }
        Log?.Invoke("포트 " + port); return true;
    }

    public void Dispose() { if (S.Upnp) Upnp.Stop(); _http?.Dispose(); Disc.Dispose(); }

    public static string NewToken(int bytes) => Convert.ToBase64String(RandomNumberGenerator.GetBytes(bytes)).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    public IEnumerable<string> Urls(string path = "/") => Net.LocalAddresses().Select(ip => $"http://{Net.HostPort(ip, Port)}{path}");
    public string MainUrl(string path = "/") => Urls(path).FirstOrDefault() ?? $"http://127.0.0.1:{Port}{path}";

    // ── 공유 링크 ──
    public Share CreateShare(IEnumerable<string> files, string text, TimeSpan life)
    {
        var sh = new Share { Files = files?.Where(File.Exists).Select(Path.GetFullPath).ToList() ?? new(), Text = text, Expires = DateTime.Now + life };
        lock (_lock) _shares[sh.Token] = sh;
        return sh;
    }
    public List<Share> Shares { get { lock (_lock) { Prune(); return _shares.Values.ToList(); } } }
    public void StopShare(string token) { lock (_lock) _shares.Remove(token); }
    void Prune() { foreach (var k in _shares.Where(x => x.Value.Expires < DateTime.Now).Select(x => x.Key).ToList()) _shares.Remove(k); }
    Share GetShare(string t) { lock (_lock) { Prune(); return t != null && _shares.TryGetValue(t, out var s) ? s : null; } }

    public List<Incoming> Transfers { get { lock (_lock) return _in.Values.OrderByDescending(x => x.Started).ToList(); } }

    // ── PIN 짝짓기 (받는 쪽이 보여 주는 6자리, 10분) ──
    string _pin; DateTime _pinUntil; int _pinFails; DateTime _pinFailWindow;
    public string CurrentPin(bool renew = false)
    {
        lock (_lock)
        {
            if (renew || _pin == null || DateTime.Now > _pinUntil) { _pin = RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6"); _pinUntil = DateTime.Now.AddMinutes(10); }
            return _pin;
        }
    }

    TrustedPeer TrustedFrom(Req r, string id)
    {
        string key = r.H("X-ShareNow-Key");
        if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(key)) return null;
        var t = S.Trusted.FirstOrDefault(x => x.Id == id);
        return t != null && CryptographicOperations.FixedTimeEquals(System.Text.Encoding.UTF8.GetBytes(t.Key), System.Text.Encoding.UTF8.GetBytes(key)) ? t : null;
    }

    static string Web(string name)
    {
        using var s = typeof(Node).Assembly.GetManifestResourceStream("web/" + name);
        using var r = new StreamReader(s);
        return r.ReadToEnd();
    }
    static string _nodeHtml, _shareHtml;

    async Task Handle(Req r, Res w)
    {
        string p = r.Path;
        if (r.Method == "GET" && (p == "/" || p == "/index.html"))
        { await w.Html((_nodeHtml ??= Web("node.html")).Replace("{{NAME}}", WebUtility.HtmlEncode(S.Name))); return; }
        if (r.Method == "GET" && p == "/api/info")
        { await w.Json(new JsonObject { ["app"] = "ShareNow" /* 옛 이름 그대로: 옛 버전을 쓰는 기기와 주고받는 이름표 */, ["id"] = S.Id, ["name"] = S.Name, ["os"] = Net.OsName, ["ver"] = Settings.Version, ["port"] = Port, ["addrs"] = Net.MyAddrs(Port) }); return; }

        if (p.StartsWith("/s/"))
        {
            var parts = p[3..].Split('/', StringSplitOptions.RemoveEmptyEntries);
            var sh = GetShare(parts.ElementAtOrDefault(0));
            if (sh == null) { await w.Text(410, "이 공유 링크는 끝났습니다 · This share has ended."); return; }
            if (parts.Length == 1) { await w.Html((_shareHtml ??= Web("share.html")).Replace("{{NAME}}", WebUtility.HtmlEncode(S.Name))); return; }
            if (parts[1] == "info")
            {
                await w.Json(new JsonObject
                {
                    ["from"] = S.Name, ["text"] = sh.Text, ["expires"] = sh.Expires.ToUniversalTime().ToString("o"),
                    ["files"] = new JsonArray(sh.Files.Select((f, i) => (JsonNode)new JsonObject { ["i"] = i, ["name"] = Path.GetFileName(f), ["size"] = File.Exists(f) ? new FileInfo(f).Length : -1 }).ToArray())
                });
                return;
            }
            if (int.TryParse(parts[1], out int idx) && idx >= 0 && idx < sh.Files.Count && File.Exists(sh.Files[idx]))
            { sh.Downloads++; await w.File(sh.Files[idx], Path.GetFileName(sh.Files[idx])); return; }
            await w.Text(404, "not found"); return;
        }

        if (!Receiving && r.Method == "POST" && p is "/api/ask" or "/api/text")
        { await w.Json(new JsonObject { ["ok"] = false, ["error"] = "받는 쪽에서 받기를 꺼 두었습니다" }, 403); return; }
        if (r.Method == "POST" && p == "/api/ask") { await HandleAsk(r, w); return; }
        if (r.Method == "PUT" && p == "/api/upload") { await HandleUpload(r, w); return; }
        if (r.Method == "POST" && p == "/api/text")
        {
            var o = JsonNode.Parse(await r.TextAsync(1 << 20)) as JsonObject;
            string fid = (string)o?["from"]?["id"];
            var tp = TrustedFrom(r, fid);
            var m = new TextMsg { FromId = fid, FromName = tp?.Name ?? (string)o?["from"]?["name"] ?? r.Remote?.ToString(), Text = (string)o?["text"] ?? "", Clip = (bool?)o?["clip"] == true && tp != null && S.ClipSync, Trusted = tp != null };
            if (m.Text.Length == 0) { await w.Json(new JsonObject { ["ok"] = false }, 400); return; }
            lock (_lock) { Inbox.Insert(0, m); if (Inbox.Count > 200) Inbox.RemoveAt(Inbox.Count - 1); }
            TextReceived?.Invoke(m);
            await w.Json(new JsonObject { ["ok"] = true }); return;
        }
        if (r.Method == "POST" && p == "/api/pair")
        {
            var o = JsonNode.Parse(await r.TextAsync(1 << 16)) as JsonObject;
            string pin = (string)o?["pin"], id = (string)o?["from"]?["id"], name = (string)o?["from"]?["name"];
            bool ok;
            lock (_lock)
            {
                if (DateTime.Now > _pinFailWindow) { _pinFails = 0; _pinFailWindow = DateTime.Now.AddMinutes(10); }
                ok = _pinFails < 5 && _pin != null && DateTime.Now < _pinUntil && pin == _pin && !string.IsNullOrEmpty(id);
                if (!ok) _pinFails++; else _pin = null;
            }
            if (!ok) { await w.Json(new JsonObject { ["ok"] = false, ["error"] = "PIN 이 맞지 않습니다" }, 403); return; }
            string key = NewToken(24);
            var tp = new TrustedPeer(id, name ?? id, key, r.Remote?.ToString());
            S.Trusted.RemoveAll(x => x.Id == id); S.Trusted.Add(tp); S.Save();
            Paired?.Invoke(tp);
            await w.Json(new JsonObject { ["ok"] = true, ["key"] = key, ["id"] = S.Id, ["name"] = S.Name }); return;
        }
        // 이 기기 안에서만 (CLI ↔ 데몬)
        if (p.StartsWith("/api/local/"))
        {
            if (r.Remote == null || !IPAddress.IsLoopback(r.Remote)) { await w.Text(403, "local only"); return; }
            if (p == "/api/local/peers")
            {
                await w.Json(new JsonArray(Disc.Peers.Select(x => (JsonNode)new JsonObject { ["id"] = x.Id, ["name"] = x.Name, ["os"] = x.Os, ["addr"] = x.Addr, ["port"] = x.Port, ["manual"] = x.Manual }).ToArray()));
                return;
            }
            if (p == "/api/local/pin") { await w.Json(new JsonObject { ["pin"] = CurrentPin(r.Q("renew") == "1"), ["name"] = S.Name }); return; }
            if (p == "/api/local/reload") { var n = Settings.Load(); S.Trusted = n.Trusted; S.AutoAccept = n.AutoAccept; S.SaveDir = n.SaveDir; S.ClipSync = n.ClipSync; S.Labs = n.Labs; await w.Json(new JsonObject { ["ok"] = true }); return; }
        }
        await w.Text(404, "not found");
    }

    async Task HandleAsk(Req r, Res w)
    {
        var o = JsonNode.Parse(await r.TextAsync(1 << 20)) as JsonObject;
        var files = (o?["files"] as JsonArray)?.OfType<JsonObject>().ToList() ?? new();
        if (files.Count == 0 || files.Count > 5000) { await w.Json(new JsonObject { ["ok"] = false, ["error"] = "파일이 없습니다" }, 400); return; }
        string fid = (string)o["from"]?["id"];
        var tp = TrustedFrom(r, fid);
        var inc = new Incoming
        {
            FromId = fid, FromName = tp?.Name ?? (string)o["from"]?["name"] ?? r.Remote?.ToString(), FromOs = (string)o["from"]?["os"],
            FromIp = r.Remote, Trusted = tp != null, Browser = (bool?)o["from"]?["browser"] == true,
            Files = files.Select(f => new InFile { Name = Net.SafeName((string)f["name"]), Dir = Net.SafeRelDir((string)f["name"]), Size = Math.Max(0, (long?)f["size"] ?? 0) }).ToList()
        };
        // 저장 위치: 실험실 '보낸 기기별 폴더'면 저장 폴더\기기 이름
        inc.BaseDir = SaveDirFor(S.SaveDir, inc.FromName);
        lock (_lock) _in[inc.Token] = inc;
        InChanged?.Invoke(inc);
        bool ok = (inc.Trusted || S.AutoAccept) && !(S.AskSaveDir && Ask != null);   // '매번 저장 위치 묻기' 면 묻는 창에서 고름
        if (!ok && Ask != null)
        {
            var t = Ask(inc);
            ok = await Task.WhenAny(t, Task.Delay(TimeSpan.FromSeconds(90))) == t && t.Result;
        }
        if (!ok) { inc.State = XferState.Rejected; InChanged?.Invoke(inc); await w.Json(new JsonObject { ["ok"] = false, ["error"] = "받는 쪽에서 거절했습니다" }, 403); return; }
        try
        {
            var dir = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(inc.BaseDir ?? S.SaveDir)));
            if (dir.AvailableFreeSpace < inc.Total + (64 << 20)) { inc.State = XferState.Failed; inc.Error = "받는 쪽 저장 공간이 부족합니다"; InChanged?.Invoke(inc); await w.Json(new JsonObject { ["ok"] = false, ["error"] = inc.Error }, 413); return; }
        }
        catch { }
        // 폴더째 보낸 것: 맨 위 폴더 이름이 이미 있으면 "이름 (2)" 로 (기존 폴더에 섞이지 않게)
        // 단, 짝지은 기기가 끊긴 전송을 이어 보내는 것(resume)이면 같은 폴더에 이어 담음 (파일은 여전히 덮어쓰지 않음)
        if (!(inc.Trusted && (bool?)o["resume"] == true))
        try
        {
            foreach (var top in inc.Files.Where(f => f.Dir.Length > 0).Select(f => f.Dir.Split(Path.DirectorySeparatorChar)[0]).Distinct().ToList())
            {
                string nu = Net.UniqueDir(inc.BaseDir, top);
                if (nu != top) foreach (var f in inc.Files.Where(f => f.Dir == top || f.Dir.StartsWith(top + Path.DirectorySeparatorChar))) f.Dir = nu + f.Dir[top.Length..];
            }
        }
        catch { }
        inc.State = XferState.Receiving; inc.RecvStarted = DateTime.Now; InChanged?.Invoke(inc);
        await w.Json(new JsonObject { ["ok"] = true, ["token"] = inc.Token, ["stream"] = true });   // stream: 여러 파일을 요청 하나에 이어 받을 수 있음
    }

    /// <summary>
    /// 파일 받기. i = 첫 파일, n = 이어 붙인 파일 수 (1.7.0~ '이어 보내기': 작은 파일 여러 개를 요청 하나에 차례로 붙여 보냄 → 파일마다 연결을 새로 열지 않아 훨씬 빠름).
    /// 본문 = files[i..i+n-1] 의 바이트를 순서대로. 다 받은 파일은 하나씩 Done 이 됨
    /// </summary>
    async Task HandleUpload(Req r, Res w)
    {
        Incoming inc; lock (_lock) _in.TryGetValue(r.Q("t") ?? "", out inc);
        int n = int.TryParse(r.Q("n"), out var nn) ? nn : 1;
        if (inc == null || inc.State != XferState.Receiving || !int.TryParse(r.Q("i"), out int i) || i < 0 || n < 1 || i + n > inc.Files.Count || inc.Files.Skip(i).Take(n).Any(f => f.Done))
        { await w.Json(new JsonObject { ["ok"] = false, ["error"] = "잘못된 요청" }, 400); return; }
        long want = inc.Files.Skip(i).Take(n).Sum(f => f.Size);
        if (r.Length > want + 1 || (n > 1 && r.Length != want)) { await w.Json(new JsonObject { ["ok"] = false, ["error"] = "크기가 다릅니다" }, 400); return; }
        var buf = new byte[1 << 16]; var sw = System.Diagnostics.Stopwatch.StartNew(); long last = 0;
        for (int k = i; k < i + n; k++)
        {
            var f = inc.Files[k];
            string dir = Path.Combine(inc.BaseDir ?? S.SaveDir, f.Dir);
            string path, part;
            try { Directory.CreateDirectory(dir); lock (_lock) { path = Net.UniquePath(dir, f.Name); File.WriteAllBytes(path + ".part", Array.Empty<byte>()); } part = path + ".part"; }
            catch (Exception ex) { inc.Error = ex.Message; inc.State = XferState.Failed; InChanged?.Invoke(inc); if (!w.Sent) await w.Json(new JsonObject { ["ok"] = false, ["error"] = ex.Message }, 500); return; }
            try
            {
                await using (var fs = new FileStream(part, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16, true))
                {
                    // 이 파일 크기만큼만 읽음 (뒤는 다음 파일)
                    long left = f.Size;
                    while (left > 0)
                    {
                        int c = await r.Body.ReadAsync(buf.AsMemory(0, (int)Math.Min(buf.Length, left)));
                        if (c <= 0) break;
                        await fs.WriteAsync(buf.AsMemory(0, c)); f.Got += c; left -= c;
                        if (sw.ElapsedMilliseconds - last > 250) { last = sw.ElapsedMilliseconds; InChanged?.Invoke(inc); }
                    }
                    if (n == 1 && left == 0 && await r.Body.ReadAsync(buf.AsMemory(0, 1)) > 0) throw new InvalidDataException("크기 초과");
                }
                if (f.Got != f.Size) throw new IOException("전송이 끊겼습니다");
                File.Move(part, path);
                f.SavedPath = path; f.Done = true;
                if (inc.Files.All(x => x.Done)) inc.State = XferState.Done;
                if (n == 1 || k == i + n - 1 || sw.ElapsedMilliseconds - last > 250) { last = sw.ElapsedMilliseconds; InChanged?.Invoke(inc); }
            }
            catch (Exception ex)
            {
                try { File.Delete(part); } catch { }
                f.Got = 0; inc.Error = ex.Message; inc.State = XferState.Failed;
                InChanged?.Invoke(inc);
                if (!w.Sent) await w.Json(new JsonObject { ["ok"] = false, ["error"] = ex.Message, ["done"] = k - i }, 500);
                return;
            }
        }
        await w.Json(new JsonObject { ["ok"] = true, ["done"] = n });
    }

    public void Forget(Incoming inc) { lock (_lock) _in.Remove(inc.Token); }
}
