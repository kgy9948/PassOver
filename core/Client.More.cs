using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text.Json.Nodes;

namespace ShareNow;

/// <summary>묶음 하나를 보낼 때 함께 가는 것 · 받는 쪽이 답한 것 (1.11.0~)</summary>
public sealed class SendInfo
{
    /// <summary>묶음 번호: 끊긴 뒤 이어 보내기 · 거두기에 씀</summary>
    public string Xid = Node.NewToken(12);
    public string Title, Note, Token;
    public HashSet<string> Can = new();
    public Action Asked;
    /// <summary>빈 폴더 ("폴더/빈 폴더"). 받는 쪽이 1.11.3 이상이면 만들어 줌</summary>
    public List<string> Dirs = new();
    /// <summary>열 수 없어 빠진 폴더 (보냈다고 알릴 때 함께 알림)</summary>
    public List<string> Missing = new();
    /// <summary>받는 쪽에 같은 이름의 폴더가 있으면 그 안에 더함 ('이미 있는 것은 빼기' 와 함께) · 맡기는 것이면 전해 받을 기기 · 맡았던 것이면 맡긴 기기 이름 (1.12.0~)</summary>
    public bool Into; public TrustedPeer For; public string Via;
    internal bool NoteSent; internal long Grace; /* 이번 요청의 본문을 다 보내고 답을 기다리는 중 */ internal volatile bool Written;
    /// <summary>달라진 곳을 셈하는 중: 한동안 보내는 것이 없어도 끊긴 것이 아님</summary>
    internal volatile bool Counting;
}

/// <summary>보내는 쪽 원본의 문제: 끊긴 것이 아니므로 길을 다시 찾지 않음</summary>
public sealed class SourceError : Exception
{
    SourceError(string m) : base(m) { }
    public static SourceError Changed(string n) => new(Net.T($"보내는 사이 원본이 바뀌어 멈췄습니다: {n}", $"Stopped, because the original changed while it was being sent: {n}"));
    public static SourceError Gone(string n) => new(Net.T($"원본을 찾을 수 없습니다: {n}", $"The original is gone: {n}"));
    public static SourceError Closed(string n) => new(Net.T($"읽을 수 없는 파일이 있어 보내지 못했습니다 (다른 프로그램이 쓰는 중이거나 권한이 없음): {n}", $"Not sent, because this can't be read (in use by another program, or no permission): {n}"));
}

/// <summary>거두기 답: 거둠(거둘 수 있음) · 열어 봄 · 바뀜 · 그 자리에 없음</summary>
public sealed record RecallResult(int Taken, int Opened, int Changed, int Gone, bool Off, bool Late);

public static partial class Client
{
    /// <summary>아직 열지 않은 파일을 거둠. take=false 면 몇 개나 거둘 수 있는지 묻기만</summary>
    public static async Task<RecallResult> Recall(Settings s, string url, string peerId, string xid, string token, bool take, CancellationToken ct = default)
    {
        var o = await Post(s, url, "/api/recall", peerId, new JsonObject { ["from"] = From(s), ["xid"] = xid, ["t"] = token, ["take"] = take }, ct);
        return new((int?)o["taken"] ?? 0, (int?)o["opened"] ?? 0, (int?)o["changed"] ?? 0, (int?)o["gone"] ?? 0, (bool?)o["off"] == true, (bool?)o["late"] == true);
    }

    /// <summary>취소함: 받는 쪽에 남은 조각을 치우게 함 (안 되면 사흘 뒤 스스로 치움)</summary>
    public static async Task Drop(Settings s, string url, string peerId, string xid)
    {
        try { using var t = new CancellationTokenSource(4000); await Post(s, url, "/api/drop", peerId, new JsonObject { ["from"] = From(s), ["xid"] = xid }, t.Token); } catch { }
    }

    /// <summary>짝지은 기기인지 확인하며 묻기. proven: 짝지을 때 나눈 열쇠를 정말 가지고 있음 (옛 버전은 늘 false)</summary>
    public static async Task<(JsonObject info, bool proven)> Check(Settings s, string url, string peerId, TimeSpan timeout)
    {
        string nonce = Node.NewToken(18); using var cts = new CancellationTokenSource(timeout);
        var o = JsonNode.Parse(await Http.GetStringAsync($"{url}/api/info?who={Uri.EscapeDataString(s.Id)}&n={Uri.EscapeDataString(nonce)}", cts.Token)) as JsonObject ?? throw new InvalidDataException();
        var t = s.Trusted.FirstOrDefault(x => x.Id == peerId);
        return (o, t != null && (string)o["id"] == peerId && Proof.Same((string)o["proof"], Proof.Make(t.Key, nonce, peerId)));
    }
    // ── 보내기 전에: 그 주소에 있는 것이 정말 짝지은 기기인지 ──
    //  기기 아이디는 누구나 볼 수 있어, 아이디만 베낀 기기에 짝 열쇠와 클립보드를 넘겨줄 수 있었음
    static readonly System.Collections.Concurrent.ConcurrentDictionary<string, (string header, string value, DateTime until)> Met = new();
    static string MetKey(string url, TrustedPeer t) => new Uri(url).Authority + "|" + t.Id + "|" + t.Key;
    sealed class Stale : Exception { public Stale(string m) : base(m) { } }
    /// <summary>짝지은 기기의 아이디를 쓰지만 열쇠로 확인되지 않음</summary>
    public class NotThem : Exception
    { protected NotThem(string m, bool _) : base(m) { } public NotThem(string name) : base(Net.T($"그 주소의 기기가 짝지은 '{name}' 인지 확인되지 않아 보내지 않았습니다. 그쪽에서 짝을 끊었거나 다른 기기입니다. 맞는 기기라면 '받기 · 기기' 에서 짝을 끊고 다시 짝지으세요.", $"Not sent: the device at that address could not be confirmed as the paired '{name}'. It unpaired this one, or it is another device. If it is the right one, unpair it under 'Receive · Devices' and pair again.")) { } }
    /// <summary>잠긴 길로 주고받던 기기가 갑자기 잠글 줄 모른다고 함: 사이에 끼어든 누가 잠금을 벗기려는 것일 수 있음</summary>
    public sealed class NotLocked : NotThem
    { public NotLocked(string name) : base(Net.T($"암호화해 주고받던 '{name}' 이(가) 지금은 암호화할 수 없다고 해 보내지 않았습니다. 그 기기에 PassOver 1.12.0 이전 버전을 다시 설치했다면 짝을 끊고 다시 짝지으세요.", $"Not sent: '{name}' used to talk encrypted and now says it can't. If an older PassOver (before 1.12.0) was installed there again, unpair it and pair again."), true) { } }

    /// <summary>
    /// 짝지은 기기와 말하기 전에 부름 (1분 동안 기억). 1.11.2 이상: 열쇠를 보내지 않고 서명으로 · 1.11.0~1: 열쇠로 확인된 뒤에만 열쇠를 보냄.
    /// 확인할 줄 모르는 옛 버전(1.10 까지)은 예전처럼 하되, 한 번이라도 확인된 적 있는 기기면(Proves) 옛 버전인 척해도 보내지 않음
    /// </summary>
    public static async Task Meet(Settings s, string url, string peerId, CancellationToken ct = default, bool again = false)
    {
        var t = s.Trusted.FirstOrDefault(x => x.Id == peerId); if (t == null) return;
        string k = MetKey(url, t); if (!again && Met.TryGetValue(k, out var g) && DateTime.UtcNow < g.until) return;
        Met.TryRemove(k, out _); JsonObject info; bool proven;
        try { (info, proven) = await Check(s, url, peerId, TimeSpan.FromSeconds(8)).WaitAsync(ct); }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { throw new TimeoutException(Net.T("상대 기기가 답하지 않습니다", "The other device does not answer")); }
        if (!proven && (t.Proves || (string)info["id"] != peerId || CanDo(info, "proof"))) throw new NotThem(t.Name);
        bool tight = proven && CanDo(info, "lock"); if (t.Locks && !tight) throw new NotLocked(t.Name);
        if (proven && !t.Proves || tight && !t.Locks) { s.Trust(l => l.Select(x => x.Id == t.Id && x.Key == t.Key ? x with { Proves = true, Locks = x.Locks || tight } : x)); t = s.Trusted.FirstOrDefault(x => x.Id == peerId) ?? t; }
        Met[k] = tight ? (null, null, DateTime.UtcNow.AddMinutes(1)) : proven && (string)info["chal"] is { Length: > 10 } c ? (Guard.AuthHeader, Guard.Ticket(t.Key, s.Id, c), DateTime.UtcNow.AddMinutes(1)) : ("X-ShareNow-Key", t.Key, DateTime.UtcNow.AddMinutes(1));
    }
    /// <summary>상대를 확인하고 JSON 을 보냄. 상대가 그사이 다시 켜졌으면 한 번 더 확인</summary>
    internal static async Task<JsonObject> Post(Settings s, string url, string path, string peerId, JsonObject o, CancellationToken ct)
    {
        await Meet(s, url, peerId, ct);
        try { return await Call(Req(s, HttpMethod.Post, url + path, peerId, Json(o)), ct); }
        catch (Stale)
        {
            await Meet(s, url, peerId, ct, true);
            try { return await Call(Req(s, HttpMethod.Post, url + path, peerId, Json(o)), ct); } catch (Stale) { throw new NotThem(s.Trusted.FirstOrDefault(x => x.Id == peerId)?.Name ?? peerId); }   // 확인은 되는데 잠기지 않음: 진짜 기기의 답을 옮겨 주기만 하는 다른 기기
        }
    }

    public static bool CanDo(JsonObject info, string what) => (info?["can"] as JsonArray)?.Any(x => (string)x == what) == true;

    /// <summary>
    /// 짝지은 기기에 닿는 길 찾기: 지금 보이는 주소 · 알려 준 주소들(같은 망 → Tailscale → VPN → 인터넷)을 한꺼번에 두드려, 열쇠로 확인된 것 가운데 가장 좋은 길.
    /// strict 가 아니면 확인할 줄 모르는 옛 버전도 아이디가 맞으면 받아들임
    /// </summary>
    public static async Task<(string url, JsonObject info, bool proven)?> FindRoute(Settings s, string peerId, IEnumerable<string> first = null, bool strict = false, double seconds = 3)
    {
        var urls = new List<string>(first?.Where(x => x != null) ?? Array.Empty<string>());
        lock (s.PeerAddrs) if (s.PeerAddrs.TryGetValue(peerId, out var a)) urls.AddRange(a.Select(Net.ToBaseUrl));
        if (s.Trusted.FirstOrDefault(x => x.Id == peerId)?.Addr is { Length: > 0 } at) urls.Add(Net.ToBaseUrl(at));
        var got = await Task.WhenAll(urls.Distinct().Take(12).Select(async u =>
        {
            try { var (o, ok) = await Check(s, u, peerId, TimeSpan.FromSeconds(seconds)); return (u, o, ok, good: (string)o["id"] == peerId && (ok || !strict && !CanDo(o, "proof"))); }
            catch { return (u, o: null, ok: false, good: false); }
        }));
        foreach (var x in got.Where(x => x.good).OrderBy(x => x.ok ? 0 : 1).ThenBy(x => Discovery.Rank(x.u))) return (x.u, x.o, x.ok);
        return null;
    }

    /// <summary>다시 보내 볼 만한 오류 (연결 끊김 · 시간 초과). 받는 쪽의 거절 · 공간 부족 같은 답은 아님</summary>
    public static bool IsNetError(Exception ex) => !FromSource(ex) && (ex is HttpRequestException or SocketException or TimeoutException or Stalled || ex is IOException and not FileNotFoundException and not DirectoryNotFoundException
        || (ex is TaskCanceledException tc && tc.InnerException is TimeoutException) || (ex.InnerException != null && IsNetError(ex.InnerException)));
    static bool FromSource(Exception e) { for (; e != null; e = e.InnerException) if (e is SourceError or Damaged) return true; return false; }
    /// <summary>받은 내용이 보낸 것과 다르다고 받는 쪽이 답함</summary>
    sealed class Damaged : Exception { public Damaged(string m) : base(m) { } }
    /// <summary>사람에게 보일 까닭</summary>
    public static string Why(Exception ex) => ex is Stalled or TimeoutException || !IsNetError(ex) ? ex.Message : Net.T("상대 기기에 닿지 않습니다 (꺼져 있거나, 다른 망이거나, 방화벽이 막음)", "The other device can't be reached (it is off, on another network, or blocked by a firewall)");
    sealed class Stalled : Exception { public Stalled() : base(Net.T("연결이 멈췄습니다", "The connection stalled")) { } }

    /// <summary>
    /// 묶음 하나를 끝까지 보냄. 짝지은 1.11.0 이상 기기와 끊기면 길을 다시 찾아(다른 망이어도) 받은 데부터 2분 동안 이어 보냄.
    /// 그 밖의 기기는 예전처럼: 실험실 '끊기면 다시 보내기' 를 켰을 때만 3번까지
    /// </summary>
    public static async Task Deliver(Settings s, string url, string peerId, IReadOnlyList<string> files, IReadOnlyList<string> names, SendInfo info, Action<long, long, string> progress, Action<string> status, CancellationToken ct, bool resume = false, Func<string> seen = null)
    {
        bool paired = s.Trusted.Any(t => t.Id == peerId);
        var bad = await Task.Run(() => Unreadable(files, ct), ct); if (bad.Count > 0) throw SourceError.Closed(FolderList.Some(bad));   // 반쯤 보낸 뒤가 아니라 처음에 앎
        var sizes = files.Select(f => { var i = new FileInfo(f); return i.Exists ? i.Length : throw SourceError.Gone(i.Name); }).ToList();
        int doneFiles = 0, tries = 0, broken = 0; long doneBytes = 0, total = sizes.Sum(), best = -1; DateTime since = DateTime.UtcNow, beat = DateTime.UtcNow;
        try
        {
            while (true)
            {
                var part = files.Skip(doneFiles).ToList(); var partNames = names?.Skip(doneFiles).ToList(); int start = doneFiles; long baseBytes = doneBytes;
                using var link = CancellationTokenSource.CreateLinkedTokenSource(ct); long lastMove = Environment.TickCount64, lastAt = -1; bool asking = true, stalled = false;
                // 연결은 살아 있는데 한 바이트도 안 가는 경우 (Wi-Fi 가 바뀜): 끊고 길을 다시 찾음. 다 보내고 답을 기다릴 때도 끝없이 기다리지 않음
                using var watch = new Timer(_ =>
                {
                    var now = DateTime.UtcNow; if ((now - beat).TotalSeconds > 20) since = now; beat = now;   // 이 PC 가 잠들었다 깸: 그동안은 '못 찾은 2분' 에 넣지 않음
                    if (info.Counting || asking) lastMove = Environment.TickCount64;
                    else if (Environment.TickCount64 - Math.Max(lastMove, info.Grace) > (!paired || !info.Can.Contains("part") ? 120_000 : info.Written || lastAt >= total ? 90_000 : 30_000)) { stalled = true; try { link.Cancel(); } catch (ObjectDisposedException) { } }
                }, null, 5000, 5000);
                try
                {
                    await SendFiles(s, url, peerId, part, (d, t, what) =>
                    {
                        long now = baseBytes + d; if (now != lastAt) { lastAt = now; lastMove = Environment.TickCount64; }
                        if (now > best && d > 0) { best = now; since = DateTime.UtcNow; }
                        if (d > 0) asking = false; progress?.Invoke(now, total, what);
                    }, link.Token, partNames, k => { doneFiles = start + k + 1; doneBytes += sizes[start + k]; }, resume || tries > 0, info);
                    return;
                }
                catch (NotThem) when (tries == 0 && !ct.IsCancellationRequested) { tries++; if (await FindRoute(s, peerId, null, true) is not { } real) throw; url = real.url; }   // 보이는 주소가 틀렸을 뿐일 수 있음: 열쇠로 확인되는 다른 주소를 찾음
                catch (Damaged) when (paired && info.Can.Contains("part") && broken < 2 && !ct.IsCancellationRequested) { broken++; tries++; status?.Invoke(Net.T("오는 길에 내용이 달라져 그 파일을 다시 보내는 중", "It was damaged on the way, sending that file again")); }
                catch (Exception ex) when (!ct.IsCancellationRequested && (stalled || IsNetError(ex)))
                {
                    if ((DateTime.UtcNow - beat).TotalSeconds > 20) since = DateTime.UtcNow;
                    bool smart = paired && info.Can.Contains("part") && (DateTime.UtcNow - since).TotalMinutes < 2, lab = s.Lab("lab.autoRetry") && tries < 3;
                    if (!smart && !lab) { if (stalled) throw new Stalled(); throw; }
                    tries++; status?.Invoke(smart ? Net.T("끊겨서 길을 다시 찾는 중", "Connection lost, looking for a way") : Net.T($"끊겨서 다시 보내는 중 ({tries}/3)", $"Connection lost, retrying ({tries}/3)"));
                    await Task.Delay(Math.Min(2000 * tries, 6000), ct);
                    if (smart)
                    {
                        string way;
                        while ((way = (await FindRoute(s, peerId, new[] { url, seen?.Invoke() }))?.url) == null) { if ((DateTime.UtcNow - since).TotalMinutes >= 2) throw; await Task.Delay(3000, ct); }
                        url = way; status?.Invoke(Net.T("이어서 보내는 중", "Continuing"));
                    }
                }
            }
        }
        catch (SourceError) { if (paired && info.Can.Contains("part")) await Drop(s, url, peerId, info.Xid); throw; }
        catch (Exception) when (ct.IsCancellationRequested) { if (paired && info.Can.Contains("part")) await Drop(s, url, peerId, info.Xid); throw; }
    }

    static List<string> Unreadable(IReadOnlyList<string> files, CancellationToken ct)
    {
        var bad = new System.Collections.Concurrent.ConcurrentBag<string>();
        Parallel.ForEach(files, new ParallelOptions { MaxDegreeOfParallelism = 8, CancellationToken = ct }, f =>
        { try { using var x = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1); } catch (Exception e) when (e is IOException or UnauthorizedAccessException && e is not (FileNotFoundException or DirectoryNotFoundException)) { bad.Add(Path.GetFileName(f)); } });
        return bad.Order().ToList();
    }

    /// <summary>실험실: 받는 쪽에 옛 파일이 있으면 달라진 곳만 보냄. 안 되면 false (보통 방법으로)</summary>
    static async Task<bool> SendDelta(Settings s, string url, string peerId, string token, int i, FileInfo f, Action<long> progress, CancellationToken ct)
    {
        string tmp = Path.Combine(Path.GetTempPath(), "PassOver-" + Node.NewToken(9) + ".delta"), q = $"?t={Uri.EscapeDataString(token)}&i={i}";
        try
        {
            byte[] sig; using (var res = await Open(Req(s, HttpMethod.Get, url + "/api/blocks" + q, peerId, null), ct)) sig = await res.Content.ReadAsByteArrayAsync(ct);
            if (await Task.Run(() => Delta.Make(f.FullName, sig, tmp, ct), ct) is not var (size, hash)) return false;
            await using var fs = new FileStream(tmp, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16, true);
            var c = new ProgressContent(fs, size, x => progress(size == 0 ? f.Length : (long)((double)x / size * f.Length)), LimitFor(s), ct); c.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
            await Call(Req(s, HttpMethod.Put, url + "/api/patch" + q + "&h=" + hash, peerId, c), ct);
            DeltaSaved?.Invoke(f.Length - size); return true;
        }
        catch (InvalidOperationException) { return false; }   // 옛 파일이 없음 · 합치지 못함
        finally { try { File.Delete(tmp); } catch { } }
    }
    /// <summary>덜 보낸 바이트 (알림 · 시험용)</summary>
    public static event Action<long> DeltaSaved;
}
