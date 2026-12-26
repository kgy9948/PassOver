// 지금 보내는 묶음 (sending.json): 보내는 중에 앱이나 PC 가 꺼지면, 다음에 켤 때 기록에 '멈춤' 으로 남기고 이어 보낼 수 있게
using System.Text.Json;

namespace ShareNow.App;

static class Running
{
    static string F => Path.Combine(Settings.Dir, "sending.json");
    static readonly object Lock = new(); static readonly List<HistItem> Now = new();
    public static void Add(HistItem h) { lock (Lock) { Now.RemoveAll(x => x.Xid == h.Xid); Now.Add(h); Save(); } }
    public static void Remove(string xid) { lock (Lock) if (Now.RemoveAll(x => x.Xid == xid) > 0) Save(); }
    static void Save() { if (Now.Count == 0) { foreach (var f in new[] { F, F + ".bak" }) try { File.Delete(f); } catch { } } else JsonFile.WriteText(F, JsonSerializer.Serialize(Now, HistJson.Default.ListHistItem)); }
    /// <summary>지난번에 끝내지 못한 것 (한 번만)</summary>
    public static List<HistItem> TakeLeft()
    {
        lock (Lock) { List<HistItem> l = null; try { l = JsonFile.Read(F)?.Deserialize(HistJson.Default.ListHistItem); } catch { } Save(); return l ?? new(); }
    }
}
