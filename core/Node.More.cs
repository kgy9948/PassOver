using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;

namespace ShareNow;

// 1.11.0 에서 더한 것: 할 줄 아는 일 알리기(can) · 받을 자리 규칙 · 거두기 · 끊긴 조각 치우기 · 폴더 짝.
// 옛 버전은 can 을 보내지 않으므로, 보내는 쪽이 새 기능을 아예 내놓지 않음 (옛 주고받기는 그대로)
public sealed partial class Node
{
    /// <summary>이보다 많이 받은 파일만 조각을 남김</summary>
    public const long PartMin = 1 << 20;
    /// <summary>보낸 것을 거둘 수 있는 시간</summary>
    public static readonly TimeSpan RecallFor = TimeSpan.FromHours(24);

    public readonly Ledger Ledger;
    public readonly FolderPairs Pairs;
    /// <summary>보낸 기기가 파일을 거두어 감 (장부, 거둔 개수)</summary>
    public event Action<Ledger.Got, int> Recalled;

    JsonArray Can()
    {
        var a = new JsonArray("note", "part", "proof", "pair", "sum", "many", "dirs", "why", "lock", "pake", "same", "into", "via");
        if (S.AllowRecall) a.Add((JsonNode)"recall");
        if (S.Keep) a.Add((JsonNode)"keep");
        if (S.Lab("lab.delta")) a.Add((JsonNode)"delta");
        return a;
    }

    void ApplyRules(Incoming inc)
    {
        if (S.Rules.Count == 0 || inc.Got != null || inc.For != null) return;
        foreach (var f in inc.Files)
        {
            bool folder = f.Dir.Length > 0;
            var rule = S.Rules.FirstOrDefault(x => x.Matches(inc.Trusted ? inc.FromId : null, f.Name, folder));
            if (rule == null || rule.Dir.Length > 0 && !Path.IsPathFullyQualified(rule.Dir)) continue;
            f.RuleBase = rule.Dir.Length > 0 ? rule.Dir : inc.BaseDir;
            (f.RuleDir, f.RuleName) = folder ? ("", f.Name) : SaveRule.Fill(rule.Pattern, f.Name, inc.FromName, inc.Started);
        }
    }

    /// <summary>파일을 저장할 폴더(만들어 둠)와 이름. 규칙 폴더를 못 쓰면(USB 를 뺌 등) 원래 저장 폴더로</summary>
    string PlaceOf(Incoming inc, InFile f, out string name)
    {
        string dir;
        if (f.RuleBase != null)
            try { dir = Path.Combine(f.RuleBase, f.RuleDir ?? "", f.Dir); Directory.CreateDirectory(dir); name = f.RuleName ?? f.Name; return dir; }
            catch { inc.RuleMissed = true; }
        dir = Path.Combine(inc.BaseDir ?? S.SaveDir, f.Dir); Directory.CreateDirectory(dir); name = f.Name; return dir;
    }

    async Task<bool> HandleMore(Req r, Res w)
    {
        string p = r.Path;
        if (r.Method == "POST" && p == "/api/recall")
        {
            var o = JsonNode.Parse(await r.TextAsync(1 << 16)) as JsonObject; string fid = (string)o?["from"]?["id"], t = (string)o?["t"];
            var g = Ledger.Find((string)o?["xid"], fid);
            // 그 묶음을 보낸 기기만: 받을 때 준 표(token)를 알고, 짝지은 기기였다면 열쇠도 맞아야 함
            if (g == null || t == null || !Proof.Same(g.Token, t) || g.Trusted && TrustedFrom(r, fid) == null) { await w.Json(new JsonObject { ["ok"] = false, ["error"] = Net.T("그 묶음을 찾을 수 없습니다", "That transfer was not found") }, 404); return true; }
            if (!S.AllowRecall) { await w.Json(new JsonObject { ["ok"] = true, ["off"] = true }); return true; }
            if (DateTime.UtcNow - g.At > RecallFor) { await w.Json(new JsonObject { ["ok"] = true, ["late"] = true }); return true; }
            bool take = (bool?)o["take"] == true;
            var (taken, opened, changed, gone) = Ledger.Recall(g, take);
            if (take && taken > 0) Recalled?.Invoke(g, taken);
            await w.Json(new JsonObject { ["ok"] = true, ["taken"] = taken, ["opened"] = opened, ["changed"] = changed, ["gone"] = gone });
            return true;
        }
        if (r.Method == "POST" && p == "/api/same") { await HandleSame(r, w); return true; }
        if (r.Method == "POST" && p.StartsWith("/api/keep/")) { await Keeper.Handle(p[10..], r, w, TrustedFrom); return true; }
        if (r.Method == "POST" && p == "/api/drop")
        {
            var o = JsonNode.Parse(await r.TextAsync(1 << 16)) as JsonObject; string fid = (string)o?["from"]?["id"];
            if (TrustedFrom(r, fid) == null) { await w.Json(new JsonObject { ["ok"] = false }, 403); return true; }
            string dx = (string)o["xid"]; lock (_lock) foreach (var x in _in.Values.Where(x => dx != null && x.Xid == dx && x.FromId == fid && x.State <= XferState.Receiving)) { x.Dropped = true; Hang(x); if (x.State == XferState.Receiving && x.Open == 0) { x.State = XferState.Failed; x.Error = Net.T("보내는 쪽에서 취소했습니다", "The sender cancelled"); InChanged?.Invoke(x); } }   // 아직 끊긴 줄 모르고 받는 중이어도
            await w.Json(new JsonObject { ["ok"] = true, ["dropped"] = Ledger.DropParts(fid, (string)o["xid"]) }); return true;
        }
        if (r.Method == "GET" && p == "/api/why")
        {
            // 보내는 쪽이 끊긴 까닭을 물음 (큰 파일을 보내는 중에는 답을 읽지 못하므로)
            Incoming x; lock (_lock) _in.TryGetValue(r.Q("t") ?? "", out x);
            await w.Json(new JsonObject { ["ok"] = true, ["error"] = x is { State: XferState.Failed, Local: true } ? x.Error : null }); return true;
        }
        if (!Receiving && p.StartsWith("/api/pf/") && p[8..] is "put" or "del") { await w.Json(new JsonObject { ["ok"] = false, ["error"] = Net.T("받는 쪽에서 받기를 꺼 두었습니다", "Receiving is switched off over there") }, 403); return true; }
        if (r.Method == "GET" && p == "/api/blocks") { await HandleBlocks(r, w); return true; }
        if (r.Method == "PUT" && p == "/api/patch") { await HandlePatch(r, w); return true; }
        if (p.StartsWith("/api/pf/"))
        {
            JsonObject o = r.Method == "POST" ? JsonNode.Parse(await r.TextAsync(16 << 20)) as JsonObject : null;
            var tp = TrustedFrom(r, o != null ? (string)o["from"]?["id"] : r.Q("who"));
            if (tp == null) { await w.Json(new JsonObject { ["ok"] = false, ["error"] = Net.T("짝지은 기기만 쓸 수 있습니다", "Paired devices only") }, 403); return true; }
            await Pairs.Handle(p[8..], tp, o, r, w); return true;
        }
        return false;
    }

    // ── 달라진 곳만 받기 (실험실 lab.delta) ──
    /// <summary>같은 이름으로 전에 받아 둔 파일이 있으면 그 조각 확인값을 알려 줌</summary>
    async Task HandleBlocks(Req r, Res w)
    {
        Incoming inc; lock (_lock) _in.TryGetValue(r.Q("t") ?? "", out inc);
        if (!S.Lab("lab.delta") || inc == null || !inc.Trusted || inc.State != XferState.Receiving || !int.TryParse(r.Q("i"), out int i) || i < 0 || i >= inc.Files.Count) { await w.Json(new JsonObject { ["ok"] = false }, 404); return; }
        var f = inc.Files[i]; string old = OldCopy(inc, f);
        if (old == null) { await w.Json(new JsonObject { ["ok"] = false }, 404); return; }
        byte[] sig; try { sig = await Task.Run(() => Delta.Sign(old)); } catch { await w.Json(new JsonObject { ["ok"] = false }, 404); return; }
        f.DeltaOld = old; await w.Send(200, "application/octet-stream", sig);
    }
    string OldCopy(Incoming inc, InFile f)
    {
        try
        {
            string dir = f.RuleBase != null ? Path.Combine(f.RuleBase, f.RuleDir ?? "") : inc.BaseDir ?? S.SaveDir, name = f.RuleName ?? f.Name;
            if (f.Dir.Length > 0) return null;
            string stem = Path.GetFileNameWithoutExtension(name), ext = Path.GetExtension(name);
            // "이름.ext" · "이름 (2).ext" … 가운데 가장 나중 것
            return new DirectoryInfo(dir).EnumerateFiles().Where(x => x.Extension == ext && x.Length >= Delta.MinSize && (x.Name == name || System.Text.RegularExpressions.Regex.IsMatch(x.Name[..^ext.Length], "^" + System.Text.RegularExpressions.Regex.Escape(stem) + @" \(\d+\)$")))
                .OrderByDescending(x => x.LastWriteTimeUtc).FirstOrDefault()?.FullName;
        }
        catch { return null; }
    }
    /// <summary>달라진 곳 + 옛 파일 → 새 파일. 전체 SHA-256 이 맞을 때만 저장하고, 옛 파일은 건드리지 않음</summary>
    async Task HandlePatch(Req r, Res w)
    {
        Incoming inc; lock (_lock) _in.TryGetValue(r.Q("t") ?? "", out inc);
        if (inc == null || inc.State != XferState.Receiving || !int.TryParse(r.Q("i"), out int i) || i < 0 || i >= inc.Files.Count || inc.Files[i].Done || inc.Files[i].DeltaOld == null) { await w.Json(new JsonObject { ["ok"] = false, ["error"] = "잘못된 요청" }, 400); return; }
        var f = inc.Files[i]; string part = null;
        try
        {
            string dir = PlaceOf(inc, f, out string name), path;
            lock (_lock) { path = Net.UniquePath(dir, name); part = path + ".part"; File.WriteAllBytes(part, Array.Empty<byte>()); }
            string hash = await Delta.Apply(f.DeltaOld, r.Body, part, f.Size, n => { f.Got = n; Interlocked.Exchange(ref inc.Last, Environment.TickCount64); InChanged?.Invoke(inc); });
            if (hash != r.Q("h")) throw new InvalidDataException(Net.T("합친 파일의 확인값이 다릅니다", "The rebuilt file does not match"));
            File.Move(part, path); Arrived(inc, f, path); InChanged?.Invoke(inc);
            await w.Json(new JsonObject { ["ok"] = true });
        }
        catch (Exception ex)
        {
            // 묶음은 살려 둠: 보내는 쪽이 이 파일을 보통 방법으로 다시 보냄
            if (part != null) try { File.Delete(part); } catch { }
            f.Got = 0; f.DeltaOld = null; if (!w.Sent) await w.Json(new JsonObject { ["ok"] = false, ["error"] = ex.Message }, 409);
        }
    }
}
