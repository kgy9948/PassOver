using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace ShareNow;

/// <summary>작은 json 파일 하나: 디스크까지 쓴 뒤 바꿔 끼우고, 바로 전 것을 .bak 으로 남김. 깨져 있으면 .bak 에서 읽음 (깨진 것은 .broken 으로)</summary>
public static class JsonFile
{
    static readonly object Gate = new();
    static readonly JsonSerializerOptions Wide = new() { WriteIndented = true };
    public static JsonNode Read(string path)
    {
        lock (Gate)
        {
            for (int i = 0; i < 4 && File.Exists(path); i++)
                try { return JsonNode.Parse(File.ReadAllText(path)) ?? throw new JsonException(); }
                catch (IOException) { Thread.Sleep(40); }   // 백신 · 다른 프로그램이 잠깐 붙잡음
                catch { try { File.Copy(path, path + ".broken", true); } catch { } break; }
            try { if (!File.Exists(path + ".bak")) return null; var n = JsonNode.Parse(File.ReadAllText(path + ".bak")); File.Copy(path + ".bak", path, true); return n; } catch { return null; }
        }
    }
    /// <summary>지운 내용이 예비 사본에 남지 않게 (기록 지우기)</summary>
    public static void DropCopies(string path) { lock (Gate) foreach (var x in new[] { ".bak", ".broken" }) try { File.Delete(path + x); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } }
    public static void Write(string path, JsonNode n, bool wide = false) => WriteText(path, wide ? n.ToJsonString(Wide) : n.ToJsonString());
    public static void WriteText(string path, string text)
    {
        lock (Gate)
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)); string tmp = path + "." + Environment.ProcessId + ".tmp";
            using (var f = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None)) { f.Write(new UTF8Encoding(false).GetBytes(text)); f.Flush(true); }
            if (!OperatingSystem.IsWindows()) try { File.SetUnixFileMode(tmp, UnixFileMode.UserRead | UnixFileMode.UserWrite); } catch { }
            for (int i = 0; ; i++)
                try { if (File.Exists(path)) File.Replace(tmp, path, path + ".bak"); else File.Move(tmp, path); break; }
                catch (Exception e) when (i < 5 && e is IOException or UnauthorizedAccessException) { Thread.Sleep(40); }
        }
        catch { }
    }
}

/// <summary>받은 묶음의 장부 (got.json): 어느 묶음의 어떤 파일을 어디에 저장했고, 열어 보았는지. '보낸 것 거두기' 와 '이어 받기' 에만 씀 (이레 뒤 지움)</summary>
public sealed class Ledger
{
    public sealed class GotFile { public string Path; public long Size, M; public bool Opened, Taken; /* 보낸 쪽이 적은 이름 · 원본이 바뀐 때 (이어 받을 때 이미 받은 것인지) */ public string Wire; public long SrcM; }
    public sealed class Got
    {
        public string Xid, Token, FromId, FromName, BaseDir; public bool Trusted; public DateTime At = DateTime.UtcNow;
        public List<GotFile> Files = new();
        /// <summary>폴더째 받을 때 겹쳐서 바뀐 맨 위 폴더 이름 (이어 받을 때 같은 폴더로)</summary>
        public Dictionary<string, string> Tops = new();
    }
    /// <summary>끊긴 파일의 받은 데까지 (parts.json, 사흘 뒤 지움)</summary>
    public sealed class Part { /* Xid 가 비면 이어 받을 수 없는 것: 받다가 앱이 꺼지면 다음에 켤 때 치움 */ public string FromId, Xid, Name, Final, File; public long Size, M; public DateTime At = DateTime.UtcNow; }

    readonly string _dir; readonly object _lock = new();
    List<Got> _got; List<Part> _parts;
    public Ledger(string dir) { _dir = dir; }
    string GotPath => Path.Combine(_dir, "got.json");
    string PartPath => Path.Combine(_dir, "parts.json");
    public static long Ms(DateTime utc) => new DateTimeOffset(utc).ToUnixTimeMilliseconds();
    static DateTime FromMs(long ms) => DateTimeOffset.FromUnixTimeMilliseconds(ms).UtcDateTime;
    public static long MTime(string path) { try { return Ms(File.GetLastWriteTimeUtc(path)); } catch { return 0; } }

    void Load()
    {
        if (_got != null) return;
        _got = (JsonFile.Read(GotPath) as JsonArray)?.OfType<JsonObject>().Select(o => new Got
        {
            Xid = (string)o["xid"], Token = (string)o["t"], FromId = (string)o["from"], FromName = (string)o["name"], BaseDir = (string)o["dir"], Trusted = (bool?)o["trusted"] == true, At = FromMs((long?)o["at"] ?? 0),
            Files = (o["files"] as JsonArray)?.OfType<JsonObject>().Select(f => new GotFile { Path = (string)f["p"], Size = (long?)f["s"] ?? 0, M = (long?)f["m"] ?? 0, Opened = (bool?)f["o"] == true, Taken = (bool?)f["x"] == true, Wire = (string)f["n"], SrcM = (long?)f["sm"] ?? 0 }).ToList() ?? new(),
            Tops = (o["tops"] as JsonObject)?.ToDictionary(k => k.Key, k => (string)k.Value) ?? new()
        }).Where(g => g.Xid != null).ToList() ?? new();
        _parts = (JsonFile.Read(PartPath) as JsonArray)?.OfType<JsonObject>().Select(o => new Part { FromId = (string)o["from"], Xid = (string)o["xid"], Name = (string)o["n"], Final = (string)o["final"], File = (string)o["file"], Size = (long?)o["s"] ?? 0, M = (long?)o["m"] ?? 0, At = FromMs((long?)o["at"] ?? 0) }).Where(p => p.File != null).ToList() ?? new();
    }
    void SaveGot() => JsonFile.Write(GotPath, new JsonArray(_got.Select(g => (JsonNode)new JsonObject
    {
        ["xid"] = g.Xid, ["t"] = g.Token, ["from"] = g.FromId, ["name"] = g.FromName, ["dir"] = g.BaseDir, ["trusted"] = g.Trusted, ["at"] = Ms(g.At),
        ["files"] = new JsonArray(g.Files.Select(f => (JsonNode)new JsonObject { ["p"] = f.Path, ["s"] = f.Size, ["m"] = f.M, ["o"] = f.Opened, ["x"] = f.Taken, ["n"] = f.Wire, ["sm"] = f.SrcM }).ToArray()),
        ["tops"] = new JsonObject(g.Tops.Select(k => KeyValuePair.Create(k.Key, (JsonNode)k.Value)))
    }).ToArray()));
    void SaveParts() => JsonFile.Write(PartPath, new JsonArray(_parts.Select(p => (JsonNode)new JsonObject { ["from"] = p.FromId, ["xid"] = p.Xid, ["n"] = p.Name, ["final"] = p.Final, ["file"] = p.File, ["s"] = p.Size, ["m"] = p.M, ["at"] = Ms(p.At) }).ToArray()));

    /// <summary>켤 때 한 번: 이레 지난 장부와 사흘 지난 조각 파일을 치움 (장부에 적힌 조각만 지움)</summary>
    public void Clean()
    {
        lock (_lock)
        {
            if (!File.Exists(GotPath) && !File.Exists(PartPath)) return;
            Load();
            if (_got.RemoveAll(g => (DateTime.UtcNow - g.At).TotalDays > 7) > 0) SaveGot();
            var old = _parts.Where(p => !File.Exists(p.File) || (DateTime.UtcNow - p.At).TotalDays > 3 || string.IsNullOrEmpty(p.Xid) && (DateTime.UtcNow - File.GetLastWriteTimeUtc(p.File)).TotalMinutes > 2).ToList();
            foreach (var p in old) { Drop(p.File); _parts.Remove(p); }
            if (old.Count > 0) SaveParts();
        }
    }
    static void Drop(string f) { try { if (f.EndsWith(".part", StringComparison.Ordinal)) File.Delete(f); } catch { } }

    public Got Find(string xid, string fromId) { lock (_lock) { Load(); return xid == null ? null : _got.FirstOrDefault(g => g.Xid == xid && g.FromId == fromId); } }
    public Got Begin(Incoming inc)
    {
        lock (_lock)
        {
            Load();
            var g = _got.FirstOrDefault(x => x.Xid == inc.Xid && x.FromId == inc.FromId);
            if (g == null) { g = new Got { Xid = inc.Xid, FromId = inc.FromId, FromName = inc.FromName, BaseDir = inc.BaseDir, Trusted = inc.Trusted }; _got.Insert(0, g); if (_got.Count > 300) _got.RemoveRange(300, _got.Count - 300); }
            g.Token = inc.Token; g.At = DateTime.UtcNow; return g;
        }
    }
    public void Save() { lock (_lock) { Load(); SaveGot(); } }
    /// <summary>파일 하나를 다 받음. 저장은 묶음이 끝날 때 한 번</summary>
    public void Add(Got g, InFile f) { if (g != null) lock (_lock) g.Files.Add(new GotFile { Path = f.SavedPath, Size = f.Size, M = MTime(f.SavedPath), Wire = f.Wire, SrcM = f.M }); }
    /// <summary>이 묶음에서 이미 다 받은 파일이면 저장한 곳을 알려 주는 함수 (파일이 많아도 빠르게 이름으로 찾음)</summary>
    public Func<InFile, HashSet<string>, string> Had(Got g)
    {
        ILookup<string, GotFile> by; lock (_lock) by = g?.Files.Where(x => x.Wire != null).ToLookup(x => x.Wire);
        return (f, used) => by?[f.Wire ?? ""].FirstOrDefault(x => !used.Contains(x.Path) && x.Size == f.Size && x.SrcM == f.M && (x.Taken || File.Exists(x.Path)))?.Path;
    }

    /// <summary>이 기기에서 열어 봄 → 보낸 쪽이 거둘 수 없음</summary>
    public void Opened(IEnumerable<string> paths)
    {
        var set = paths.ToHashSet(StringComparer.OrdinalIgnoreCase); bool ch = false;
        lock (_lock) { Load(); foreach (var f in _got.SelectMany(g => g.Files).Where(f => !f.Opened && set.Contains(f.Path))) { f.Opened = true; ch = true; } if (ch) SaveGot(); }
    }

    /// <summary>거두기. take 가 false 면 세기만. 저장한 그대로인 파일만 (연 것 · 바뀐 것 · 옮긴 것은 손대지 않음)</summary>
    public (int taken, int opened, int changed, int gone) Recall(Got g, bool take)
    {
        int taken = 0, opened = 0, changed = 0, gone = 0;
        lock (_lock)
        {
            foreach (var f in g.Files)
            {
                if (f.Taken) continue;
                var fi = new FileInfo(f.Path);
                if (!fi.Exists) { gone++; continue; }
                if (f.Opened) { opened++; continue; }
                if (fi.Length != f.Size || Ms(fi.LastWriteTimeUtc) != f.M) { changed++; continue; }
                if (take) try { fi.Delete(); f.Taken = true; } catch { opened++; continue; }   // 다른 프로그램이 쓰고 있음 = 열어 봄
                taken++;
            }
            if (take) { SaveGot(); foreach (var d in g.Files.Where(f => f.Taken).Select(f => Path.GetDirectoryName(f.Path)).Distinct().OrderByDescending(d => d.Length)) Tidy(d, g); }
        }
        return (taken, opened, changed, gone);
    }
    /// <summary>폴더째 받았던 것이 비었으면 그 빈 폴더도 치움 (이 묶음이 만든 폴더 안에서만)</summary>
    static void Tidy(string d, Got g)
    {
        try
        {
            foreach (var top in g.Tops.Values)
            {
                string root = Path.Combine(g.BaseDir, top);
                while (d != null && (d == root || d.StartsWith(root + Path.DirectorySeparatorChar)) && Directory.Exists(d) && !Directory.EnumerateFileSystemEntries(d).Any()) { Directory.Delete(d); d = Path.GetDirectoryName(d); }
            }
        }
        catch { }
    }

    // ── 끊긴 파일 ──
    public Part FindPart(string fromId, string xid, string name, long size, long m) { lock (_lock) { Load(); return xid == null || fromId == null ? null : _parts.FirstOrDefault(p => p.FromId == fromId && p.Xid == xid && p.Name == name && p.Size == size && p.M == m && File.Exists(p.File)); } }
    public void KeepPart(Part p) { lock (_lock) { Load(); _parts.RemoveAll(x => x.File == p.File); _parts.Add(p); SaveParts(); } }
    public void ForgetPart(Part p, bool delete) { if (p == null) return; lock (_lock) { Load(); if (_parts.RemoveAll(x => x.File == p.File) > 0) SaveParts(); if (delete) Drop(p.File); } }
    /// <summary>보낸 쪽이 취소함: 그 묶음의 조각을 지움</summary>
    public int DropParts(string fromId, string xid) { lock (_lock) { Load(); var l = _parts.Where(p => p.FromId == fromId && p.Xid == xid).ToList(); foreach (var p in l) { Drop(p.File); _parts.Remove(p); } if (l.Count > 0) SaveParts(); return l.Count; } }

    /// <summary>파일 앞 len 바이트의 끝 1 MB 확인값 (이어 보낼 자리가 정말 같은 내용인지)</summary>
    public static string TailHash(string file, long len)
    {
        using var fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        return TailHash(fs, len);
    }
    public static string TailHash(Stream fs, long len)
    {
        int n = (int)Math.Min(len, 1 << 20); fs.Position = len - n; var b = new byte[n]; fs.ReadExactly(b);
        return Convert.ToHexStringLower(SHA256.HashData(b));
    }
}

/// <summary>짝지은 열쇠를 정말 가진 기기인지: 임의의 글(nonce)을 열쇠로 서명해 답하게 함. 열쇠 자체는 보내지 않음</summary>
public static class Proof
{
    public static string Make(string key, string nonce, string id) => Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(key), Encoding.UTF8.GetBytes("passover-proof|" + nonce + "|" + id)));
    public static bool Same(string a, string b) => a != null && b != null && CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(a), Encoding.UTF8.GetBytes(b));
}
