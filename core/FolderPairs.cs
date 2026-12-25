using System.Security.Cryptography;
using System.Text.Json.Nodes;

namespace ShareNow;

/// <summary>다른 기기가 보낸 "폴더/파일" 경로를 믿지 않고 검사함. 고쳐 쓰지 않고, 조금이라도 이상하면 거절</summary>
public static class SafePath
{
    /// <summary>보관함 폴더 이름 (짝 폴더 안, 맞추기에서 빠짐)</summary>
    public const string Bin = ".passover-bin";
    static readonly char[] Bad = { '<', '>', ':', '"', '|', '?', '*', '\\' };

    /// <summary>어느 운영 체제에서도 쓸 수 있는 상대 경로인지 (구분은 "/")</summary>
    public static bool Ok(string rel)
    {
        if (string.IsNullOrEmpty(rel) || rel.Length > 1000) return false;
        var parts = rel.Split('/');
        if (parts.Length > 40) return false;
        foreach (var s in parts)
        {
            if (s.Length == 0 || s.Length > 200 || s is "." or ".." || s[^1] is '.' or ' ' || s[0] == ' ') return false;
            if (s.IndexOfAny(Bad) >= 0 || s.Any(char.IsControl) || Net.IsReserved(s)) return false;
            if (s.Equals(Bin, StringComparison.OrdinalIgnoreCase)) return false;
        }
        return true;
    }

    /// <summary>root 안의 실제 경로. 중간에 바로가기 폴더(심볼릭 링크 · 정션)가 있으면 밖으로 나갈 수 있으므로 거절</summary>
    public static string In(string root, string rel)
    {
        if (!Ok(rel)) throw new InvalidDataException(Net.T("쓸 수 없는 경로입니다", "That path cannot be used"));
        root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root)); string full = Path.GetFullPath(Path.Combine(root, rel.Replace('/', Path.DirectorySeparatorChar)));
        if (!full.StartsWith(root + Path.DirectorySeparatorChar, OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException(Net.T("쓸 수 없는 경로입니다", "That path cannot be used"));
        for (string d = full; d != null && d.Length > root.Length; d = Path.GetDirectoryName(d))
            if ((File.Exists(d) || Directory.Exists(d)) && (File.GetAttributes(d) & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException(Net.T("바로가기 폴더 안은 건드리지 않습니다", "Links inside the folder are left alone"));
        return full;
    }
}

public sealed class FolderPair
{
    public string Id, Name, Dir, PeerId, PeerName;
    /// <summary>wait: 내가 청하고 답을 기다림 · asked: 상대가 청함 (내가 폴더를 고르면 시작) · on: 짝</summary>
    public string State = "wait";
    public DateTime Last;      // 마지막으로 맞춘 때 (UTC, 없으면 default)
    public string LastNote;
}

public enum PairAct { Send, Get, Both, DelThere, DelHere }
public sealed class PairItem
{
    public string Path; public PairAct Act; public long Size; public bool On = true, New;
    /// <summary>지금 이쪽 · 저쪽 내용의 확인값 (없으면 null): 맞추는 사이에 바뀌었으면 건드리지 않으려고</summary>
    public string Mine, Theirs; public long MineM, TheirsM;
    public string Error; public bool Done;
}
public sealed class PairPlan
{
    public List<PairItem> Items = new();
    /// <summary>건너뛴 것 (경로, 왜)</summary>
    public List<(string path, string why)> Skipped = new();
    public int Same;
    public Dictionary<string, (long s, string h)> Base = new();
    internal string Url;
}

/// <summary>
/// 폴더 짝: 두 기기의 폴더를 같게. 마지막으로 맞춘 때(base)와 양쪽을 견줘 누가 바꿨는지 알아냄.
/// 규칙: 먼저 보여 주고 시킨 것만 함 · 지우기는 따로 켜야 함 · 지우거나 바꿔 낀 옛 파일은 그 폴더의 .passover-bin 으로 옮김 · 둘 다 바뀌었으면 둘 다 남김
/// </summary>
public sealed class FolderPairs
{
    public const int MaxFiles = 20000;
    readonly Node _n; readonly string _dir; readonly object _lock = new(); List<FolderPair> _list;
    readonly HashSet<string> _busy = new();
    public event Action Changed;
    /// <summary>다른 기기가 폴더 짝을 청함</summary>
    public event Action<FolderPair> Asked;
    /// <summary>상대가 맞추기를 끝냄 (이 폴더가 바뀜)</summary>
    public event Action<FolderPair, int> Synced;
    public FolderPairs(Node n, string dir) { _n = n; _dir = dir; }
    string FileOf => Path.Combine(_dir, "pairs.json");
    string BaseOf(string id) => Path.Combine(_dir, "pair-" + id + ".json");

    List<FolderPair> Get()
    {
        return _list ??= (JsonFile.Read(FileOf) as JsonArray)?.OfType<JsonObject>().Select(o => new FolderPair
        {
            Id = (string)o["id"], Name = (string)o["name"], Dir = (string)o["dir"], PeerId = (string)o["peer"], PeerName = (string)o["peerName"], State = (string)o["state"] ?? "on",
            Last = (long?)o["last"] is long l and > 0 ? DateTimeOffset.FromUnixTimeMilliseconds(l).UtcDateTime : default, LastNote = (string)o["note"]
        }).Where(p => GoodId(p.Id) && p.PeerId != null).ToList() ?? new();
    }
    static bool GoodId(string id) => id is { Length: >= 8 and <= 40 } && id.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');
    void Save()
    {
        JsonFile.Write(FileOf, new JsonArray(Get().Select(p => (JsonNode)new JsonObject { ["id"] = p.Id, ["name"] = p.Name, ["dir"] = p.Dir, ["peer"] = p.PeerId, ["peerName"] = p.PeerName, ["state"] = p.State, ["last"] = p.Last == default ? 0 : Ledger.Ms(p.Last), ["note"] = p.LastNote }).ToArray()));
        Changed?.Invoke();
    }
    public List<FolderPair> List { get { lock (_lock) return Get().ToList(); } }
    public void Reload() { lock (_lock) _list = null; Changed?.Invoke(); }
    /// <summary>짝에 붙이는 한 줄 (알아서 맞추기의 결과)</summary>
    public void Note(FolderPair p, string t) { lock (_lock) { if (Get().FirstOrDefault(x => x.Id == p.Id) is not { } q || q.LastNote == t) return; q.LastNote = t; Save(); } }
    /// <summary>사람이 보지 않을 때 해도 되는 것만 남김: 새 파일 · 한쪽만 바뀐 파일. 지우기 · 둘 다 바뀐 것은 빼고, 뺀 개수를 돌려줌</summary>
    public static int SafeOnly(PairPlan plan) { int left = 0; foreach (var i in plan.Items) { i.On = i.Act is PairAct.Send or PairAct.Get; if (!i.On) left++; } return left; }
    /// <summary>짝만 끊음. 파일은 양쪽 다 그대로</summary>
    public void Remove(string id) { lock (_lock) { Get().RemoveAll(p => p.Id == id); Save(); try { File.Delete(BaseOf(id)); } catch { } } }

    (Dictionary<string, (long s, string h)> b, Dictionary<string, (long s, long m, string h)> c) Load(string id)
    {
        var o = JsonFile.Read(BaseOf(id)) as JsonObject;
        var r = ((o?["base"] as JsonObject)?.ToDictionary(k => k.Key, k => ((long)k.Value[0], (string)k.Value[1])) ?? new(), (o?["seen"] as JsonObject)?.ToDictionary(k => k.Key, k => ((long)k.Value[0], (long)k.Value[1], (string)k.Value[2])) ?? new());
        lock (_touched) foreach (var t in _touched.Where(t => t.id == id)) r.Item2.Remove(t.rel);
        return r;
    }
    /// <summary>이번에 바꿔 낀 파일: 크기와 때가 우연히 같아도 확인값을 다시 셈</summary>
    readonly HashSet<(string id, string rel)> _touched = new();
    void Fresh(string id) { lock (_touched) _touched.RemoveWhere(t => t.id == id); }
    void Touch(string id, string rel) { lock (_touched) _touched.Add((id, rel)); }
    void Store(string id, Dictionary<string, (long s, string h)> b, Dictionary<string, (long s, long m, string h)> c) => JsonFile.Write(BaseOf(id), new JsonObject
    {
        ["base"] = new JsonObject(b.Select(k => KeyValuePair.Create(k.Key, (JsonNode)new JsonArray(k.Value.s, k.Value.h)))),
        ["seen"] = new JsonObject(c.Select(k => KeyValuePair.Create(k.Key, (JsonNode)new JsonArray(k.Value.s, k.Value.m, k.Value.h))))
    });

    // ───── 폴더 훑기 ─────
    sealed class Scan { public Dictionary<string, (long s, long m, string h)> Files = new(); public List<(string path, string why)> Skipped = new(); public List<string> SkipDirs = new(); }

    static bool Junk(string n) => n.EndsWith(".part", StringComparison.OrdinalIgnoreCase) || n.StartsWith("~$") || n.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase) || n.Equals("Thumbs.db", StringComparison.OrdinalIgnoreCase) || n == ".DS_Store";

    static Scan Look(string root, Dictionary<string, (long s, long m, string h)> seen, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) throw new DirectoryNotFoundException(Net.T("짝 폴더를 찾을 수 없습니다 (옮겼거나 드라이브를 뺐는지 확인하세요): ", "The paired folder was not found (moved, or its drive is unplugged?): ") + root);
        var sc = new Scan(); var lower = new Dictionary<string, string>();
        void Walk(DirectoryInfo d, string pre)
        {
            List<FileSystemInfo> kids;
            try { kids = d.EnumerateFileSystemInfos().ToList(); }
            catch (Exception ex) when (pre.Length > 0 && ex is UnauthorizedAccessException or IOException) { sc.SkipDirs.Add(pre); sc.Skipped.Add((pre, Net.T("폴더를 열 수 없음", "folder can't be opened"))); return; }
            foreach (var k in kids)
            {
                ct.ThrowIfCancellationRequested();
                bool dir = k is DirectoryInfo; string rel = pre + k.Name;
                if (dir ? k.Name.Equals(SafePath.Bin, StringComparison.OrdinalIgnoreCase) : Junk(k.Name)) continue;
                if ((k.Attributes & FileAttributes.ReparsePoint) != 0) { if (dir) sc.SkipDirs.Add(rel + "/"); sc.Skipped.Add((rel, Net.T("바로가기이거나 클라우드에만 있음", "a link, or only in the cloud"))); continue; }
                if (!SafePath.Ok(rel)) { if (dir) sc.SkipDirs.Add(rel + "/"); sc.Skipped.Add((rel, Net.T("다른 기기에서 쓸 수 없는 이름", "name not usable on other devices"))); continue; }
                if (dir) { Walk((DirectoryInfo)k, rel + "/"); continue; }
                if (sc.Files.Count >= MaxFiles) throw new InvalidOperationException(Net.T($"파일이 {MaxFiles}개를 넘는 폴더는 짝지을 수 없습니다", $"Folders with more than {MaxFiles} files can't be paired"));
                string key = rel.ToLowerInvariant();
                if (lower.TryGetValue(key, out var twin)) { sc.Files.Remove(twin); sc.Skipped.Add((rel, Net.T("대문자 · 소문자만 다른 이름이 둘", "two names that differ only in case"))); continue; }
                lower[key] = rel;
                try
                {
                    var f = (FileInfo)k; long s = f.Length, m = Ledger.Ms(f.LastWriteTimeUtc);
                    string h = seen.TryGetValue(rel, out var c) && c.s == s && c.m == m ? c.h : HashOf(f.FullName);
                    sc.Files[rel] = (s, m, h);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { sc.Skipped.Add((rel, Net.T("다른 프로그램이 쓰는 중이라 읽을 수 없음", "in use, can't be read"))); }
            }
        }
        Walk(new DirectoryInfo(root), "");
        return sc;
    }
    static string HashOf(string f) { using var fs = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20); return Convert.ToHexStringLower(SHA256.HashData(fs)); }

    // ───── 견주기 (순수 계산) ─────
    /// <summary>base 와 양쪽을 견줌. skip: 어느 한쪽이라도 읽지 못한 경로 (지워진 것으로 잘못 보지 않게 아예 뺌)</summary>
    public static PairPlan Compare(Dictionary<string, (long s, string h)> b, Dictionary<string, (long s, long m, string h)> mine, Dictionary<string, (long s, long m, string h)> theirs, Func<string, bool> skip)
    {
        var plan = new PairPlan();
        var lower = theirs.Keys.GroupBy(k => k.ToLowerInvariant()).ToDictionary(g => g.Key, g => g.First());
        var odd = new HashSet<string>();
        foreach (var k in mine.Keys) if (lower.TryGetValue(k.ToLowerInvariant(), out var t) && t != k) { odd.Add(k); odd.Add(t); plan.Skipped.Add((k, Net.T("두 기기에서 대문자 · 소문자가 다름", "upper/lower case differs between the devices"))); }
        foreach (var p in mine.Keys.Concat(theirs.Keys).Concat(b.Keys).Distinct().OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
        {
            if (skip(p) || odd.Contains(p)) { if (b.TryGetValue(p, out var keep)) plan.Base[p] = keep; continue; }
            bool hm = mine.TryGetValue(p, out var m), ht = theirs.TryGetValue(p, out var t), hb = b.TryGetValue(p, out var o);
            if (hm && ht && m.h == t.h) { plan.Same++; plan.Base[p] = (m.s, m.h); continue; }
            if (!hm && !ht) continue;
            if (hb) plan.Base[p] = o;   // 하지 않고 넘긴 것은 예전 기준을 그대로 (다음에도 다시 물음)
            PairAct act = hm && ht ? !hb ? PairAct.Both : m.h == o.h ? PairAct.Get : t.h == o.h ? PairAct.Send : PairAct.Both
                : hm ? hb && m.h == o.h ? PairAct.DelHere : PairAct.Send
                : hb && t.h == o.h ? PairAct.DelThere : PairAct.Get;
            plan.Items.Add(new PairItem { Path = p, Act = act, Size = act is PairAct.Get or PairAct.DelThere ? t.s : m.s, Mine = hm ? m.h : null, Theirs = ht ? t.h : null, MineM = m.m, TheirsM = t.m, New = !(hm && ht), On = act is not (PairAct.DelHere or PairAct.DelThere) });
        }
        return plan;
    }

    // ───── 내가 시작하는 쪽 ─────
    IDisposable Hold(string id)
    {
        lock (_busy) if (!_busy.Add(id)) throw new InvalidOperationException(Net.T("이 폴더 짝을 지금 맞추고 있습니다", "This pair is being matched right now"));
        return new Undo(() => { lock (_busy) _busy.Remove(id); });
    }
    sealed class Undo : IDisposable { Action _a; public Undo(Action a) { _a = a; } public void Dispose() { _a?.Invoke(); _a = null; } }
    public bool Busy { get { lock (_busy) return _busy.Count > 0; } }

    JsonObject Body(string pid) => new() { ["from"] = Client.From(_n.S), ["pid"] = pid };
    async Task<JsonObject> Post(string url, string peer, string what, JsonObject o, CancellationToken ct) => await Client.Post(_n.S, url, "/api/pf/" + what, peer, o, ct);

    /// <summary>폴더 짝 청하기: 상대가 자기 폴더를 고르면 시작됨</summary>
    public async Task<FolderPair> Invite(string dir, string name, string peerId, string peerName, string url, CancellationToken ct = default)
    {
        dir = Path.GetFullPath(dir);
        lock (_lock) foreach (var x in Get().Where(x => x.Dir != null)) if (Overlap(x.Dir, dir)) throw new InvalidOperationException(Net.T("이미 다른 짝에 들어 있는 폴더입니다: ", "That folder is already part of another pair: ") + x.Name);
        var p = new FolderPair { Id = Node.NewToken(12), Dir = dir, Name = Net.OneLine(name, 60) ?? Path.GetFileName(Path.TrimEndingDirectorySeparator(dir)), PeerId = peerId, PeerName = peerName };
        var o = Body(p.Id); o["name"] = p.Name; await Post(url, peerId, "ask", o, ct);
        lock (_lock) { Get().Add(p); Save(); }
        return p;
    }
    static bool Overlap(string a, string b) { a = Path.TrimEndingDirectorySeparator(Path.GetFullPath(a)) + Path.DirectorySeparatorChar; b = Path.TrimEndingDirectorySeparator(Path.GetFullPath(b)) + Path.DirectorySeparatorChar; return a.StartsWith(b, StringComparison.OrdinalIgnoreCase) || b.StartsWith(a, StringComparison.OrdinalIgnoreCase); }
    /// <summary>상대가 청한 짝을 받아들임: 이 기기의 폴더를 정함</summary>
    public void Accept(string id, string dir)
    {
        dir = Path.GetFullPath(dir); Directory.CreateDirectory(dir);
        lock (_lock)
        {
            var p = Get().First(x => x.Id == id);
            foreach (var x in Get().Where(x => x.Id != id && x.Dir != null)) if (Overlap(x.Dir, dir)) throw new InvalidOperationException(Net.T("이미 다른 짝에 들어 있는 폴더입니다: ", "That folder is already part of another pair: ") + x.Name);
            p.Dir = dir; p.State = "on"; Save();
        }
    }

    /// <summary>두 폴더를 견줘 할 일을 보여 줌. 아무것도 바꾸지 않음</summary>
    public async Task<PairPlan> Preview(FolderPair p, string url, CancellationToken ct = default)
    {
        using var hold = Hold(p.Id);
        var (b, seen) = Load(p.Id);
        var there = Post(url, p.PeerId, "list", Body(p.Id), ct);
        var mine = await Task.Run(() => Look(p.Dir, seen, ct), ct);
        Store(p.Id, b, mine.Files); Fresh(p.Id);
        var r = await there; var theirs = new Dictionary<string, (long s, long m, string h)>(); var skip = new HashSet<string>(mine.Skipped.Select(x => x.path)); var dirs = new List<string>(mine.SkipDirs); var why = new List<(string, string)>(mine.Skipped);
        foreach (var f in (r["files"] as JsonArray)?.OfType<JsonArray>() ?? Enumerable.Empty<JsonArray>())
        {
            string path = (string)f[0], h = (string)f[3];
            if (!SafePath.Ok(path) || !GoodHash(h)) { why.Add((Net.OneLine(path, 120) ?? "?", Net.T("쓸 수 없는 경로라 받지 않음", "unusable path, not taken"))); continue; }
            theirs[path] = ((long)f[1], (long)f[2], h);
        }
        foreach (var f in (r["skipped"] as JsonArray)?.OfType<JsonArray>() ?? Enumerable.Empty<JsonArray>()) { skip.Add((string)f[0]); why.Add(((string)f[0], (string)f[1])); }
        foreach (var f in r["skipDirs"] as JsonArray ?? new()) dirs.Add((string)f);
        var plan = Compare(b, mine.Files, theirs, x => skip.Contains(x) || dirs.Any(d => x.StartsWith(d, StringComparison.OrdinalIgnoreCase)));
        plan.Skipped.InsertRange(0, why); plan.Url = url;
        // 지금 똑같은 것은 '맞춘 상태' 로 양쪽에 적어 둠 (처음부터 같던 폴더에서도 다음에 누가 바꾸거나 지웠는지 알 수 있게). 파일은 건드리지 않음
        if (plan.Base.Count != b.Count || plan.Base.Any(x => !b.TryGetValue(x.Key, out var o) || o.h != x.Value.h)) { Store(p.Id, plan.Base, mine.Files); await Tell(p, plan, 0); }
        lock (_lock) { if (Get().FirstOrDefault(x => x.Id == p.Id) is { State: "wait" } w) { w.State = "on"; Save(); } }
        return plan;
    }
    static bool GoodHash(string h) => h is { Length: 64 } && h.All(char.IsAsciiHexDigitLower);

    /// <summary>고른 것(On)만 맞춤. 하나가 안 되어도 나머지는 계속</summary>
    public async Task<(int done, int failed)> Apply(FolderPair p, PairPlan plan, Action<int, int, string> progress = null, CancellationToken ct = default)
    {
        using var hold = Hold(p.Id); var todo = plan.Items.Where(x => x.On && !x.Done).ToList(); int k = 0, done = 0; string stamp = Stamp(); string who = Uri.EscapeDataString(_n.S.Id), pid = Uri.EscapeDataString(p.Id);
        async Task Send(string path, string mine, long m, string was)
        {
            string f = SafePath.In(p.Dir, path);
            await using var fs = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16, true);
            string h = Convert.ToHexStringLower(await SHA256.HashDataAsync(fs, ct)); if (h != mine) throw new IOException(Changed0);
            fs.Position = 0; var c = new StreamContent(fs, 1 << 16); await Client.Meet(_n.S, plan.Url, p.PeerId, ct);
            await Client.Call(Client.Req(_n.S, HttpMethod.Put, $"{plan.Url}/api/pf/put?who={who}&pid={pid}&p={Uri.EscapeDataString(path)}&h={h}&m={m}&was={was ?? ""}", p.PeerId, c), ct);
            plan.Base[path] = (fs.Length, h);
        }
        async Task Fetch(string path, string theirs, long m, string mine)
        {
            string tmp = TempIn(p.Dir);
            try
            {
                await Client.Meet(_n.S, plan.Url, p.PeerId, ct); using var res = await Client.Open(Client.Req(_n.S, HttpMethod.Get, $"{plan.Url}/api/pf/get?who={who}&pid={pid}&p={Uri.EscapeDataString(path)}", p.PeerId, null), ct);
                await using (var s = await res.Content.ReadAsStreamAsync(ct)) if (await Take(s, tmp, ct) != theirs) throw new IOException(Changed0);
                long size = new FileInfo(tmp).Length; Touch(p.Id, path); Place(p.Dir, path, tmp, m, mine, stamp); plan.Base[path] = (size, theirs);
            }
            finally { try { File.Delete(tmp); } catch { } }
        }
        foreach (var it in todo)
        {
            ct.ThrowIfCancellationRequested(); progress?.Invoke(k++, todo.Count, it.Path);
            try
            {
                switch (it.Act)
                {
                    case PairAct.Send: await Send(it.Path, it.Mine, it.MineM, it.Theirs); break;
                    case PairAct.Get: await Fetch(it.Path, it.Theirs, it.TheirsM, it.Mine); break;
                    case PairAct.DelHere: ToBin(p.Dir, it.Path, it.Mine, stamp); plan.Base.Remove(it.Path); break;
                    case PairAct.DelThere: { var o = Body(p.Id); o["p"] = it.Path; o["was"] = it.Theirs; await Post(plan.Url, p.PeerId, "del", o, ct); plan.Base.Remove(it.Path); break; }
                    case PairAct.Both:
                        // 둘 다 남김: 저쪽 것을 "이름 (기기 이름).확장자" 로 받아 와 양쪽에 두고, 원래 이름은 이쪽 것으로. 저쪽의 옛 내용도 새 이름으로 남으니 사라지는 것이 없음
                        string alt = Beside(p.Dir, it.Path, p.PeerName);
                        await Get2(it.Path, alt, it.Theirs, it.TheirsM); await Send(alt, it.Theirs, it.TheirsM, null); await Send(it.Path, it.Mine, it.MineM, it.Theirs); break;
                }
                it.Done = true; done++;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { await Finish(); throw; }
            catch (Exception ex) { it.Error = ex.Message; }
        }
        await Finish();
        return (done, todo.Count - done);

        async Task Get2(string path, string alt, string theirs, long m)
        {
            string tmp = TempIn(p.Dir);
            try
            {
                await Client.Meet(_n.S, plan.Url, p.PeerId, ct); using var res = await Client.Open(Client.Req(_n.S, HttpMethod.Get, $"{plan.Url}/api/pf/get?who={who}&pid={pid}&p={Uri.EscapeDataString(path)}", p.PeerId, null), ct);
                await using (var s = await res.Content.ReadAsStreamAsync(ct)) if (await Take(s, tmp, ct) != theirs) throw new IOException(Changed0);
                Place(p.Dir, alt, tmp, m, null, stamp);
            }
            finally { try { File.Delete(tmp); } catch { } }
        }
        async Task Finish()
        {
            var (_, seen) = Load(p.Id); Store(p.Id, plan.Base, seen);
            lock (_lock) { if (Get().FirstOrDefault(x => x.Id == p.Id) is { } q) { q.Last = p.Last = DateTime.UtcNow; q.State = p.State = "on"; Save(); } }
            await Tell(p, plan, done);
        }
    }
    /// <summary>맞춘 상태를 상대에게도 적어 둠. 못 알려도 다음 견주기가 바로잡음</summary>
    async Task Tell(FolderPair p, PairPlan plan, int done)
    {
        var o = Body(p.Id); o["done"] = done; o["base"] = new JsonObject(plan.Base.Select(x => KeyValuePair.Create(x.Key, (JsonNode)new JsonArray(x.Value.s, x.Value.h))));
        try { using var t = new CancellationTokenSource(TimeSpan.FromSeconds(15)); await Post(plan.Url, p.PeerId, "done", o, t.Token); } catch { }
    }
    static string Changed0 => Net.T("그사이 바뀌어서 건드리지 않았습니다. 다시 살펴보세요", "It changed meanwhile, so it was left alone. Look again");
    static string Stamp() => DateTime.Now.ToString("yyyy-MM-dd HHmmss");

    static string Beside(string root, string rel, string who)
    {
        int cut = rel.LastIndexOf('/') + 1; string name = rel[cut..], ext = Path.GetExtension(name), stem = name[..(name.Length - ext.Length)], tag = Net.SafeName(who ?? "?"); if (stem.Length == 0) { stem = name; ext = ""; }
        if (stem.Length > 120) stem = stem[..120].TrimEnd('.', ' '); if (tag.Length > 40) tag = tag[..40].TrimEnd('.', ' ');
        for (int i = 1; ; i++) { string r = rel[..cut] + $"{stem} ({tag}{(i > 1 ? " " + i : "")}){ext}"; if (!File.Exists(SafePath.In(root, r))) return r; }
    }

    // ───── 파일 옮기기 (양쪽이 같이 씀) ─────
    static string BinRoot(string root)
    {
        string b = Path.Combine(root, SafePath.Bin);
        if (!Directory.Exists(b)) { var d = Directory.CreateDirectory(b); if (OperatingSystem.IsWindows()) try { d.Attributes |= FileAttributes.Hidden; } catch { } }
        else if ((File.GetAttributes(b) & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException(Net.T("보관함 폴더가 바로가기입니다", "The bin folder is a link"));
        return b;
    }
    static string TempIn(string root) => Path.Combine(BinRoot(root), "new-" + Node.NewToken(9) + ".part");
    static async Task<string> Take(Stream s, string tmp, CancellationToken ct)
    {
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256); var buf = new byte[1 << 17]; int n;
        await using var o = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16, true);
        while ((n = await s.ReadAsync(buf, ct)) > 0) { sha.AppendData(buf, 0, n); await o.WriteAsync(buf.AsMemory(0, n), ct); }
        return Convert.ToHexStringLower(sha.GetHashAndReset());
    }
    /// <summary>지금 파일이 was 그대로일 때만 보관함으로 옮김 (was 가 비면 파일이 없어야 함)</summary>
    static void ToBin(string root, string rel, string was, string stamp)
    {
        string f = SafePath.In(root, rel);
        if (string.IsNullOrEmpty(was)) { if (File.Exists(f) || Directory.Exists(f)) throw new IOException(Changed0); return; }
        if (!File.Exists(f) || HashOf(f) != was) throw new IOException(Changed0);
        string part = rel.Replace('/', Path.DirectorySeparatorChar), to = Path.Combine(BinRoot(root), stamp, part);
        for (int i = 2; File.Exists(to); i++) to = Path.Combine(BinRoot(root), $"{stamp} {i}", part);
        Directory.CreateDirectory(Path.GetDirectoryName(to));
        File.Move(f, to);
    }
    static void Place(string root, string rel, string tmp, long m, string was, string stamp)
    {
        string f = SafePath.In(root, rel); ToBin(root, rel, was, stamp);
        Directory.CreateDirectory(Path.GetDirectoryName(f)); File.Move(tmp, f);
        if (m > 0) try { File.SetLastWriteTimeUtc(f, DateTimeOffset.FromUnixTimeMilliseconds(m).UtcDateTime); } catch { }
    }
    /// <summary>보관함에 있는 크기 · 개수</summary>
    public static (int n, long size) BinSize(string root) { try { string b = Path.Combine(root, SafePath.Bin); if (!Directory.Exists(b)) return (0, 0); var l = new DirectoryInfo(b).EnumerateFiles("*", SearchOption.AllDirectories).Where(x => !x.Name.EndsWith(".part")).ToList(); return (l.Count, l.Sum(x => x.Length)); } catch { return (0, 0); } }

    // ───── 상대가 부른 쪽 (짝지은 기기인지는 Node 가 이미 봄) ─────
    internal async Task Handle(string what, TrustedPeer who, JsonObject o, Req r, Res w)
    {
        string pid = o != null ? (string)o["pid"] : r.Q("pid"); FolderPair p; lock (_lock) p = Get().FirstOrDefault(x => x.Id == pid && x.PeerId == who.Id);
        Task Fail(int code, string msg) => w.Json(new JsonObject { ["ok"] = false, ["error"] = msg }, code);
        if (what == "ask" && o != null)
        {
            if (!GoodId(pid) || p != null) { await Fail(400, "bad id"); return; }
            lock (_lock)
            {
                if (Get().Any(x => x.Id == pid)) p = null;
                else { if (Get().Count(x => x.PeerId == who.Id && x.State == "asked") >= 5) Get().Remove(Get().First(x => x.PeerId == who.Id && x.State == "asked")); Get().Add(p = new FolderPair { Id = pid, Name = Net.OneLine((string)o["name"], 60) ?? "?", PeerId = who.Id, PeerName = who.Name, State = "asked" }); Save(); }
            }
            if (p == null) { await Fail(400, "bad id"); return; }
            Asked?.Invoke(p); await w.Json(new JsonObject { ["ok"] = true }); return;
        }
        if (p == null) { await Fail(404, Net.T("상대 기기에서 이 폴더 짝을 끊었습니다", "The other device no longer has this folder pair")); return; }
        if (p.State == "asked" || p.Dir == null) { await Fail(409, Net.T("상대 기기에서 아직 폴더를 고르지 않았습니다", "The other device has not chosen its folder yet")); return; }
        try
        {
            switch (what)
            {
                case "list" when o != null:
                {
                    using var hold = Hold(p.Id); var (b, seen) = Load(p.Id); var sc = await Task.Run(() => Look(p.Dir, seen, default)); Store(p.Id, b, sc.Files); Fresh(p.Id);
                    await w.Json(new JsonObject
                    {
                        ["ok"] = true, ["files"] = new JsonArray(sc.Files.Select(f => (JsonNode)new JsonArray(f.Key, f.Value.s, f.Value.m, f.Value.h)).ToArray()),
                        ["skipped"] = new JsonArray(sc.Skipped.Select(f => (JsonNode)new JsonArray(f.path, f.why)).ToArray()), ["skipDirs"] = new JsonArray(sc.SkipDirs.Select(d => (JsonNode)d).ToArray())
                    });
                    return;
                }
                case "get" when r.Method == "GET":
                {
                    string f = SafePath.In(p.Dir, r.Q("p")); if (!File.Exists(f)) { await Fail(404, Changed0); return; }
                    await w.File(f, Path.GetFileName(f)); return;
                }
                case "put" when r.Method == "PUT":
                {
                    string rel = r.Q("p"); SafePath.In(p.Dir, rel); if (!Directory.Exists(p.Dir)) throw new DirectoryNotFoundException(Net.T("짝 폴더를 찾을 수 없습니다", "The paired folder was not found"));
                    string tmp = TempIn(p.Dir);
                    try
                    {
                        if (await Take(r.Body, tmp, default) != r.Q("h")) { await Fail(400, Net.T("옮기는 중에 끊겼습니다", "The transfer was cut off")); return; }
                        Touch(p.Id, rel); Place(p.Dir, rel, tmp, long.TryParse(r.Q("m"), out var m) ? m : 0, r.Q("was"), Stamp());
                    }
                    finally { try { File.Delete(tmp); } catch { } }
                    await w.Json(new JsonObject { ["ok"] = true }); return;
                }
                case "del" when o != null:
                    if (string.IsNullOrEmpty((string)o["was"])) { await Fail(400, "was"); return; }
                    ToBin(p.Dir, (string)o["p"], (string)o["was"], Stamp()); await w.Json(new JsonObject { ["ok"] = true }); return;
                case "done" when o != null:
                {
                    var (_, seen) = Load(p.Id); var nb = new Dictionary<string, (long s, string h)>();
                    foreach (var k in o["base"] as JsonObject ?? new()) if (SafePath.Ok(k.Key) && k.Value is JsonArray a && GoodHash((string)a[1])) nb[k.Key] = ((long)a[0], (string)a[1]);
                    Store(p.Id, nb, seen); int n = (int?)o["done"] ?? 0;
                    if (n > 0) lock (_lock) { p.Last = DateTime.UtcNow; Save(); }
                    if (n > 0) Synced?.Invoke(p, n);
                    await w.Json(new JsonObject { ["ok"] = true }); return;
                }
            }
            await Fail(404, "not found");
        }
        catch (Exception ex) when (!w.Sent) { await Fail(409, ex.Message); }
    }
}
