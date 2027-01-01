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
    /// <summary>보낸 쪽이 붙인 묶음 이름 · 메모 (1.11.0~, 없으면 null)</summary>
    public string Bundle, Note;
    /// <summary>묶음 번호 (1.11.0~): 이어 받기 · 거두기에 씀</summary>
    public string Xid;
    /// <summary>받는 사람이 이번 저장 폴더를 직접 고름 → 받을 자리 규칙을 쓰지 않음</summary>
    public bool DirChosen;
    /// <summary>맡은 것: 나중에 전해 줄 짝지은 기기 (이 기기가 받은 것이 아님) · 대신 전해 준 기기 이름 (1.12.0~)</summary>
    public TrustedPeer For; public string Via; internal List<string> KeptDirs;
    /// <summary>짝짓지 않았는데 짝지은 기기와 이름이 같음: 묻는 창에서 알림</summary>
    public bool Lookalike;
    /// <summary>규칙이 정한 폴더를 쓸 수 없어 원래 저장 폴더에 받음</summary>
    public bool RuleMissed;
    /// <summary>빈 폴더 (받는 쪽에 만들 상대 경로)</summary>
    public List<string> Dirs = new();
    /// <summary>실패가 이 기기 탓 (공간 부족 · 폴더를 쓸 수 없음): 보내는 쪽이 다시 보내도 소용없음</summary>
    public bool Local;
    internal Ledger.Got Got; internal volatile bool Dropped; /* 같은 묶음을 다른 연결로 이어 받음 */ public volatile bool Replaced; internal int DoneCount, Open; internal long Last = Environment.TickCount64; internal readonly HashSet<Req> Live = new();
    public string Title => Bundle ?? (Files.Count == 1 ? Files[0].Name : Net.T($"{Files.Count}개 파일", $"{Files.Count} files"));
}
public sealed class InFile
{
    public string Name, Dir = ""; public long Size, Got; public string SavedPath; public bool Done;
    /// <summary>보낸 쪽이 적은 이름 그대로 · 원본이 바뀐 때 (이어 받을 때 같은 파일인지 보는 데)</summary>
    public string Wire; public long M;
    /// <summary>실행 권한이 있던 파일 (리눅스 · macOS 끼리, 짝지은 기기에서 온 것만)</summary>
    public bool Exec;
    /// <summary>받을 자리 규칙이 정한 폴더 · 이름 (없으면 null)</summary>
    public string RuleBase, RuleDir, RuleName;
    internal Ledger.Part Part; internal string DeltaOld; internal bool Busy;
}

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

public sealed class TextMsg { public string FromId, FromName; public string Text; public bool Clip, Trusted; public DateTime Time = DateTime.Now;
    /// <summary>상대의 함께 쓰는 클립보드에서 왔지만 여기서는 꺼 둠: 클립보드에 넣지 않고, 기록 · 알림 · 데몬 기록에 내용을 남기지 않음 (받은 글 목록에는 있음)</summary>
    public bool Quiet; }

/// <summary>LAN 노드: HTTP 서버 + 찾기. PC 앱 · CLI · 데몬이 함께 씀</summary>
public sealed partial class Node : IDisposable
{
    public readonly Settings S;
    public readonly Discovery Disc;
    /// <summary>UPnP: 공유기에 받기 포트 열기 (Settings.Upnp 일 때)</summary>
    public readonly Upnp Upnp;
    /// <summary>맡아 둔 것 · 맡긴 것의 소식</summary>
    public readonly Keeper Keeper;
    MiniHttp _http; Timer _watch; readonly object _watchLock = new();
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

    readonly string _dir; string LocalKey;
    public Node(Settings s, string dataDir = null) { S = s; _dir = dataDir ?? Settings.Dir; Disc = new Discovery(s); Upnp = new Upnp(s); Ledger = new Ledger(dataDir ?? Settings.Dir); Pairs = new FolderPairs(this, dataDir ?? Settings.Dir); Keeper = new Keeper(this, dataDir ?? Settings.Dir); Disc.Hide = () => Hiding; }
    /// <summary>UPnP 켜기 · 끄기 (설정 저장)</summary>
    /// <summary>받을 폴더: 저장 폴더 (보낸 기기별 폴더면 그 아래 기기 이름)</summary>
    public string SaveDirFor(string root, string from) => S.SenderFolders ? Path.Combine(root, Net.SafeName(from ?? "device")) : root;
    public void SetUpnp(bool on) { S.Upnp = on; S.Save(); if (on) Upnp.Start(Port); else Upnp.Stop(); }

    public void Start()
    {
        LocalKey = Guard.LocalKey(_dir, true);
        _http = new MiniHttp(Handle) { Locker = r => Tunnel.Answer(S, r) };
        _http.Log += m => Log?.Invoke(m);
        int p = _http.Start(S.Port);
        Disc.Start(p);
        if (S.Upnp) Upnp.Start(p);
        _ = Task.Run(Ledger.Clean); _watch = new Timer(_ => Watch(), null, -1, -1); Keeper.Start();
        Log?.Invoke($"PassOver {Settings.Version} · {S.Name} · {Net.T("포트", "port")} {p}");
    }

    /// <summary>받지 않고 주변 기기만 찾음 (이 기기에서 데몬이 이미 받고 있을 때의 리눅스 앱)</summary>
    public void LookOnly() => Disc.Start(S.Port);

    /// <summary>받는 포트 바꾸기: 그 번호를 정말 열 수 있을 때만 옮김 (못 열면 쓰던 번호 그대로)</summary>
    public bool Rebind(int port)
    {
        if (port == Port && _http != null) { S.Port = port; S.Save(); return true; }
        var h = new MiniHttp(Handle) { Locker = r => Tunnel.Answer(S, r) }; h.Log += m => Log?.Invoke(m);
        try { if (h.Start(port) != port) { h.Dispose(); return false; } } catch { h.Dispose(); return false; }
        var old = _http; _http = h; S.Port = port; S.Save();
        Disc.SetPort(port); old?.Dispose();
        if (S.Upnp) { Upnp.Stop(); Upnp.Start(port); }
        Log?.Invoke(Net.T("포트 ", "port ") + port); return true;
    }

    public void Dispose() { Keeper.Dispose(); _watch?.Dispose(); if (S.Upnp) Upnp.Stop(); _http?.Dispose(); Disc.Dispose(); }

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

    /// <summary>PIN 을 띄워 두어 짝짓기를 기다리는 중</summary>
    bool PinOpen { get { lock (_lock) return _pin != null && DateTime.Now < _pinUntil; } }
    /// <summary>짝지은 기기에만 보이는 중. PIN 을 띄운 동안은 새로 짝지을 수 있게 모두에게 보임</summary>
    public bool Hiding => S.Hidden && !PinOpen;
    /// <summary>기기 번호로 쓸 수 있는 글 (다른 기기가 지어낸 이상한 번호를 받지 않음)</summary>
    public static bool GoodId(string id) => id is { Length: > 0 and <= 64 } && id.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');

    TrustedPeer TrustedFrom(Req r, string id)
    {
        if (r.Peer != null) return r.Peer.Id == id ? S.Trusted.FirstOrDefault(x => x.Id == id && x.Key == r.Peer.Key) : null;
        if (r.H(Guard.AuthHeader) != null) return Guard.Who(r, S.Trusted) is { } who && who.Id == id ? who : null;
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
        if (!Guard.OwnPage(r)) { await w.Json(new JsonObject { ["ok"] = false, ["error"] = Net.T("다른 웹 사이트에서 온 요청은 받지 않습니다", "Requests from other web sites are refused") }, 403); return; }
        if (r.Method == "POST" && p.StartsWith("/api/") && !Guard.IsJson(r)) { await w.Json(new JsonObject { ["ok"] = false, ["error"] = "application/json" }, 415); return; }
        // 표가 있는데 맞지 않음 (이쪽이 다시 켜져 옛 말이 됨 · 짝이 끊김): 모르는 기기로 다루지 않고, 다시 확인하게 함
        if (r.H(Guard.AuthHeader) != null && Guard.Who(r, S.Trusted) == null) { await w.Json(new JsonObject { ["ok"] = false, ["stale"] = true, ["error"] = Net.T("짝지은 기기인지 다시 확인해야 합니다", "Pairing has to be checked again") }, 401); return; }
        if (r.Method == "GET" && (p == "/" || p == "/index.html") && Hiding) { await w.Text(403, "이 기기는 짝지은 기기에서만 받습니다 · This device only receives from paired devices."); return; }
        if (r.Method == "GET" && (p == "/" || p == "/index.html"))
        { await w.Html((_nodeHtml ??= Web("node.html")).Replace("{{NAME}}", WebUtility.HtmlEncode(S.Name))); return; }
        if (r.Method == "GET" && p == "/api/info")
        {
            bool hid = Hiding; if (hid && S.Trusted.All(x => x.Id != r.Q("who"))) { await w.Json(new JsonObject { ["app"] = "ShareNow", ["hid"] = true, ["error"] = Net.T("짝지은 기기에만 보이는 기기입니다", "This device is visible to paired devices only") }, 403); return; }
            var info = new JsonObject { ["app"] = "ShareNow" /* 옛 이름 그대로: 옛 버전을 쓰는 기기와 주고받는 이름표 */, ["id"] = S.Id, ["name"] = hid ? "PassOver" : S.Name, ["os"] = Net.OsName, ["ver"] = Settings.Version, ["port"] = Port, ["addrs"] = Net.MyAddrs(Port), ["can"] = Can() };
            if (r.Q("n") is { Length: >= 16 and <= 64 } nonce && S.Trusted.FirstOrDefault(x => x.Id == r.Q("who")) is { } asker) { info["proof"] = Proof.Make(asker.Key, nonce, S.Id); if (r.Remote != null) info["chal"] = Guard.Chal(r.Remote); }
            if (hid) info["hid"] = true;
            await w.Json(info); return;
        }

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
            JsonObject tooMuch() => new() { ["ok"] = false, ["error"] = Net.T("짝짓지 않은 기기에서는 글을 1 MB 까지, 10분에 30번까지 보낼 수 있습니다", "Unpaired devices can send up to 1 MB of text, 30 times in 10 minutes") };
            bool counted = Unknown(r); if (counted) { if (Hiding) { await w.Json(NoStrangers, 403); return; } if (!TextOk(r.Remote, r.Length)) { await w.Json(tooMuch(), 429); return; } }   // 읽어서 메모리에 올리기 전에
            var o = JsonNode.Parse(await r.TextAsync(8 << 20)) as JsonObject;
            string fid = (string)o?["from"]?["id"];
            var tp = TrustedFrom(r, fid); fid = tp != null ? fid : Stranger(fid);
            if (tp == null && Hiding) { await w.Json(NoStrangers, 403); return; }
            if (tp == null && !counted && !TextOk(r.Remote, r.Length)) { await w.Json(tooMuch(), 429); return; }
            var m = new TextMsg { FromId = fid, FromName = tp?.Name ?? Net.OneLine((string)o?["from"]?["name"], 60) ?? r.Remote?.ToString(), Text = (string)o?["text"] ?? "", Trusted = tp != null }; if ((bool?)o?["clip"] == true && tp != null) { m.Clip = S.ClipSync; m.Quiet = !m.Clip; }
            if (m.Text.Length == 0) { await w.Json(new JsonObject { ["ok"] = false }, 400); return; }
            lock (_lock) { Inbox.Insert(0, m); while (Inbox.Count > 200 || Inbox.Count > 1 && Inbox.Sum(x => (long)x.Text.Length) > 24 << 20) Inbox.RemoveAt(Inbox.Count - 1); }
            TextReceived?.Invoke(m);
            await w.Json(new JsonObject { ["ok"] = true }); return;
        }
        if (r.Method == "POST" && p == "/api/pair")
        {
            var o = JsonNode.Parse(await r.TextAsync(1 << 16)) as JsonObject;
            string pin = (string)o?["pin"], id = (string)o?["from"]?["id"], name = Net.OneLine((string)o?["from"]?["name"], 60);
            bool ok;
            lock (_lock)
            {
                if (DateTime.Now > _pinFailWindow) { _pinFails = 0; _pinFailWindow = DateTime.Now.AddMinutes(10); }
                ok = _pinFails < 5 && _pin != null && DateTime.Now < _pinUntil && pin == _pin && GoodId(id) && id != S.Id;
                if (!ok) _pinFails++; else _pin = null;
            }
            if (!ok) { await w.Json(new JsonObject { ["ok"] = false, ["error"] = "PIN 이 맞지 않습니다" }, 403); return; }
            string key = NewToken(24);
            int back = (int?)o["from"]?["port"] ?? Settings.DefaultPort;
            var tp = new TrustedPeer(id, name ?? id, key, r.Remote == null ? null : back is > 0 and < 65536 && back != Settings.DefaultPort ? Net.HostPort(r.Remote, back) : r.Remote.ToString());
            S.Trust(l => l.Where(x => x.Id != id).Append(tp));
            Paired?.Invoke(tp);
            await w.Json(new JsonObject { ["ok"] = true, ["key"] = key, ["id"] = S.Id, ["name"] = S.Name }); return;
        }
        if (r.Method == "POST" && p == "/api/pair2") { await HandlePair2(r, w); return; }
        // 이 기기 안에서만 (CLI ↔ 데몬)
        if (r.Method == "GET" && p.StartsWith("/api/local/"))
        {
            if (r.Remote == null || !IPAddress.IsLoopback(r.Remote) || !Guard.Same(r.H(Guard.LocalHeader), LocalKey)) { await w.Text(403, "local only"); return; }
            if (p == "/api/local/peers")
            {
                await w.Json(new JsonArray(Disc.Peers.Select(x => (JsonNode)new JsonObject { ["id"] = x.Id, ["name"] = x.Name, ["os"] = x.Os, ["addr"] = x.Addr, ["port"] = x.Port, ["manual"] = x.Manual }).ToArray()));
                return;
            }
            if (p == "/api/local/pin") { await w.Json(new JsonObject { ["pin"] = CurrentPin(r.Q("renew") == "1"), ["name"] = S.Name }); return; }
            if (p == "/api/local/throw") { var k = Keeper.Items.FirstOrDefault(x => x.Xid == r.Q("x")); if (k != null) Keeper.Throw(k); await w.Json(new JsonObject { ["ok"] = k != null }); return; }
            if (p == "/api/local/reload") { var n = Settings.Load(); S.Trusted = n.Trusted; S.Name = n.Name; S.ManualPeers = n.ManualPeers; S.AskSaveDir = n.AskSaveDir; S.GistToken = n.GistToken; S.Lang = n.Lang; Disc.Refresh(); S.AutoAccept = n.AutoAccept; S.SaveDir = n.SaveDir; S.ClipSync = n.ClipSync; S.Labs = n.Labs; S.Rules = n.Rules; S.AllowRecall = n.AllowRecall; S.Hidden = n.Hidden; S.Keep = n.Keep; S.SkipSame = n.SkipSame; Pairs.Reload(); Keeper.Kick(); await w.Json(new JsonObject { ["ok"] = true }); return; }
        }
        if (await HandleMore(r, w)) return;
        await w.Text(404, "not found");
    }

    async Task HandleAsk(Req r, Res w)
    {
        Task No(int code, string e) => w.Json(new JsonObject { ["ok"] = false, ["error"] = e }, code);
        if (Unknown(r))
        {
            if (Hiding) { await w.Json(NoStrangers, 403); return; }
            if (Refused(r.Remote)) { await No(429, Net.T("받는 쪽에서 거듭 거절해 잠시 묻지 않습니다. 10분 뒤에 다시 해 보세요", "They declined several times, so they are not asked again for a while. Try again in 10 minutes")); return; }
        }
        var o = JsonNode.Parse(await r.TextAsync(32 << 20)) as JsonObject;
        var files = (o?["files"] as JsonArray)?.OfType<JsonObject>().ToList() ?? new();
        if (files.Count == 0) { await No(400, Net.T("파일이 없습니다", "No files")); return; }
        if (files.Count > FolderList.Max) { await No(413, Net.T($"파일이 너무 많습니다 (한 번에 {FolderList.Max}개까지)", $"Too many files (up to {FolderList.Max} at once)")); return; }
        string fid = (string)o["from"]?["id"];
        var tp = TrustedFrom(r, fid); if (tp == null) { fid = Stranger(fid); if (Hiding) { await w.Json(NoStrangers, 403); return; } }
        var inc = new Incoming
        {
            FromId = fid, FromName = tp?.Name ?? Net.OneLine((string)o["from"]?["name"], 60) ?? r.Remote?.ToString(), FromOs = Net.OneLine((string)o["from"]?["os"], 20), Via = tp == null ? null : Net.OneLine((string)o["via"]?["name"], 60),
            FromIp = r.Remote, Trusted = tp != null, Browser = (bool?)o["from"]?["browser"] == true,
            Bundle = Net.OneLine((string)o["title"], 80), Note = Net.Clip((string)o["note"], 1000), Xid = Net.OneLine((string)o["xid"], 40),
            Files = files.Select(f => new InFile { Name = Net.SafeName((string)f["name"]), Dir = Net.SafeRelDir((string)f["name"]), Size = Math.Max(0, (long?)f["size"] ?? 0), Wire = (string)f["name"], M = (long?)f["m"] ?? 0, Exec = tp != null && (bool?)f["x"] == true }).ToList(),
            Dirs = (o["dirs"] as JsonArray)?.Take(FolderList.Max).Select(x => Net.SafeRelDir((string)x + "/x")).Where(x => x.Length > 0).ToList() ?? new()
        };
        if (tp == null) inc.Lookalike = S.Trusted.Any(t => string.Equals(t.Name?.Trim(), inc.FromName?.Trim(), StringComparison.CurrentCultureIgnoreCase));
        // 맡기는 것: 이 기기가 받는 것이 아니라 들고 있다가 전해 줌
        if (o["for"] is JsonObject fo) { string no = Keeper.Take(inc, (string)fo["id"]); if (no != null) { await No(409, no); return; } }
        if (inc.Via != null) inc.FromName = Net.T($"{inc.Via} ({tp.Name} 이 전해 줌)", $"{inc.Via} (handed over by {tp.Name})");
        // 짝지은 기기가 끊긴 묶음을 이어 보냄 (묶음 번호가 장부에 있음): 다시 묻지 않고, 그때 저장하던 폴더로
        bool resume = inc.Trusted && (bool?)o["resume"] == true;
        if (inc.Trusted && inc.Xid != null) await StopOld(inc);   // 이쪽은 아직 끊긴 줄 모르고 옛 연결로 받는 중일 수 있음
        inc.Got = resume ? Ledger.Find(inc.Xid, inc.FromId) : null;
        // 저장 위치: '보낸 기기별 폴더'면 저장 폴더\기기 이름
        if (inc.For == null)
        {
            inc.BaseDir = inc.Got?.BaseDir ?? SaveDirFor(S.SaveDir, inc.Via ?? inc.FromName);
            if (OperatingSystem.IsLinux()) KeepNames(inc, o);
            ApplyRules(inc);
        }
        lock (_lock)
        {
            if (!inc.Trusted && !S.AutoAccept && _in.Values.Count(x => x.State == XferState.Asking) >= 5) inc.State = XferState.Rejected;
            else { foreach (var k in _in.Where(x => x.Value.State > XferState.Receiving).OrderByDescending(x => x.Value.Started).Skip(50).Select(x => x.Key).ToList()) _in.Remove(k); _in[inc.Token] = inc; }
        }
        if (inc.State == XferState.Rejected) { await No(429, Net.T("받는 쪽에 답을 기다리는 묶음이 너무 많습니다", "Too many requests are waiting for an answer over there")); return; }
        InChanged?.Invoke(inc);
        bool ok = inc.Got != null || inc.For != null || (inc.Trusted || S.AutoAccept) && !(S.AskSaveDir && Ask != null);   // '매번 저장 위치 묻기' 면 묻는 창에서 고름
        if (!ok && Ask != null)
        {
            var t = Ask(inc); long until = Environment.TickCount64 + 90_000;
            while (!t.IsCompleted && Environment.TickCount64 < until && !r.Gone()) await Task.WhenAny(t, Task.Delay(400));
            if (!t.IsCompleted && r.Gone()) { inc.State = XferState.Failed; inc.Error = Net.T("보내는 쪽에서 취소했습니다", "The sender cancelled"); InChanged?.Invoke(inc); return; }
            ok = t.IsCompletedSuccessfully && t.Result;
        }
        if (!ok && Ask != null && !inc.Trusted) Declined(r.Remote);
        if (!ok) { inc.State = XferState.Rejected; InChanged?.Invoke(inc); await No(403, Net.T("받는 쪽에서 거절했습니다", "Declined over there")); return; }
        if (inc.DirChosen) foreach (var f in inc.Files) f.RuleBase = f.RuleDir = f.RuleName = null;
        // 끊겼던 파일: 받은 데까지 알려 줘서 그 뒤부터 이어 보내게 함
        var have = new JsonObject(); long kept = 0;
        if (inc.Trusted && inc.Xid != null)
        {
            var used = new HashSet<string>(); var had = Ledger.Had(inc.Got);
            for (int k = 0; k < inc.Files.Count; k++)
                if (had(inc.Files[k], used) is { } was) { used.Add(was); have[k.ToString()] = new JsonObject { ["d"] = true }; inc.Files[k].Done = true; inc.DoneCount++; kept += inc.Files[k].Got = inc.Files[k].Size; inc.Files[k].SavedPath = was; }
                else if (inc.Files[k].Size >= PartMin && Ledger.FindPart(inc.FromId, inc.Xid, inc.Files[k].Wire, inc.Files[k].Size, inc.Files[k].M) is { } part && used.Add(part.File))
                    try { long len = new FileInfo(part.File).Length; if (len > 0 && len <= part.Size) { have[k.ToString()] = new JsonObject { ["o"] = len, ["c"] = Ledger.TailHash(part.File, len) }; inc.Files[k].Part = part; kept += len; } } catch { }
        }
        try
        {
            if (Net.DriveOf(inc.BaseDir ?? S.SaveDir).AvailableFreeSpace < inc.Total - kept + (64 << 20)) { inc.State = XferState.Failed; inc.Local = true; inc.Error = Net.T("받는 쪽 저장 공간이 부족합니다", "Not enough space over there"); InChanged?.Invoke(inc); await No(413, inc.Error); return; }
        }
        catch { }
        // 폴더째 보낸 것: 맨 위 폴더 이름이 이미 있으면 "이름 (2)" 로 (기존 폴더에 섞이지 않게)
        // 단, 짝지은 기기가 끊긴 전송을 이어 보내는 것(resume)이면 같은 폴더에 이어 담음 (파일은 여전히 덮어쓰지 않음)
        var known = inc.Got?.Tops ?? new(); bool into = inc.Trusted && (bool?)o["into"] == true;   // 이미 있는 것은 빼고 온 것: 같은 이름의 폴더 안에 더함 (있는 파일은 덮어쓰지 않음)
        if (inc.Xid != null) inc.Got = Ledger.Begin(inc);
        if (!resume || known.Count > 0)
        try
        {
            string Top(string d) => d.Split(Path.DirectorySeparatorChar)[0]; string root = inc.Files.FirstOrDefault(f => f.Dir.Length > 0)?.RuleBase ?? inc.BaseDir; var map = new Dictionary<string, string>();
            foreach (var top in inc.Files.Where(f => f.Dir.Length > 0).Select(f => Top(f.Dir)).Concat(inc.Dirs.Select(Top)).Distinct()) { map[top] = known.TryGetValue(top, out var was) ? was : into && Directory.Exists(Path.Combine(root, top)) ? top : Net.UniqueDir(root, top); if (inc.Got != null) inc.Got.Tops[top] = map[top]; }
            foreach (var f in inc.Files.Where(f => f.Dir.Length > 0)) f.Dir = map[Top(f.Dir)] + f.Dir[Top(f.Dir).Length..];
            foreach (var d in inc.Dirs) try { Directory.CreateDirectory(Path.Combine(root, map[Top(d)] + d[Top(d).Length..])); } catch { }
        }
        catch { }
        inc.State = inc.DoneCount == inc.Files.Count ? XferState.Done : XferState.Receiving; inc.RecvStarted = DateTime.Now; inc.Last = Environment.TickCount64; InChanged?.Invoke(inc);
        if (inc.State == XferState.Receiving) lock (_watchLock) _watch?.Change(5000, 5000);
        if (inc.Got != null) Ledger.Save();
        var ans = new JsonObject { ["ok"] = true, ["token"] = inc.Token, ["stream"] = true, ["can"] = Can() };
        if (have.Count > 0) ans["have"] = have;
        await w.Json(ans);   // stream: 여러 파일을 요청 하나에 이어 받을 수 있음
    }

    /// <summary>리눅스: Windows 만 못 쓰는 이름을 그대로 둠. 저장할 곳이 그런 이름을 못 받는 디스크(USB 의 vfat · exfat, NTFS)면 안전한 이름으로</summary>
    void KeepNames(Incoming inc, JsonObject o)
    {
        var odd = inc.Files.Where(f => Net.SafeName(f.Wire, true) != f.Name || Net.SafeRelDir(f.Wire, true) != f.Dir).ToList(); var dirs = (o["dirs"] as JsonArray)?.Take(FolderList.Max).Select(x => Net.SafeRelDir((string)x + "/x", true)).Where(x => x.Length > 0).ToList() ?? new();
        if (odd.Count == 0 && dirs.SequenceEqual(inc.Dirs)) return;
        try { Directory.CreateDirectory(inc.BaseDir); string t = Path.Combine(inc.BaseDir, ".po:?\"" + NewToken(6)); File.WriteAllBytes(t, Array.Empty<byte>()); bool kept = File.Exists(t); File.Delete(t); if (!kept) return; } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return; }
        foreach (var f in odd) { f.Name = Net.SafeName(f.Wire, true); f.Dir = Net.SafeRelDir(f.Wire, true); } inc.Dirs = dirs;
    }

    /// <summary>같은 묶음을 옛 연결로 받고 있으면 끊고, 받은 데까지 적어 둘 때까지 기다림</summary>
    async Task StopOld(Incoming inc)
    {
        List<Incoming> old; lock (_lock) old = _in.Values.Where(x => x.Xid == inc.Xid && x.FromId == inc.FromId && x.State == XferState.Receiving).ToList();
        foreach (var x in old)
        {
            x.Replaced = true; Hang(x); for (int i = 0; i < 100 && x.Open > 0; i++) await Task.Delay(50);
            if (x.State == XferState.Receiving) { x.State = XferState.Failed; x.Error = Net.T("다른 연결로 이어 받음", "Continued over another connection"); InChanged?.Invoke(x); }
        }
    }
    static void Hang(Incoming x) { lock (x.Live) foreach (var r in x.Live) r.Abort(); }
    /// <summary>5초마다: 90초 동안 한 바이트도 안 온 연결은 끊고, 보내는 쪽이 말없이 사라진 묶음은 끝냄 ('받는 중' 이 영원히 남지 않게)</summary>
    void Watch()
    {
        try
        {
            List<Incoming> l; lock (_lock) l = _in.Values.Where(x => x.State == XferState.Receiving).ToList();
            if (l.Count == 0) { lock (_watchLock) { lock (_lock) if (_in.Values.Any(x => x.State == XferState.Receiving)) return; _watch?.Change(-1, -1); } return; }   // 받는 것이 없으면 깨어나지 않음 (배터리)
            foreach (var x in l)
            {
                long quiet = Environment.TickCount64 - Interlocked.Read(ref x.Last);
                if (x.Open > 0) { if (quiet > 90_000) Hang(x); }
                else if (quiet > (S.Lab("lab.delta") ? 1_800_000 : 120_000)) { x.State = XferState.Failed; x.Error = Net.T("보내는 쪽이 사라졌습니다", "The sender went away"); InChanged?.Invoke(x); }
            }
        }
        catch { }
    }

    /// <summary>오는 길에 끊김 (이 기기 탓이 아님) · 내용이 보낸 것과 다름</summary>
    sealed class Cut : IOException { public Cut(string m) : base(m) { } }
    sealed class Damaged : IOException { public Damaged(string m) : base(m) { } }
    async Task<int> Read(Req r, Incoming inc, Memory<byte> b)
    {
        int c; try { c = await r.Body.ReadAsync(b); } catch (Exception) { c = 0; }
        if (c <= 0) throw new Cut(inc.Dropped ? Net.T("보내는 쪽에서 취소했습니다", "The sender cancelled") : Net.T("전송이 끊겼습니다", "The transfer was cut off"));
        Interlocked.Exchange(ref inc.Last, Environment.TickCount64); return c;
    }

    /// <summary>
    /// 파일 받기. i = 첫 파일, n = 이어 붙인 파일 수 (1.7.0~ '이어 보내기': 작은 파일 여러 개를 요청 하나에 차례로 붙여 보냄 → 파일마다 연결을 새로 열지 않아 훨씬 빠름).
    /// 본문 = files[i..i+n-1] 의 바이트를 순서대로. s=1 이면 파일마다 뒤에 전체 내용의 SHA-256 (32바이트)이 붙고, 맞을 때만 제 이름으로 저장 (1.11.3~). 다 받은 파일은 하나씩 Done 이 됨
    /// </summary>
    async Task HandleUpload(Req r, Res w)
    {
        Task No(int code, string e) => w.Json(new JsonObject { ["ok"] = false, ["error"] = e }, code);
        Incoming inc; lock (_lock) _in.TryGetValue(r.Q("t") ?? "", out inc);
        int n = int.TryParse(r.Q("n"), out var nn) ? nn : 1; bool sum = r.Q("s") == "1"; string wrong = Net.T("잘못된 요청", "Bad request");
        if (inc == null || !int.TryParse(r.Q("i"), out int i) || i < 0 || n < 1 || n > inc.Files.Count || i + n > inc.Files.Count) { await No(400, wrong); return; }
        lock (inc.Live)
        {
            if (inc.State != XferState.Receiving || inc.Dropped || inc.Replaced || inc.Files.Skip(i).Take(n).Any(f => f.Done || f.Busy)) n = 0;
            else { for (int k = i; k < i + n; k++) inc.Files[k].Busy = true; inc.Live.Add(r); inc.Open++; inc.Last = Environment.TickCount64; }
        }
        if (n == 0) { await No(400, inc.State == XferState.Failed && inc.Error != null ? inc.Error : wrong); return; }
        try { await Receive(r, w, inc, i, n, sum, wrong); }
        finally { lock (inc.Live) { for (int k = i; k < i + n; k++) inc.Files[k].Busy = false; inc.Live.Remove(r); inc.Last = Environment.TickCount64; inc.Open--; } }
    }
    async Task Receive(Req r, Res w, Incoming inc, int i, int n, bool sum, string wrong)
    {
        Task No(int code, string e) => w.Json(new JsonObject { ["ok"] = false, ["error"] = e }, code);
        // 이어 받기: 앞에서 받아 둔 만큼(o)은 빼고 뒤만 옴
        long skip = long.TryParse(r.Q("o"), out var oo) ? oo : 0; var keep = n == 1 ? inc.Files[i].Part : null;
        if (skip != 0 && (skip < 0 || keep == null || new FileInfo(keep.File) is not { Exists: true } kf || kf.Length != skip)) { await No(400, wrong); return; }
        if (skip == 0 && keep != null) { Ledger.ForgetPart(keep, true); inc.Files[i].Part = null; keep = null; }
        long want = inc.Files.Skip(i).Take(n).Sum(f => f.Size) - skip + (sum ? 32L * n : 0);
        if (r.Length > want + 1 || ((n > 1 || sum) && r.Length != want)) { await No(400, Net.T("크기가 다릅니다", "The size differs")); return; }
        const int Big = 1 << 19; byte[] buf = new byte[1 << 17], other = null; var sw = System.Diagnostics.Stopwatch.StartNew(); long last = 0;
        // 작은 파일이 많을 때: 받는 것은 차례로, 저장은 여럿을 나란히 (파일 하나를 만드는 데 걸리는 시간이 받는 시간보다 훨씬 김)
        var saving = new List<Task>(); using var slots = new SemaphoreSlim(8, 8); Exception failed = null;
        async Task Settle() { try { await Task.WhenAll(saving); } catch (Exception e) { failed ??= e; } saving.Clear(); }
        for (int k = i; k < i + n; k++)
        {
            var f = inc.Files[k];
            if (n > 1 && f.Size <= Small)
            {
                try
                {
                    var b = new byte[f.Size]; for (int at = 0; at < b.Length;) at += await Read(r, inc, b.AsMemory(at));
                    if (sum) { for (int at = 0; at < 32;) at += await Read(r, inc, buf.AsMemory(at, 32 - at)); if (!System.Security.Cryptography.SHA256.HashData(b).AsSpan().SequenceEqual(buf.AsSpan(0, 32))) throw new Damaged(Net.T("받은 내용이 보낸 것과 달라 버렸습니다: ", "What arrived differs from what was sent, so it was discarded: ") + f.Name); }
                    await slots.WaitAsync(); saving.Add(Task.Run(async () => { try { await Store(inc, f, b); } catch (Exception e) { failed ??= e; } finally { slots.Release(); } }));
                    if (saving.Count > 64) saving.RemoveAll(t => t.IsCompleted);
                }
                catch (Exception ex) { failed ??= ex; }
                if (failed != null || k == i + n - 1) await Settle();
                if (failed != null) { Fail(failed); if (!w.Sent && failed is not Cut) await w.Json(new JsonObject { ["ok"] = false, ["error"] = failed.Message, ["bad"] = failed is Damaged }, failed is Damaged ? 409 : 500); return; }
                if (k == i + n - 1 || sw.ElapsedMilliseconds - last > 250) { last = sw.ElapsedMilliseconds; InChanged?.Invoke(inc); }
                continue;
            }
            await Settle(); if (failed != null) { Fail(failed); await No(500, failed.Message); return; }
            string path = null, part = null; Ledger.Part note = keep; FileStream made = null;
            try
            {
                if (keep != null) { path = keep.Final; part = keep.File; f.Got = skip; }
                else
                {
                    string dir = PlaceOf(inc, f, out string fname);
                    lock (_lock) { path = Net.UniquePath(dir, fname, _taken); made = new FileStream(part = path + ".part", FileMode.CreateNew, FileAccess.Write, FileShare.Read, 1 << 16, true); }
                    // 받는 도중에 이 앱이 꺼져도: 짝지은 기기의 큰 파일은 이어 받고, 그 밖의 조각은 다음에 켤 때 치우게 미리 적어 둠
                    if (f.Size >= PartMin) Ledger.KeepPart(note = new Ledger.Part { FromId = inc.FromId, Xid = inc.Trusted ? inc.Xid ?? "" : "", Name = f.Wire, Size = f.Size, M = f.M, Final = path, File = part });
                }
                using var sha = sum ? System.Security.Cryptography.IncrementalHash.CreateHash(System.Security.Cryptography.HashAlgorithmName.SHA256) : null;
                if (sum && skip > 0)
                    await using (var had = new FileStream(part, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 17, true))
                        for (int c; (c = await had.ReadAsync(buf)) > 0;) { sha.AppendData(buf, 0, c); Interlocked.Exchange(ref inc.Last, Environment.TickCount64); }
                await using (var fs = made ?? new FileStream(part, FileMode.Append, FileAccess.Write, FileShare.Read, 1 << 16, true))
                {
                    // 이 파일 크기만큼만 읽음 (뒤는 다음 파일)
                    // 받기 · 풀기와 쓰기 · 확인값 셈을 나란히: 칸 둘을 번갈아 씀
                    async Task Put(byte[] b, int n) { var w = fs.WriteAsync(b.AsMemory(0, n)); sha?.AppendData(b, 0, n); await w; f.Got += n; }
                    Task put = Task.CompletedTask; if (f.Size - f.Got > buf.Length && other == null) { buf = new byte[Big]; other = new byte[Big]; }
                    try
                    {
                        for (long left = f.Size - f.Got; left > 0;)
                        {
                            int want1 = (int)Math.Min(buf.Length, left), c = 0;
                            try { while (c < want1) c += await Read(r, inc, buf.AsMemory(c, want1 - c)); } catch (Cut) when (c > 0) { await put; put = Put(buf, c); throw; }   // 끊기기 전까지 온 것은 남김
                            await put; left -= c; if (left == 0) await Put(buf, c); else { var full = buf; int len1 = c; put = Task.Run(() => Put(full, len1)); (buf, other) = (other, buf); }
                            if (sw.ElapsedMilliseconds - last > 250) { last = sw.ElapsedMilliseconds; InChanged?.Invoke(inc); }
                        }
                    }
                    finally { await put; }
                    if (sum)
                    {
                        for (int at = 0; at < 32;) at += await Read(r, inc, buf.AsMemory(at, 32 - at));
                        if (!sha.GetHashAndReset().AsSpan().SequenceEqual(buf.AsSpan(0, 32))) throw new Damaged(Net.T("받은 내용이 보낸 것과 달라 버렸습니다: ", "What arrived differs from what was sent, so it was discarded: ") + f.Name);
                    }
                    else if (n == 1 && await r.Body.ReadAsync(buf.AsMemory(0, 1)) > 0) throw new Damaged(Net.T("크기가 다릅니다", "The size differs"));
                }
                if (new FileInfo(part).Length != f.Size) throw new IOException(Net.T("파일을 끝까지 쓰지 못했습니다", "The file could not be written completely"));
                MakeExec(f, part);
                lock (_lock) { if (File.Exists(path)) path = Net.UniquePath(Path.GetDirectoryName(path), Path.GetFileName(path)); File.Move(part, path); }
                if (note != null) Ledger.ForgetPart(note, false);
                Arrived(inc, f, path);
                if (n == 1 || k == i + n - 1 || sw.ElapsedMilliseconds - last > 250) { last = sw.ElapsedMilliseconds; InChanged?.Invoke(inc); }
            }
            catch (Exception ex)
            {
                made?.Dispose();
                // 짝지은 기기의 큰 파일은 끊겼을 때만 받은 데까지 남겨 두고 다음에 그 뒤부터 (사흘). 이 기기의 문제(공간 부족 등) · 내용이 다름 · 취소면 지움
                bool keepIt = ex is Cut && inc.Trusted && !inc.Dropped && inc.Xid != null && note != null && f.Got >= PartMin && f.Got < f.Size;
                if (!keepIt) { if (note != null) Ledger.ForgetPart(note, false); if (part != null) try { File.Delete(part); } catch { } }
                if (inc.Got != null) Ledger.Save();
                f.Got = 0; inc.Local = ex is not (Cut or Damaged); inc.Error = ex.Message; inc.State = XferState.Failed;
                InChanged?.Invoke(inc);
                if (!w.Sent && ex is not Cut) await w.Json(new JsonObject { ["ok"] = false, ["error"] = ex.Message, ["done"] = k - i, ["bad"] = ex is Damaged }, ex is Damaged ? 409 : 500);
                return;
            }
        }
        await w.Json(new JsonObject { ["ok"] = true, ["done"] = n });
        void Fail(Exception ex) { if (inc.Got != null) Ledger.Save(); inc.Local = ex is not (Cut or Damaged); inc.Error = ex.Message; inc.State = XferState.Failed; InChanged?.Invoke(inc); }
    }
    const int Small = 1 << 20; readonly HashSet<string> _taken = new(OperatingSystem.IsLinux() ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase);
    /// <summary>다 받은 작은 파일 하나를 저장. 이름은 잠깐 찜해 두어, 나란히 저장하는 다른 파일과 겹치지 않게</summary>
    async Task Store(Incoming inc, InFile f, byte[] b)
    {
        string dir = PlaceOf(inc, f, out string name), path, part = null;
        lock (_lock) { path = Net.UniquePath(dir, name, _taken); _taken.Add(path); }
        try
        {
            await using (var fs = new FileStream(part = path + ".part", FileMode.CreateNew, FileAccess.Write, FileShare.Read, 1, true)) await fs.WriteAsync(b);
            if (new FileInfo(part).Length != f.Size) throw new IOException(Net.T("파일을 끝까지 쓰지 못했습니다", "The file could not be written completely"));
            MakeExec(f, part);
            try { File.Move(part, path); } catch (IOException) when (File.Exists(path)) { lock (_lock) { string other = Net.UniquePath(dir, name, _taken); File.Move(part, other); _taken.Remove(path); path = other; } }   // 그사이 다른 프로그램이 같은 이름을 만듦
            Arrived(inc, f, path);
        }
        catch { if (part != null) try { File.Delete(part); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } throw; }
        finally { lock (_lock) _taken.Remove(path); }
    }
    static void MakeExec(InFile f, string part)
    {
        if (f.Exec && !OperatingSystem.IsWindows()) try { var m = File.GetUnixFileMode(part); File.SetUnixFileMode(part, m | (UnixFileMode)(((int)m & 0x124) >> 2)); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }   // 읽을 수 있는 사람에게만 실행 권한
    }
    void Arrived(Incoming inc, InFile f, string path)
    {
        f.Got = f.Size; f.SavedPath = path; f.Done = true; Ledger.Add(inc.Got, f);
        if (Interlocked.Increment(ref inc.DoneCount) == inc.Files.Count) { if (inc.For != null) Keeper.Put(inc); inc.State = XferState.Done; if (inc.Got != null) Ledger.Save(); }
    }

    public void Forget(Incoming inc) { lock (_lock) _in.Remove(inc.Token); }
}
