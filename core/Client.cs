using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;

namespace ShareNow;

/// <summary>다른 ShareNow 로 보내기</summary>
public static class Client
{
    static readonly HttpClient Http = new(new SocketsHttpHandler { ConnectTimeout = TimeSpan.FromSeconds(6), UseProxy = false }) { Timeout = Timeout.InfiniteTimeSpan };

    public static async Task<JsonObject> Info(string baseUrl, TimeSpan timeout)
    {
        using var cts = new CancellationTokenSource(timeout);
        var s = await Http.GetStringAsync(baseUrl + "/api/info", cts.Token);
        return JsonNode.Parse(s) as JsonObject ?? throw new InvalidDataException();
    }

    static JsonObject From(Settings s) => new() { ["id"] = s.Id, ["name"] = s.Name, ["os"] = Net.OsName };

    static HttpRequestMessage Req(Settings s, HttpMethod m, string url, string peerId, HttpContent body)
    {
        var r = new HttpRequestMessage(m, url) { Content = body };
        var t = s.Trusted.FirstOrDefault(x => x.Id == peerId);
        if (t != null) r.Headers.Add("X-ShareNow-Key", t.Key);
        return r;
    }

    static async Task<JsonObject> Call(HttpRequestMessage r, CancellationToken ct)
    {
        using var res = await Http.SendAsync(r, ct);
        string txt = await res.Content.ReadAsStringAsync(ct);
        JsonObject o = null; try { o = JsonNode.Parse(txt) as JsonObject; } catch { }
        if (!res.IsSuccessStatusCode || o == null || (bool?)o["ok"] == false)
            throw new InvalidOperationException((string)o?["error"] ?? $"HTTP {(int)res.StatusCode}");
        return o;
    }

    /// <summary>실험실 '보내기 속도 제한': 초당 바이트 (0 = 제한 없음)</summary>
    public static long LimitFor(Settings s) => s.Lab("lab.speedLimit") ? 5L << 20 : 0;

    /// <summary>파일 보내기. 받는 쪽이 수락할 때까지(최대 90초) 기다림. progress(보낸 바이트, 전체)
    /// fileDone(i): i 번째 파일을 받는 쪽이 다 받음 · resume: 끊긴 뒤 남은 파일을 이어 보냄 (끊긴 뒤 이어 보내기용)
    /// names: 받는 쪽에 알릴 이름 (폴더째 보낼 때 "폴더/하위/파일" — 받는 쪽이 같은 구조로 저장). ct 로 취소</summary>
    public static async Task SendFiles(Settings s, string baseUrl, string peerId, IReadOnlyList<string> files, Action<long, long, string> progress = null, CancellationToken ct = default, IReadOnlyList<string> names = null, Action<int> fileDone = null, bool resume = false)
    {
        var infos = files.Select(f => new FileInfo(f)).ToList();
        long total = infos.Sum(f => f.Length), done = 0, limit = LimitFor(s);
        var ask = new JsonObject { ["from"] = From(s), ["files"] = new JsonArray(infos.Select((f, i) => (JsonNode)new JsonObject { ["name"] = names != null && i < names.Count && !string.IsNullOrEmpty(names[i]) ? names[i].Replace('\\', '/') : f.Name, ["size"] = f.Length }).ToArray()) };
        if (resume) ask["resume"] = true;   // 끊긴 뒤 이어 보내기: 받는 쪽(짝지은 기기)이 같은 폴더에 이어 담음
        progress?.Invoke(0, total, "받는 쪽의 수락을 기다리는 중…");
        var o = await Call(Req(s, HttpMethod.Post, baseUrl + "/api/ask", peerId, new StringContent(ask.ToJsonString(), Encoding.UTF8, "application/json")), ct);
        string token = (string)o["token"];
        for (int i = 0; i < infos.Count; i++)
        {
            var f = infos[i];
            long before = done;
            await using var fs = new FileStream(f.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1 << 16, true);
            var content = new ProgressContent(fs, f.Length, n => progress?.Invoke(before + n, total, f.Name), limit, ct);
            content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
            await Call(Req(s, HttpMethod.Put, $"{baseUrl}/api/upload?t={Uri.EscapeDataString(token)}&i={i}", peerId, content), ct);
            done += f.Length;
            fileDone?.Invoke(i);
        }
        progress?.Invoke(total, total, "완료");
    }

    public static Task SendText(Settings s, string baseUrl, string peerId, string text, bool clip = false, CancellationToken ct = default) =>
        Call(Req(s, HttpMethod.Post, baseUrl + "/api/text", peerId, new StringContent(new JsonObject { ["from"] = From(s), ["text"] = text, ["clip"] = clip }.ToJsonString(), Encoding.UTF8, "application/json")), ct);

    /// <summary>받는 쪽이 보여 주는 PIN 으로 짝짓기 → 서로 믿는 기기</summary>
    public static async Task<TrustedPeer> Pair(Settings s, string baseUrl, string pin, CancellationToken ct = default)
    {
        var o = await Call(new HttpRequestMessage(HttpMethod.Post, baseUrl + "/api/pair") { Content = new StringContent(new JsonObject { ["from"] = From(s), ["pin"] = pin.Trim() }.ToJsonString(), Encoding.UTF8, "application/json") }, ct);
        var tp = new TrustedPeer((string)o["id"], (string)o["name"], (string)o["key"], new Uri(baseUrl).Authority);
        s.Trusted.RemoveAll(x => x.Id == tp.Id); s.Trusted.Add(tp); s.Save();
        return tp;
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
