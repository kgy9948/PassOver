using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;

namespace ShareNow;

/// <summary>다른 ShareNow 로 보내기</summary>
public static partial class Client
{
    static readonly HttpClient Http = new(new SocketsHttpHandler { ConnectTimeout = TimeSpan.FromSeconds(6), UseProxy = false }) { Timeout = Timeout.InfiniteTimeSpan };

    public static async Task<JsonObject> Info(string baseUrl, TimeSpan timeout)
    {
        using var cts = new CancellationTokenSource(timeout);
        var s = await Http.GetStringAsync(baseUrl + "/api/info", cts.Token);
        return JsonNode.Parse(s) as JsonObject ?? throw new InvalidDataException();
    }

    internal static JsonObject From(Settings s) => new() { ["id"] = s.Id, ["name"] = s.Name, ["os"] = Net.OsName };

    internal static HttpRequestMessage Req(Settings s, HttpMethod m, string url, string peerId, HttpContent body)
    {
        var r = new HttpRequestMessage(m, url) { Content = body };
        // 짝지은 기기라는 표시는 그 주소를 열쇠로 확인한 뒤(Meet)에만 붙음
        var t = s.Trusted.FirstOrDefault(x => x.Id == peerId);
        if (t != null && Met.TryGetValue(MetKey(url, t), out var g) && DateTime.UtcNow < g.until) r.Headers.Add(g.header, g.value);
        return r;
    }

    internal static StringContent Json(JsonObject o) => new(o.ToJsonString(), Encoding.UTF8, "application/json");
    /// <summary>본문을 흘려 읽는 요청 (파일 받기)</summary>
    internal static async Task<HttpResponseMessage> Open(HttpRequestMessage r, CancellationToken ct)
    {
        var res = await Http.SendAsync(r, HttpCompletionOption.ResponseHeadersRead, ct); if (res.IsSuccessStatusCode) return res;
        string t = await res.Content.ReadAsStringAsync(ct); int code = (int)res.StatusCode; res.Dispose(); string e = null; try { e = (string)JsonNode.Parse(t)?["error"]; } catch { }
        throw new InvalidOperationException(e ?? $"HTTP {code}");
    }
    internal static async Task<JsonObject> Call(HttpRequestMessage r, CancellationToken ct)
    {
        using var res = await Http.SendAsync(r, ct);
        string txt = await res.Content.ReadAsStringAsync(ct);
        JsonObject o = null; try { o = JsonNode.Parse(txt) as JsonObject; } catch { }
        if (res.StatusCode == System.Net.HttpStatusCode.Unauthorized && (bool?)o?["stale"] == true) throw new Stale((string)o["error"]);
        if (!res.IsSuccessStatusCode || o == null || (bool?)o["ok"] == false)
            throw new InvalidOperationException((string)o?["error"] ?? $"HTTP {(int)res.StatusCode}");
        return o;
    }

    /// <summary>실험실 '보내기 속도 제한': 초당 바이트 (0 = 제한 없음)</summary>
    public static long LimitFor(Settings s) => s.Lab("lab.speedLimit") ? 5L << 20 : 0;

    /// <summary>파일 보내기. 받는 쪽이 수락할 때까지(최대 90초) 기다림. progress(보낸 바이트, 전체)
    /// fileDone(i): i 번째 파일을 받는 쪽이 다 받음 · resume: 끊긴 뒤 남은 파일을 이어 보냄 (끊긴 뒤 이어 보내기용)
    /// names: 받는 쪽에 알릴 이름 (폴더째 보낼 때 "폴더/하위/파일" — 받는 쪽이 같은 구조로 저장). ct 로 취소</summary>
    public static async Task SendFiles(Settings s, string baseUrl, string peerId, IReadOnlyList<string> files, Action<long, long, string> progress = null, CancellationToken ct = default, IReadOnlyList<string> names = null, Action<int> fileDone = null, bool resume = false, SendInfo info = null)
    {
        var infos = files.Select(f => new FileInfo(f)).ToList();
        long total = infos.Sum(f => f.Length), done = 0, limit = LimitFor(s);
        string NameOf(int i) => names != null && i < names.Count && !string.IsNullOrEmpty(names[i]) ? names[i].Replace('\\', '/') : infos[i].Name;
        var ask = new JsonObject { ["from"] = From(s), ["files"] = new JsonArray(infos.Select((f, i) => (JsonNode)new JsonObject { ["name"] = NameOf(i), ["size"] = f.Length, ["m"] = Ledger.Ms(f.LastWriteTimeUtc) }).ToArray()) };
        if (resume) ask["resume"] = true;   // 끊긴 뒤 이어 보내기: 받는 쪽(짝지은 기기)이 같은 폴더에 이어 담음
        if (info != null) { ask["xid"] = info.Xid; if (info.Title != null) ask["title"] = info.Title; if (info.Note != null) ask["note"] = info.Note; }
        progress?.Invoke(0, total, Net.T("받는 쪽의 수락을 기다리는 중…", "Waiting for them to accept…"));
        var o = await Post(s, baseUrl, "/api/ask", peerId, ask, ct);
        string token = (string)o["token"];
        if (info != null)
        {
            info.Token = token; info.Can = (o["can"] as JsonArray)?.Select(x => (string)x).ToHashSet() ?? new(); info.Asked?.Invoke();
            // 옛 버전은 묶음 이름 · 메모를 모름: 메모는 글로 따로 한 번 보냄
            if (!info.Can.Contains("note") && info.Note != null && !info.NoteSent) { info.NoteSent = true; try { await SendText(s, baseUrl, peerId, (info.Title != null ? info.Title + "\n" : "") + info.Note, false, ct); } catch (Exception) when (!ct.IsCancellationRequested) { } }
        }
        var have = o["have"] as JsonObject;
        bool stream = (bool?)o["stream"] == true;   // 받는 쪽이 1.7.0 이상: 작은 파일을 요청 하나에 이어 붙여 보냄
        for (int i = 0; i < infos.Count;)
        {
            if ((bool?)have?[i.ToString()]?["d"] == true) { done += infos[i].Length; progress?.Invoke(done, total, infos[i].Name); fileDone?.Invoke(i); i++; continue; }   // 이미 다 받은 파일
            // 끊겼던 파일: 받는 쪽이 가진 데까지 정말 같은 내용이면 그 뒤만 보냄
            long skip = 0;
            if (have?[i.ToString()] is JsonObject hv && (long?)hv["o"] is long off && off > 0 && off <= infos[i].Length)
                try { if (Ledger.TailHash(infos[i].FullName, off) == (string)hv["c"]) skip = off; } catch (IOException) { }
            if (skip == 0 && info != null && info.Can.Contains("delta") && s.Lab("lab.delta") && infos[i].Length is >= Delta.MinSize and <= Delta.MaxSize && await Counted(info, SendDelta(s, baseUrl, peerId, token, i, infos[i], x => progress?.Invoke(done + x, total, infos[i].Name), ct)))
            { done += infos[i].Length; fileDone?.Invoke(i); i++; continue; }
            // 이어 붙일 묶음: 8 MB 보다 작은 파일을 1000개 · 64 MB 까지 (끊기면 묶음째 다시 보내므로 너무 크게는 안 함)
            int n = 1; long bytes = infos[i].Length - skip;
            if (stream && skip == 0 && infos[i].Length < (8 << 20))
                while (i + n < infos.Count && n < 1000 && have?[(i + n).ToString()] == null && infos[i + n].Length < (8 << 20) && bytes + infos[i + n].Length <= (64 << 20)) bytes += infos[i + n++].Length;
            long before = done + skip; int first = i, count = n;
            await using var ms = new MultiFileStream(infos.Skip(i).Take(n).Select(f => f.FullName).ToList(), skip);
            var content = new ProgressContent(ms, bytes, x => progress?.Invoke(before + x, total, infos[Math.Min(first + ms.Index, infos.Count - 1)].Name), limit, ct);
            content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
            await Call(Req(s, HttpMethod.Put, $"{baseUrl}/api/upload?t={Uri.EscapeDataString(token)}&i={i}" + (n > 1 ? $"&n={n}" : "") + (skip > 0 ? $"&o={skip}" : ""), peerId, content), ct);
            done += bytes + skip;
            for (int k = 0; k < count; k++) fileDone?.Invoke(first + k);
            i += n;
        }
        progress?.Invoke(total, total, Net.T("완료", "Done"));
    }

    static async Task<bool> Counted(SendInfo i, Task<bool> t) { i.Counting = true; try { return await t; } finally { i.Counting = false; } }

    public static Task SendText(Settings s, string baseUrl, string peerId, string text, bool clip = false, CancellationToken ct = default) =>
        Post(s, baseUrl, "/api/text", peerId, new JsonObject { ["from"] = From(s), ["text"] = text, ["clip"] = clip }, ct);

    /// <summary>받는 쪽이 보여 주는 PIN 으로 짝짓기 → 서로 믿는 기기</summary>
    public static async Task<TrustedPeer> Pair(Settings s, string baseUrl, string pin, CancellationToken ct = default)
    {
        var me = From(s); if (s.Port != Settings.DefaultPort) me["port"] = s.Port;   // 받는 포트를 바꿔 쓰는 기기: 상대가 나중에 이쪽을 찾을 수 있게
        var o = await Call(new HttpRequestMessage(HttpMethod.Post, baseUrl + "/api/pair") { Content = new StringContent(new JsonObject { ["from"] = me, ["pin"] = pin.Trim() }.ToJsonString(), Encoding.UTF8, "application/json") }, ct);
        var tp = new TrustedPeer((string)o["id"], (string)o["name"], (string)o["key"], new Uri(baseUrl).Authority);
        s.Trust(l => l.Where(x => x.Id != tp.Id).Append(tp));
        return tp;
    }

    /// <summary>여러 파일을 차례로 읽는 스트림 (이어 보내기). Index = 지금 읽는 파일</summary>
    sealed class MultiFileStream : Stream
    {
        readonly List<string> _files; FileStream _cur; public int Index { get; private set; }
        long _skip;
        public MultiFileStream(List<string> files, long skip = 0) { _files = files; _skip = skip; }
        public override async ValueTask<int> ReadAsync(Memory<byte> b, CancellationToken ct = default)
        {
            while (Index < _files.Count)
            {
                if (_cur == null) { _cur = new FileStream(_files[Index], FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1 << 16, true); if (_skip > 0) { _cur.Position = _skip; _skip = 0; } }
                int n = await _cur.ReadAsync(b, ct);
                if (n > 0) return n;
                await _cur.DisposeAsync(); _cur = null; Index++;
            }
            return 0;
        }
        public override int Read(byte[] b, int o, int c) => ReadAsync(b.AsMemory(o, c)).AsTask().GetAwaiter().GetResult();
        public override bool CanRead => true; public override bool CanSeek => false; public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException(); public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { } public override long Seek(long o, SeekOrigin so) => throw new NotSupportedException();
        public override void SetLength(long v) => throw new NotSupportedException(); public override void Write(byte[] b, int o, int c) => throw new NotSupportedException();
        protected override void Dispose(bool d) { _cur?.Dispose(); base.Dispose(d); }
        public override async ValueTask DisposeAsync() { if (_cur != null) await _cur.DisposeAsync(); await base.DisposeAsync(); }
    }

    sealed class ProgressContent : HttpContent
    {
        readonly Stream _s; readonly long _len; readonly Action<long> _p; readonly long _limit; readonly CancellationToken _ct;
        public ProgressContent(Stream s, long len, Action<long> p, long limit = 0, CancellationToken ct = default) { _s = s; _len = len; _p = p; _limit = limit; _ct = ct; }
        protected override async Task SerializeToStreamAsync(Stream target, System.Net.TransportContext c)
        {
            var buf = new byte[1 << 16]; long sent = 0; int n; var sw = System.Diagnostics.Stopwatch.StartNew(); long last = -1000;
            while ((n = await _s.ReadAsync(buf, _ct)) > 0)
            {
                await target.WriteAsync(buf.AsMemory(0, n), _ct); sent += n;
                if (_limit > 0) { long ahead = sent * 1000 / _limit - sw.ElapsedMilliseconds; if (ahead > 5) await Task.Delay((int)Math.Min(ahead, 2000), _ct); }
                if (sw.ElapsedMilliseconds - last > 200) { last = sw.ElapsedMilliseconds; _p(sent); }
            }
            _p(sent);
        }
        protected override bool TryComputeLength(out long length) { length = _len; return true; }
    }
}
