using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;

namespace ShareNow;

/// <summary>맡아 둔 묶음 하나</summary>
public sealed class KeptItem
{
    public sealed class F { public string Path, Name; public long Size, M; }
    /// <summary>Xid 맡긴 쪽의 묶음 번호 · Out 전해 줄 때 쓰는 번호</summary>
    public string Xid, Out = Node.NewToken(12), FromId, FromName, ToId, ToName, Title, Note, Dir; public List<F> Files = new(); public List<string> Dirs = new(); public DateTime At = DateTime.UtcNow, Ended;
    /// <summary>wait 기다림 · sent 전해 줌 · old 기한이 지나 지움 · thrown 맡은 쪽에서 버림 (끝난 것은 맡긴 기기에 알리고 나면 목록에서 빠짐)</summary>
    public string State = "wait", Hold; public bool Started;
    public long Total => Files.Sum(f => f.Size);
    public string Label => Title ?? (Files.Count == 1 ? Files[0].Name.Split('/')[^1] : Net.T($"{Files.Count}개 파일", $"{Files.Count} files"));
}

/// <summary>
/// 맡기기 (1.12.0~): 보낼 기기와 받을 기기가 한꺼번에 켜져 있지 않아도 됨. 늘 켜 두는 다른 내 기기가 들고 있다가, 받을 기기가 켜지면 전해 주고 지움.
/// 셋이 서로 짝지은 사이일 때만 · 맡는 쪽이 켜 두었을 때만(Settings.Keep). 파일은 저장 폴더의 .passover-kept 안에 번호 이름으로 둠 (보낸 이름은 목록에만 적어, 이상한 이름이 폴더 밖으로 나갈 수 없음)
/// </summary>
public sealed class Keeper : IDisposable
{
    public const int Days = 7; public const long MaxBytes = 20L << 30, Spare = 2L << 30;
    public const string Folder = ".passover-kept";
    readonly Node _n; readonly string _file; readonly object _lock = new(); List<KeptItem> _l; Timer _t; int _busy; bool _again; readonly Dictionary<string, long> _next = new(); (string xid, CancellationTokenSource stop) _now;
    public event Action Changed;
    /// <summary>(맡긴 쪽) 맡긴 묶음의 소식: 묶음 번호 · 끝난 모양 · 받을 기기 이름 · 맡은 기기 이름</summary>
    public event Action<string, string, string, string> News;
    public Keeper(Node n, string dir) { _n = n; _file = Path.Combine(dir, "kept.json"); }

    List<KeptItem> Get() => _l ??= (JsonFile.Read(_file) as JsonArray)?.OfType<JsonObject>().Select(o => new KeptItem
    {
        Xid = (string)o["xid"], Out = (string)o["out"], FromId = (string)o["from"], FromName = (string)o["fromName"], ToId = (string)o["to"], ToName = (string)o["toName"], Title = (string)o["title"], Note = (string)o["note"], Dir = (string)o["dir"], State = (string)o["state"] ?? "wait", Hold = (string)o["hold"], Started = (bool?)o["started"] == true,
        At = Time(o["at"]), Ended = Time(o["ended"]), Dirs = (o["dirs"] as JsonArray)?.Select(x => (string)x).ToList() ?? new(),
        Files = (o["files"] as JsonArray)?.OfType<JsonObject>().Select(f => new KeptItem.F { Path = (string)f["p"], Name = (string)f["n"], Size = (long?)f["s"] ?? 0, M = (long?)f["m"] ?? 0 }).ToList() ?? new()
    }).Where(x => x.Xid != null && x.ToId != null && x.Dir != null).ToList() ?? new();
    static DateTime Time(JsonNode n) => (long?)n is long v and > 0 ? DateTimeOffset.FromUnixTimeMilliseconds(v).UtcDateTime : default;
    void Save()
    {
        lock (_lock) if (Get().Count == 0) foreach (var f in new[] { _file, _file + ".bak" }) try { File.Delete(f); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        else JsonFile.Write(_file, new JsonArray(Get().Select(x => (JsonNode)new JsonObject
        {
            ["xid"] = x.Xid, ["out"] = x.Out, ["from"] = x.FromId, ["fromName"] = x.FromName, ["to"] = x.ToId, ["toName"] = x.ToName, ["title"] = x.Title, ["note"] = x.Note, ["dir"] = x.Dir, ["state"] = x.State, ["hold"] = x.Hold, ["started"] = x.Started, ["at"] = Ledger.Ms(x.At), ["ended"] = x.Ended == default ? 0 : Ledger.Ms(x.Ended),
            ["dirs"] = new JsonArray(x.Dirs.Select(d => (JsonNode)d).ToArray()), ["files"] = new JsonArray(x.Files.Select(f => (JsonNode)new JsonObject { ["p"] = f.Path, ["n"] = f.Name, ["s"] = f.Size, ["m"] = f.M }).ToArray())
        }).ToArray()));
        Changed?.Invoke();
    }
    /// <summary>들고 있는 것 (전해 준 것은 뺌)</summary>
    public List<KeptItem> Items { get { lock (_lock) return Get().Where(x => x.State == "wait").ToList(); } }
    public bool Sending => Volatile.Read(ref _busy) == 1 && _now.xid != null;

    // ── 맡는 쪽: 받기 ──
    static string DirOf(Settings s, string from, string xid) => Path.Combine(s.SaveDir, Folder, Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(from + "|" + xid)))[..20]);
    /// <summary>묶음을 맡을 수 있는지 보고, 맡을 자리를 정함. 안 되면 까닭</summary>
    internal string Take(Incoming inc, string to)
    {
        var s = _n.S; var t = s.Trusted.FirstOrDefault(x => x.Id == to);
        if (!inc.Trusted || !s.Keep || inc.Xid == null) return Net.T("그 기기는 맡아 주지 않습니다 (그쪽의 '맡아 주기' 가 꺼져 있음)", "That device does not keep files for others (it is switched off there)");
        if (t == null || t.Id == inc.FromId) return Net.T("맡을 기기가 받을 기기와 짝지은 사이가 아닙니다", "The keeping device is not paired with the one that should receive it");
        long held; lock (_lock) held = Get().Where(x => x.State == "wait" && x.Xid != inc.Xid).Sum(x => x.Total);
        if (held + inc.Total > MaxBytes) return Net.T($"맡아 둘 수 있는 크기({Net.NiceSize(MaxBytes)})를 넘습니다", $"That is more than it keeps ({Net.NiceSize(MaxBytes)} in all)");
        string dir = DirOf(s, inc.FromId, inc.Xid);
        try { if (Net.DriveOf(s.SaveDir).AvailableFreeSpace < inc.Total + Spare) return Net.T("맡을 기기에 빈 공간이 모자랍니다", "The keeping device has too little free space"); } catch (Exception e) when (e is IOException or InvalidOperationException or ArgumentException) { }
        try { var d = Directory.CreateDirectory(Path.Combine(s.SaveDir, Folder)); if (OperatingSystem.IsWindows()) d.Attributes |= FileAttributes.Hidden; Directory.CreateDirectory(dir); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return e.Message; }
        inc.For = t; inc.BaseDir = dir; inc.KeptDirs = inc.Dirs; inc.Dirs = new(); int i = 0; foreach (var f in inc.Files) { f.Dir = ""; f.Name = $"{i++:000000}"; f.Exec = false; }
        return null;
    }
    /// <summary>다 받음: 목록에 올림 (끊겼다 이어 받은 것까지 장부에 모두 있음)</summary>
    internal void Put(Incoming inc)
    {
        lock (_lock)
        {
            Get().RemoveAll(x => x.Xid == inc.Xid && x.FromId == inc.FromId);
            var it = new KeptItem { Xid = inc.Xid, FromId = inc.FromId, FromName = inc.FromName, ToId = inc.For.Id, ToName = inc.For.Name, Title = inc.Bundle, Note = inc.Note, Dir = inc.BaseDir, Dirs = inc.KeptDirs ?? new() };
            foreach (var f in inc.Got.Files.Where(f => !f.Taken && Path.GetDirectoryName(f.Path) == inc.BaseDir)) { if (f.SrcM > 0) try { File.SetLastWriteTimeUtc(f.Path, DateTimeOffset.FromUnixTimeMilliseconds(f.SrcM).UtcDateTime); f.M = Ledger.MTime(f.Path); } catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { } it.Files.Add(new() { Path = f.Path, Name = f.Wire, Size = f.Size, M = f.M }); }
            Get().Add(it);
        }
        Save(); Kick();
    }
    void Drop(KeptItem x, string state)
    {
        lock (_lock) { if (x.State != "wait") return; x.State = state; x.Ended = DateTime.UtcNow; x.Files.Clear(); }
        try { if (Path.GetFileName(Path.GetDirectoryName(x.Dir)) == Folder && Directory.Exists(x.Dir)) { Directory.Delete(x.Dir, true); string up = Path.GetDirectoryName(x.Dir); if (!Directory.EnumerateFileSystemEntries(up).Any()) Directory.Delete(up); } } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        Save();
    }
    /// <summary>맡은 쪽 사람이 버림 (맡긴 기기에 알림)</summary>
    public void Throw(KeptItem x) { if (_now.xid == x.Xid) _now.stop?.Cancel(); Drop(x, "thrown"); Kick(); }

    // ── 맡는 쪽: 전해 주기 ──
    public void Start()
    {
        _t = new Timer(_ => Kick(), null, -1, -1); _n.Disc.Changed += Kick; _ = Task.Run(() => { Sweep(); Kick(); });
    }
    /// <summary>받다 말고 버려진 것을 사흘 뒤 치움 (목록에 없는 것만)</summary>
    void Sweep()
    {
        try
        {
            string root = Path.Combine(_n.S.SaveDir, Folder); if (!Directory.Exists(root)) return; HashSet<string> mine; lock (_lock) mine = Get().Select(x => x.Dir).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var d in new DirectoryInfo(root).GetDirectories()) if (!mine.Contains(d.FullName) && d.Name.Length == 20 && (DateTime.UtcNow - d.LastWriteTimeUtc).TotalDays > 3) d.Delete(true);
            if (!Directory.EnumerateFileSystemEntries(root).Any()) Directory.Delete(root);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
    public void Kick() => _ = Task.Run(Round);
    async Task Round()
    {
        if (_t == null || Interlocked.Exchange(ref _busy, 1) == 1) { _again = true; return; }
        try
        {
            do
            {
                _again = false; List<KeptItem> l; lock (_lock) l = Get().ToList(); try { _t.Change(l.Count > 0 ? 20_000 : -1, -1); } catch (ObjectDisposedException) { return; }   // 들고 있는 것이 없으면 깨어나지 않음
                foreach (var x in l)
                {
                    if (x.State == "wait" && (DateTime.UtcNow - x.At).TotalDays > Days) Drop(x, "old");
                    if (_next.TryGetValue(x.Xid, out long t) && Environment.TickCount64 < t) continue;
                    if (x.State == "wait") await Give(x); else await Tell(x);
                }
            } while (_again);
        }
        catch (Exception e) when (e is not OutOfMemoryException) { }
        finally { Volatile.Write(ref _busy, 0); if (_again) { _again = false; Kick(); } }
    }
    async Task<string> Way(string id) => (await Client.FindRoute(_n.S, id, _n.Disc.Peers.Where(p => p.Id == id).Select(p => p.BaseUrl), true, 2.5)) is { proven: true } w ? w.url : null;
    async Task Give(KeptItem x)
    {
        if (_n.S.Trusted.All(t => t.Id != x.ToId)) { Note(x, Net.T("짝이 끊긴 기기라 전해 줄 수 없습니다", "Can't be handed over: no longer paired")); return; }
        if (x.Files.Any(f => !File.Exists(f.Path))) { Drop(x, "thrown"); return; }
        if (await Way(x.ToId) is not { } url) { _next[x.Xid] = Environment.TickCount64 + 15_000; return; }
        using var stop = new CancellationTokenSource(); _now = (x.Xid, stop); Changed?.Invoke();
        try
        {
            var info = new SendInfo { Xid = x.Out, Title = x.Title, Note = x.Note, Dirs = x.Dirs, Via = x.FromName, Asked = () => { if (!x.Started) { x.Started = true; Save(); } } };
            await Client.Deliver(_n.S, url, x.ToId, x.Files.Select(f => f.Path).ToList(), x.Files.Select(f => f.Name).ToList(), info, null, null, stop.Token, x.Started, () => _n.Disc.Peers.FirstOrDefault(p => p.Id == x.ToId)?.BaseUrl);
            Drop(x, "sent"); _next.Remove(x.Xid); _again = true;
        }
        catch (Exception) when (stop.IsCancellationRequested) { }
        catch (Exception e) { bool net = Client.IsNetError(e); _next[x.Xid] = Environment.TickCount64 + (net ? 60_000 : 600_000); Note(x, net ? null : Client.Why(e)); }
        finally { _now = default; Changed?.Invoke(); }
    }
    void Note(KeptItem x, string t) { if (x.Hold == t) return; x.Hold = t; Save(); }
    /// <summary>끝난 소식을 맡긴 기기에 알리고 목록에서 뺌</summary>
    async Task Tell(KeptItem x)
    {
        bool over = (DateTime.UtcNow - x.Ended).TotalDays > Days || _n.S.Trusted.All(t => t.Id != x.FromId);
        if (!over && await Way(x.FromId) is { } url)
            try { using var t = new CancellationTokenSource(10_000); await Client.Post(_n.S, url, "/api/keep/news", x.FromId, new JsonObject { ["from"] = Client.From(_n.S), ["xid"] = x.Xid, ["state"] = x.State, ["to"] = x.ToName }, t.Token); over = true; } catch (InvalidOperationException) { over = true; } catch (Exception e) when (e is not OutOfMemoryException) { }
        if (over) { lock (_lock) Get().Remove(x); _next.Remove(x.Xid); Save(); } else _next[x.Xid] = Environment.TickCount64 + 30_000;
    }

    // ── 다른 기기가 부름 ──
    internal async Task Handle(string what, Req r, Res w, Func<Req, string, TrustedPeer> trusted)
    {
        var o = JsonNode.Parse(await r.TextAsync(1 << 18)) as JsonObject; var tp = trusted(r, (string)o?["from"]?["id"]);
        if (tp == null) { await w.Json(new JsonObject { ["ok"] = false, ["error"] = Net.T("짝지은 기기만 쓸 수 있습니다", "Paired devices only") }, 403); return; }
        string xid = (string)o["xid"]; KeptItem x; lock (_lock) x = Get().FirstOrDefault(k => k.Xid == xid && k.FromId == tp.Id);
        switch (what)
        {
            case "to":   // 물어본 기기 가운데 이쪽과도 짝지은 것만 (이쪽의 짝 목록을 내주지 않음)
                var ask = (o["ids"] as JsonArray)?.Take(200).Select(i => (string)i).ToHashSet() ?? new();
                await w.Json(new JsonObject { ["ok"] = true, ["ids"] = new JsonArray(_n.S.Keep ? _n.S.Trusted.Where(t => t.Id != tp.Id && ask.Contains(t.Id)).Select(t => (JsonNode)t.Id).ToArray() : Array.Empty<JsonNode>()) }); return;
            case "state": await w.Json(new JsonObject { ["ok"] = true, ["state"] = x?.State ?? "none", ["hold"] = x?.Hold }); return;
            case "back":
                if (x is { State: "wait" }) { if (_now.xid == x.Xid) _now.stop?.Cancel(); Drop(x, "back"); lock (_lock) Get().Remove(x); Save(); await w.Json(new JsonObject { ["ok"] = true, ["state"] = "back" }); return; }
                await w.Json(new JsonObject { ["ok"] = true, ["state"] = x?.State ?? "none" }); return;
            case "news": if (Node.GoodId(xid)) News?.Invoke(xid, (string)o["state"], Net.OneLine((string)o["to"], 60) ?? "?", tp.Name); await w.Json(new JsonObject { ["ok"] = true }); return;
        }
        await w.Json(new JsonObject { ["ok"] = false }, 404);
    }
    /// <summary>맡긴 것의 소식을 한 줄로</summary>
    public static string NewsText(string state, string to, string keeper) => state switch
    {
        "sent" => Net.T($"{keeper} 이(가) {to} 에 전해 줌", $"Handed over to {to} by {keeper}"), "old" => Net.T($"{to} 이(가) {Days}일 동안 켜지지 않아 {keeper} 이(가) 지움", $"{to} did not come on for {Days} days, so {keeper} deleted it"),
        _ => Net.T($"{keeper} 에서 버림 · {to} 에 가지 않음", $"Thrown away on {keeper} · did not reach {to}")
    };
    public void Dispose() { _n.Disc.Changed -= Kick; var t = _t; _t = null; t?.Dispose(); _now.stop?.Cancel(); }
}

public static partial class Client
{
    /// <summary>받을 기기가 꺼져 있을 때 맡아 줄 수 있는, 지금 켜진 짝지은 기기들</summary>
    public static async Task<List<(TrustedPeer peer, string url)>> Keepers(Settings s, string toId, IEnumerable<Peer> near, CancellationToken ct = default)
    {
        var l = near.Where(p => p.Id != toId && s.Trusted.Any(t => t.Id == p.Id)).Take(12).ToList();
        var r = await Task.WhenAll(l.Select(async p =>
        {
            try
            {
                var (info, ok) = await Check(s, p.BaseUrl, p.Id, TimeSpan.FromSeconds(2.5)); if (!ok || !CanDo(info, "keep")) return default;
                var o = await InTime(5, ct, c => Post(s, p.BaseUrl, "/api/keep/to", p.Id, new JsonObject { ["from"] = From(s), ["ids"] = new JsonArray((JsonNode)toId) }, c));
                return (o["ids"] as JsonArray)?.Any(x => (string)x == toId) == true ? (s.Trusted.First(t => t.Id == p.Id), p.BaseUrl) : default;
            }
            catch (Exception) when (!ct.IsCancellationRequested) { return default; }
        }));
        return r.Where(x => x.Item1 != null).ToList();
    }
    /// <summary>맡긴 것을 도로 물림. 답: back 물림 · sent 이미 전해 줌 · none 모름</summary>
    public static async Task<string> TakeKept(Settings s, string url, string keeperId, string xid, CancellationToken ct = default) => (string)(await InTime(15, ct, c => Post(s, url, "/api/keep/back", keeperId, new JsonObject { ["from"] = From(s), ["xid"] = xid }, c)))["state"];

    /// <summary>이미 있는 것을 뺀 보낼 목록 (설정을 켰고, 짝지은 기기고, 상대가 답할 줄 알 때). left = 뺀 개수. 알 수 없으면 그대로</summary>
    public static async Task<(List<string> files, List<string> names, int left)> LeaveOut(Settings s, string url, string peerId, List<string> files, List<string> names, SendInfo info, CancellationToken ct)
    {
        List<int> need; try { need = await Missing(s, url, peerId, files, names, null, ct); } catch (Exception e) when (!ct.IsCancellationRequested && IsNetError(e)) { need = null; }   // 닿지 않음: 보내기에서 까닭을 말하게 됨
        if (need == null) return (files, names, 0); info.Into = true; return (need.Select(i => files[i]).ToList(), need.Select(i => names != null && i < names.Count ? names[i] : null).ToList(), files.Count - need.Count);
    }
    /// <summary>상대에게 똑같이(내용까지) 있는 파일을 뺀 나머지의 번호. 상대가 옛 버전이거나 짝이 아니면 null (모두 보냄)</summary>
    public static async Task<List<int>> Missing(Settings s, string url, string peerId, IReadOnlyList<string> files, IReadOnlyList<string> names, Action<int, int> progress = null, CancellationToken ct = default)
    {
        if (s.Trusted.All(t => t.Id != peerId)) return null; var (info, ok) = await Check(s, url, peerId, TimeSpan.FromSeconds(8)); if (!ok || !CanDo(info, "same")) return null;
        var send = new List<int>(); var sizes = files.Select(f => { var i = new FileInfo(f); return i.Exists ? i.Length : throw SourceError.Gone(i.Name); }).ToList();
        for (int at = 0; at < files.Count;)
        {
            int n = Math.Min(1000, files.Count - at); progress?.Invoke(at, files.Count);
            var ask = new JsonObject { ["from"] = From(s), ["files"] = new JsonArray(Enumerable.Range(at, n).Select(i => (JsonNode)new JsonArray(names != null && i < names.Count && !string.IsNullOrEmpty(names[i]) ? names[i].Replace('\\', '/') : Path.GetFileName(files[i]), sizes[i])).ToArray()) };
            var o = await InTime(3600, ct, c => Post(s, url, "/api/same", peerId, ask, c)); int next = Math.Clamp((int?)o["next"] ?? 0, 0, n); if (next == 0) return null; var have = o["have"] as JsonObject;
            for (int i = 0; i < next; i++)
            {
                if (have?[i.ToString()] is not JsonArray h || h.Count == 0) { send.Add(at + i); continue; }
                string mine; try { mine = await Task.Run(async () => { await using var fs = new FileStream(files[at + i], FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20, FileOptions.SequentialScan); return Convert.ToHexStringLower(await SHA256.HashDataAsync(fs, ct)); }, ct); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { mine = null; }
                if (mine == null || h.All(x => (string)x != mine)) send.Add(at + i);
            }
            at += next;
        }
        return send;
    }
}
