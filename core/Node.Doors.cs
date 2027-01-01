using System.Net;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace ShareNow;

// 1.12.0 에서 더한 것: PIN 을 내보내지 않는 짝짓기 · 모르는 기기 막기(짝지은 기기에만 보이기, 거듭 묻기 · 글 쏟아붓기) · 이미 있는 파일 알려 주기
public sealed partial class Node
{
    // ── 모르는 기기 ──
    static JsonObject NoStrangers => new() { ["ok"] = false, ["error"] = Net.T("그 기기는 짝지은 기기에서만 받습니다", "That device only receives from paired devices") };
    /// <summary>짝지은 기기라는 표시가 아무것도 없는 요청 (있으면 본문을 읽은 뒤에 맞는지 봄)</summary>
    static bool Unknown(Req r) => r.Peer == null && r.H(Guard.AuthHeader) == null && r.H("X-ShareNow-Key") == null;
    /// <summary>짝짓지 않은 기기가 적어 낸 번호: 짝지은 기기의 번호를 베껴 적었으면 쓰지 않음 (기록 · 다시 보내기에서 그 기기로 섞이지 않게)</summary>
    string Stranger(string id) => GoodId(id) && S.Trusted.All(t => t.Id != id) ? id : null;
    readonly Dictionary<IPAddress, List<long>> _no = new(), _texts = new();
    /// <summary>10분 안에 그 주소에서 일어난 횟수. add 면 하나 더함</summary>
    static int Count(Dictionary<IPAddress, List<long>> d, IPAddress a, bool add)
    {
        if (a == null) return 0; long now = Environment.TickCount64;
        lock (d)
        {
            if (d.Count > 500) foreach (var k in d.Where(x => x.Value.All(t => now - t > 600_000)).Select(x => x.Key).ToList()) d.Remove(k);
            if (!d.TryGetValue(a, out var l)) { if (!add || d.Count > 2000) return 0; d[a] = l = new(); }
            l.RemoveAll(t => now - t > 600_000); if (add) l.Add(now); return l.Count;
        }
    }
    /// <summary>세 번 거절한 상대가 묻는 창을 계속 띄우지 못하게 10분 쉬게 함</summary>
    bool Refused(IPAddress a) => Count(_no, a, false) >= 3; void Declined(IPAddress a) => Count(_no, a, true);
    bool TextOk(IPAddress a, long length) => length <= 1 << 20 && Count(_texts, a, true) <= 30;

    // ── PIN 짝짓기 (Pake) ──
    sealed record Half(Pake.Result Want, string Id, string Name, string Addr, long At);
    readonly Dictionary<string, Half> _half = new();
    async Task HandlePair2(Req r, Res w)
    {
        Task No(int code, string e) => w.Json(new JsonObject { ["ok"] = false, ["error"] = e }, code); string wrong = Net.T("PIN 이 맞지 않습니다", "The PIN doesn't match");
        var o = JsonNode.Parse(await r.TextAsync(1 << 14)) as JsonObject; string sid = (string)o?["sid"]; if (!GoodId(sid)) { await No(400, "sid"); return; }
        if (o["c"] is null)
        {
            string id = (string)o["from"]?["id"], yc = (string)o["y"], pin; if (!GoodId(id) || id == S.Id || Tunnel.UnB64(yc, 32) is not { } theirs) { await No(400, "from"); return; }
            lock (_lock)
            {
                if (DateTime.Now > _pinFailWindow) { _pinFails = 0; _pinFailWindow = DateTime.Now.AddMinutes(10); }
                foreach (var k in _half.Where(x => Environment.TickCount64 - x.Value.At > 30_000).Select(x => x.Key).ToList()) _half.Remove(k);
                pin = _pinFails < 5 && _pin != null && DateTime.Now < _pinUntil && _half.Count < 8 ? _pin : null;
            }
            if (pin == null) { await No(403, _pinFails >= 5 ? Net.T("PIN 을 여러 번 틀려 10분 동안 짝지을 수 없습니다", "Too many wrong PINs, so pairing is off for 10 minutes") : Net.T("받는 쪽에서 PIN 을 띄워 두지 않았습니다", "The other device is not showing a PIN")); return; }
            using var key = Tunnel.NewKey(); string ys = null; var want = await Task.Run(() => { ys = Tunnel.B64(Pake.Share(key, Pake.Base(pin, sid, id, S.Id))); return Pake.Finish(key, theirs, sid, id, S.Id, yc, ys); });
            if (want == null) { await No(400, "y"); return; }
            int back = (int?)o["from"]?["port"] ?? Settings.DefaultPort;
            lock (_lock) _half[sid] = new(want, id, Net.OneLine((string)o["from"]?["name"], 60) ?? id, r.Remote == null ? null : back is > 0 and < 65536 && back != Settings.DefaultPort ? Net.HostPort(r.Remote, back) : r.Remote.ToString(), Environment.TickCount64);
            await w.Json(new JsonObject { ["ok"] = true, ["y"] = ys }); return;
        }
        Half h; bool ok;
        lock (_lock)
        {
            // 한 번 셈한 것은 한 번만 견줌. 틀리면 세고, 맞으면 그 PIN 은 다시 못 씀
            if (!_half.Remove(sid, out h)) { ok = false; }
            else { ok = _pinFails < 5 && _pin != null && Proof.Same((string)o["c"], h.Want.FromClient); if (ok) { _pin = null; _half.Clear(); } else _pinFails++; }
        }
        if (!ok) { await No(403, wrong); return; }
        var tp = new TrustedPeer(h.Id, h.Name, h.Want.Key, h.Addr) { Proves = true, Locks = true, Fresh = true };
        S.Trust(l => l.Where(x => x.Id != tp.Id).Append(tp)); Paired?.Invoke(tp);
        await w.Json(new JsonObject { ["ok"] = true, ["m"] = h.Want.FromServer, ["name"] = S.Name });
    }

    // ── 이미 있는 것 (보내는 쪽이 빼고 보내게) ──
    /// <summary>짝지은 기기가 보내려는 이름 · 크기와 같은 파일이 저장할 자리에 있으면 그 내용의 확인값을 알려 줌. 같은지는 보내는 쪽이 견줌. 20초어치씩 답함 (next = 다음에 물을 번호)</summary>
    async Task HandleSame(Req r, Res w)
    {
        var o = JsonNode.Parse(await r.TextAsync(8 << 20)) as JsonObject; var tp = TrustedFrom(r, (string)o?["from"]?["id"]);
        if (tp == null) { await w.Json(new JsonObject { ["ok"] = false, ["error"] = Net.T("짝지은 기기만 쓸 수 있습니다", "Paired devices only") }, 403); return; }
        var l = (o["files"] as JsonArray)?.OfType<JsonArray>().Take(5000).Select(x => ((string)x[0], (long)x[1])).ToList() ?? new(); var have = new JsonObject(); int at = 0; var sw = System.Diagnostics.Stopwatch.StartNew(); var seen = new Dictionary<string, List<FileInfo>>();
        await Task.Run(() =>
        {
            for (; at < l.Count && (at == 0 || sw.Elapsed.TotalSeconds < 20); at++)
            {
                var (name, size) = l[at]; if (size < 0) continue; var h = new JsonArray();
                foreach (var f in Twins(tp, name, seen).Where(x => x.Length == size).Take(3)) try { using var fs = new FileStream(f.FullName, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20, FileOptions.SequentialScan); h.Add((JsonNode)Convert.ToHexStringLower(SHA256.HashData(fs))); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
                if (h.Count > 0) have[at.ToString()] = h;
            }
        });
        await w.Json(new JsonObject { ["ok"] = true, ["have"] = have, ["next"] = at });
    }
    /// <summary>그 이름으로 오면 저장할 자리의 "이름.확장자" · "이름 (2).확장자" …</summary>
    IEnumerable<FileInfo> Twins(TrustedPeer from, string wire, Dictionary<string, List<FileInfo>> seen)
    {
        var l = Twins(from, wire, seen, false); return OperatingSystem.IsLinux() && (Net.SafeName(wire, true) != Net.SafeName(wire) || Net.SafeRelDir(wire, true) != Net.SafeRelDir(wire)) ? Twins(from, wire, seen, true).Concat(l) : l;   // 리눅스는 Windows 만 못 쓰는 이름을 그대로 저장함 (KeepNames)
    }
    IEnumerable<FileInfo> Twins(TrustedPeer from, string wire, Dictionary<string, List<FileInfo>> seen, bool loose)
    {
        string name = Net.SafeName(wire, loose), sub = Net.SafeRelDir(wire, loose), root = SaveDirFor(S.SaveDir, from.Name); var rule = S.Rules.FirstOrDefault(x => x.Matches(from.Id, name, sub.Length > 0));
        if (rule != null && (rule.Dir.Length == 0 || Path.IsPathFullyQualified(rule.Dir)))
        {
            if (rule.Dir.Length > 0) root = rule.Dir;
            if (sub.Length == 0 && rule.Pattern.Length > 0) { if (Regex.IsMatch(rule.Pattern, @"\{(날짜|시간|년|월|일|date|time|year|month|day)\}", RegexOptions.IgnoreCase)) return Array.Empty<FileInfo>(); (sub, name) = SaveRule.Fill(rule.Pattern, name, from.Name, DateTime.Now); }   // 날짜로 나누는 규칙: 전에 어느 이름으로 저장했는지 알 수 없음
        }
        string dir = Path.Combine(root, sub);
        if (!seen.TryGetValue(dir, out var all)) try { seen[dir] = all = Directory.Exists(dir) ? new DirectoryInfo(dir).EnumerateFiles().ToList() : new(); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { seen[dir] = all = new(); }
        string stem = Path.GetFileNameWithoutExtension(name), ext = Path.GetExtension(name); var c = OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
        return all.Where(x => x.Name.Equals(name, c) || x.Name.StartsWith(stem + " (", c) && x.Name.EndsWith(")" + ext, c) && int.TryParse(x.Name.AsSpan(stem.Length + 2, x.Name.Length - stem.Length - 3 - ext.Length), out _));
    }
}
