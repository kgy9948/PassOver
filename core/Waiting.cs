using System.Text.Json.Nodes;

namespace ShareNow;

/// <summary>켜지면 보낼 묶음. 파일은 복사해 두지 않고 있던 자리에 그대로 둠 (크기 · 바뀐 때만 적어 둠)</summary>
public sealed class WaitItem
{
    public sealed class F { public string Path, Name; public long Size, M; }
    public string Id = Node.NewToken(9), Xid = Node.NewToken(12), PeerId, PeerName, Title, Note, Text;
    public List<F> Files = new(); public List<string> Dirs = new();
    public DateTime At = DateTime.UtcNow;
    /// <summary>멈춘 까닭 (비면 기다리는 중): changed 원본이 바뀜 · gone 원본이 없어짐 · old 상대가 옛 버전 · no 상대가 거절 · fail 그 밖</summary>
    public string Hold = "", HoldText;
    /// <summary>한 번이라도 보내기 시작함 → 다음에는 이어서</summary>
    public bool Started;
    public long Total => Files.Sum(f => f.Size);
    public string Label => Title ?? (Files.Count == 1 ? Path.GetFileName(Files[0].Path) : Files.Count > 1 ? Net.T($"{Files.Count}개 파일", $"{Files.Count} files") : Net.OneLine(Text, 40) ?? "");

    /// <summary>원본을 살펴봄: 바뀐 것 · 없어진 것</summary>
    public (List<F> changed, List<F> gone) Look()
    {
        var c = new List<F>(); var g = new List<F>();
        foreach (var f in Files) { var fi = new FileInfo(f.Path); if (!fi.Exists) g.Add(f); else if (fi.Length != f.Size || Ledger.Ms(fi.LastWriteTimeUtc) != f.M) c.Add(f); }
        return (c, g);
    }
    /// <summary>지금 상태 그대로 받아들임: 바뀐 것은 새 내용으로, 없어진 것은 뺌. 남은 게 없으면 false</summary>
    public bool TakeAsIs()
    {
        Files.RemoveAll(f => !File.Exists(f.Path));
        foreach (var f in Files) { var fi = new FileInfo(f.Path); f.Size = fi.Length; f.M = Ledger.Ms(fi.LastWriteTimeUtc); }
        Hold = ""; HoldText = null; return Files.Count > 0 || !string.IsNullOrEmpty(Text);
    }
}

/// <summary>기다리는 묶음 목록 (waiting.json): 앱을 껐다 켜도 남음</summary>
public sealed class WaitList
{
    readonly string _file; readonly object _lock = new(); List<WaitItem> _items; public event Action Changed;
    public WaitList(string dir) { _file = Path.Combine(dir, "waiting.json"); }
    List<WaitItem> Get() => _items ??= (JsonFile.Read(_file) as JsonArray)?.OfType<JsonObject>().Select(o => new WaitItem
    {
        Id = (string)o["id"], Xid = (string)o["xid"], PeerId = (string)o["peer"], PeerName = (string)o["peerName"], Title = (string)o["title"], Note = (string)o["note"], Text = (string)o["text"],
        At = DateTimeOffset.FromUnixTimeMilliseconds((long?)o["at"] ?? 0).UtcDateTime, Hold = (string)o["hold"] ?? "", HoldText = (string)o["holdText"], Started = (bool?)o["started"] == true, Dirs = (o["dirs"] as JsonArray)?.Select(x => (string)x).ToList() ?? new(),
        Files = (o["files"] as JsonArray)?.OfType<JsonObject>().Select(f => new WaitItem.F { Path = (string)f["p"], Name = (string)f["n"], Size = (long?)f["s"] ?? 0, M = (long?)f["m"] ?? 0 }).Where(f => f.Path != null).ToList() ?? new()
    }).Where(x => x.Id != null && x.Xid != null && x.PeerId != null).ToList() ?? new();
    public List<WaitItem> Items { get { lock (_lock) return Get().ToList(); } }
    public void Save()
    {
        lock (_lock) JsonFile.Write(_file, new JsonArray(Get().Select(x => (JsonNode)new JsonObject
        {
            ["id"] = x.Id, ["xid"] = x.Xid, ["peer"] = x.PeerId, ["peerName"] = x.PeerName, ["title"] = x.Title, ["note"] = x.Note, ["text"] = x.Text, ["at"] = Ledger.Ms(x.At), ["hold"] = x.Hold, ["holdText"] = x.HoldText, ["started"] = x.Started, ["dirs"] = new JsonArray(x.Dirs.Select(d => (JsonNode)d).ToArray()),
            ["files"] = new JsonArray(x.Files.Select(f => (JsonNode)new JsonObject { ["p"] = f.Path, ["n"] = f.Name, ["s"] = f.Size, ["m"] = f.M }).ToArray())
        }).ToArray()));
        Changed?.Invoke();
    }
    public WaitItem Add(string peerId, string peerName, IList<string> files, IList<string> names, string title, string note, string text, List<string> dirs = null)
    {
        var w = new WaitItem { Dirs = dirs ?? new(), PeerId = peerId, PeerName = peerName, Title = title, Note = note, Text = string.IsNullOrWhiteSpace(text) ? null : text };
        for (int i = 0; i < files.Count; i++) { var fi = new FileInfo(files[i]); if (fi.Exists) w.Files.Add(new WaitItem.F { Path = fi.FullName, Name = names != null && i < names.Count ? names[i] : null, Size = fi.Length, M = Ledger.Ms(fi.LastWriteTimeUtc) }); }
        lock (_lock) Get().Add(w); Save(); return w;
    }
    public void Remove(WaitItem w) { lock (_lock) Get().Remove(w); Save(); }
    public void Stop(WaitItem w, string why, string text = null) { if (w.Hold == why && w.HoldText == text) return; w.Hold = why; w.HoldText = text; Save(); }

    /// <summary>
    /// 이 묶음을 지금 보내도 되는지. 원본이 바뀌었거나 없어졌으면 멈춰 두고 사람에게 물음. 상대는 열쇠로 확인된 기기만 (사람이 보고 있지 않으므로).
    /// 보내도 되면 닿는 주소, 아니면 null
    /// </summary>
    public async Task<string> Ready(Settings s, WaitItem w, IEnumerable<string> seen)
    {
        if (w.Hold is "changed" or "gone" or "no" or "fail") return null;
        if (s.Trusted.All(t => t.Id != w.PeerId)) { Stop(w, "no", Net.T("짝이 끊긴 기기입니다. 다시 짝지은 뒤 '다시 해 보기' 를 누르세요", "This device is no longer paired. Pair again, then press 'Try again'")); return null; }
        var (c, g) = w.Look();
        if (g.Count > 0) { Stop(w, "gone", string.Join(", ", g.Take(3).Select(f => Path.GetFileName(f.Path))) + (g.Count > 3 ? " …" : "")); return null; }
        if (c.Count > 0) { Stop(w, "changed", string.Join(", ", c.Take(3).Select(f => Path.GetFileName(f.Path))) + (c.Count > 3 ? " …" : "")); return null; }
        if (await Client.FindRoute(s, w.PeerId, seen, false, 2.5) is not { } way) return null;
        if (!way.proven) { Stop(w, "old"); return null; }
        if (w.Hold == "old") Stop(w, "");
        return way.url;
    }
}
