// 주고받은 기록: 끝난 보내기 · 받기를 history.json 에 남김 (최근 200개). 다시 보내기 · 열기에 씀
using System.Text.Json;

namespace ShareNow.App;

public sealed class HistItem
{
    public DateTime T { get; set; } = DateTime.Now;
    public bool Out { get; set; }
    public string Peer { get; set; } = "";
    public string PeerId { get; set; }
    public string Title { get; set; } = "";
    public string State { get; set; } = "";
    public bool Ok { get; set; }
    public long Bytes { get; set; }
    /// <summary>보낸 것: 원본 파일 · 받은 것: 저장한 파일</summary>
    public List<string> Paths { get; set; } = new();
    public List<string> Names { get; set; }
    public string Text { get; set; }
    /// <summary>묶음 이름 · 메모 · 묶음 번호 · 받는 쪽이 준 표 · 보낸 주소 (1.11.0~)</summary>
    public string Bundle { get; set; }
    public string Note { get; set; }
    public string Xid { get; set; }
    public string Token { get; set; }
    public string Base { get; set; }
    /// <summary>받는 쪽이 거두기를 할 줄 앎 · 끊긴 데부터 이어 보낼 수 있음</summary>
    public bool CanTake { get; set; }
    public bool CanGoOn { get; set; }
    /// <summary>맡긴 것: 들고 있는 기기의 번호 · 받을 기기 이름 (소식이 오면 Keeper 를 비움). 1.12.0~</summary>
    public string Keeper { get; set; }
    public string For { get; set; }
    /// <summary>찾는 말(여럿이면 모두)이 제목 · 기기 · 메모 · 파일 이름 · 글 어디에든 들어 있는지</summary>
    public bool Has(string q) => (q ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries).All(w => Any(Title, w) || Any(Peer, w) || Any(For, w) || Any(Note, w) || Any(Text, w) || Any(State, w) || (Names ?? new()).Concat(Paths).Any(p => Any(p == null ? null : Path.GetFileName(p), w)));
    static bool Any(string t, string w) => t != null && t.Contains(w, StringComparison.CurrentCultureIgnoreCase);
}

/// <summary>형식을 미리 만들어 둠 (안 쓰는 코드를 빼고 배포하는 리눅스 앱에서도 되게)</summary>
[System.Text.Json.Serialization.JsonSerializable(typeof(List<HistItem>))] sealed partial class HistJson : System.Text.Json.Serialization.JsonSerializerContext { }

public static class History
{
    static string F => Path.Combine(Settings.Dir, "history.json");
    static readonly object Lock = new();
    static List<HistItem> _items;
    public static event Action Changed;

    public static List<HistItem> Items { get { lock (Lock) return (_items ??= Load()).ToList(); } }

    static List<HistItem> Load()
    {
        List<HistItem> l; try { l = JsonFile.Read(F) is { } n ? n.Deserialize(HistJson.Default.ListHistItem) ?? new() : new(); } catch { return new(); }
        // 1.11.2 까지는 함께 쓰는 클립보드의 글을 내용째 남겼음 (그때만 쓰던 상태 글이라 확실히 가려짐): 내용만 지움. 클립보드를 꺼 둔 쪽에 '받은 글' 로 남은 것은 가릴 수 없음
        var old = l.Where(h => !h.Out && h.State is "클립보드" or "Clipboard" && h.Title.StartsWith("✉ ")).ToList(); if (old.Count == 0) return l;
        foreach (var h in old) { h.Title = h.Text is { } t ? Net.T($"클립보드 글 {t.Length}자", $"Clipboard text, {t.Length} characters") : Net.T("클립보드 글", "Clipboard text"); h.State = Net.T("클립보드에 넣음", "Copied to the clipboard"); h.Text = null; }
        try { JsonFile.WriteText(F, JsonSerializer.Serialize(l, HistJson.Default.ListHistItem)); JsonFile.DropCopies(F); } catch { } return l;
    }

    public static void Add(HistItem h)
    {
        lock (Lock)
        {
            _items ??= Load();
            _items.Insert(0, h);
            if (_items.Count > 200) _items.RemoveRange(200, _items.Count - 200);
            Save();
        }
        Changed?.Invoke();
    }

    /// <summary>묶음 번호가 같은 기록을 고침</summary>
    public static void Update(string xid, bool sent, Action<HistItem> f)
    {
        lock (Lock) { _items ??= Load(); foreach (var h in _items.Where(h => h.Xid == xid && h.Out == sent)) f(h); Save(); }
        Changed?.Invoke();
    }

    /// <summary>이어 받아 끝난 묶음의 '실패' 기록을 뺌</summary>
    public static void DropFailed(string xid) { lock (Lock) { _items ??= Load(); if (_items.RemoveAll(h => h.Xid == xid && !h.Out && !h.Ok) == 0) return; Save(); } Changed?.Invoke(); }

    public static void Clear() { lock (Lock) { _items = new(); Save(); JsonFile.DropCopies(F); } Changed?.Invoke(); }

    static void Save()
    {
        try { JsonFile.WriteText(F, JsonSerializer.Serialize(_items, HistJson.Default.ListHistItem)); } catch { }
    }
}
