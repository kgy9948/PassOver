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
        try { return JsonFile.Read(F) is { } n ? n.Deserialize(HistJson.Default.ListHistItem) ?? new() : new(); } catch { return new(); }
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

    public static void Clear() { lock (Lock) { _items = new(); Save(); } Changed?.Invoke(); }

    static void Save()
    {
        try { JsonFile.WriteText(F, JsonSerializer.Serialize(_items, HistJson.Default.ListHistItem)); } catch { }
    }
}
