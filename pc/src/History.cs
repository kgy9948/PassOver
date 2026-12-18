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
}

public static class History
{
    static string F => Path.Combine(Settings.Dir, "history.json");
    static readonly object Lock = new();
    static List<HistItem> _items;
    public static event Action Changed;

    public static List<HistItem> Items { get { lock (Lock) return (_items ??= Load()).ToList(); } }

    static List<HistItem> Load()
    {
        try { return File.Exists(F) ? JsonSerializer.Deserialize<List<HistItem>>(File.ReadAllText(F)) ?? new() : new(); } catch { return new(); }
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

    public static void Clear() { lock (Lock) { _items = new(); Save(); } Changed?.Invoke(); }

    static void Save()
    {
        try { Directory.CreateDirectory(Settings.Dir); File.WriteAllText(F, JsonSerializer.Serialize(_items)); } catch { }
    }
}
