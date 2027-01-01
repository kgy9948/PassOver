using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;

namespace ShareNow;

/// <summary>다른 ShareNow 로 보내기</summary>
public static partial class Client
{
    // 답은 64 MB 까지만 읽음 (아무 기기나 끝없는 답으로 메모리를 채우지 못하게)
    static readonly HttpClient Http = new(new SocketsHttpHandler { ConnectTimeout = TimeSpan.FromSeconds(6), UseProxy = false }) { Timeout = Timeout.InfiniteTimeSpan, MaxResponseContentBufferSize = 64 << 20 };
    /// <summary>잠긴 길로 가는 요청 (Tunnel). 연결마다 새로 잠그고 다시 쓰지 않음</summary>
    static readonly HttpClient Tight = new(new SocketsHttpHandler { ConnectTimeout = TimeSpan.FromSeconds(10), UseProxy = false, PooledConnectionLifetime = TimeSpan.Zero, ConnectCallback = async (c, ct) => c.InitialRequestMessage.Options.TryGetValue(LockTo, out var to) ? await Tunnel.Connect(c.DnsEndPoint, to.me, to.peer, ct) : throw new InvalidOperationException("lock") }) { Timeout = Timeout.InfiniteTimeSpan, MaxResponseContentBufferSize = 64 << 20 };
    static readonly HttpRequestOptionsKey<(string me, TrustedPeer peer)> LockTo = new("passover-lock");
    static async Task<HttpResponseMessage> Go(HttpRequestMessage r, HttpCompletionOption o, CancellationToken ct)
    {
        try { return await (r.Options.TryGetValue(LockTo, out _) ? Tight : Http).SendAsync(r, o, ct); }
        catch (HttpRequestException e) when (e.InnerException is Tunnel.Refused) { throw new Stale(Net.T("짝지은 기기인지 다시 확인해야 합니다", "Pairing has to be checked again")); }
    }

    /// <summary>s: 짝지은 기기에만 보이기를 켠 상대도 답하게, 누가 묻는지 알림</summary>
    public static async Task<JsonObject> Info(string baseUrl, TimeSpan timeout, Settings who = null)
    {
        using var cts = new CancellationTokenSource(timeout);
        var s = await Http.GetStringAsync(baseUrl + "/api/info" + (who == null ? "" : "?who=" + Uri.EscapeDataString(who.Id)), cts.Token);
        return JsonNode.Parse(s) as JsonObject ?? throw new InvalidDataException();
    }

    internal static JsonObject From(Settings s) => new() { ["id"] = s.Id, ["name"] = s.Name, ["os"] = Net.OsName };

    internal static HttpRequestMessage Req(Settings s, HttpMethod m, string url, string peerId, HttpContent body)
    {
        var r = new HttpRequestMessage(m, url) { Content = body };
        // 짝지은 기기라는 표시는 그 주소를 열쇠로 확인한 뒤(Meet)에만 붙음
        var t = s.Trusted.FirstOrDefault(x => x.Id == peerId);
        if (t != null && Met.TryGetValue(MetKey(url, t), out var g) && DateTime.UtcNow < g.until) { if (g.header == null) r.Options.Set(LockTo, (s.Id, t)); else r.Headers.Add(g.header, g.value); }
        return r;
    }

    internal static StringContent Json(JsonObject o) => new(o.ToJsonString(Plain), Encoding.UTF8, "application/json");
    /// <summary>본문을 흘려 읽는 요청 (파일 받기)</summary>
    internal static async Task<HttpResponseMessage> Open(HttpRequestMessage r, CancellationToken ct)
    {
        var res = await Go(r, HttpCompletionOption.ResponseHeadersRead, ct); if (res.IsSuccessStatusCode) return res;
        string t = await res.Content.ReadAsStringAsync(ct); int code = (int)res.StatusCode; res.Dispose(); string e = null; try { e = (string)JsonNode.Parse(t)?["error"]; } catch { }
        throw new InvalidOperationException(e ?? $"HTTP {code}");
    }
    internal static async Task<JsonObject> Call(HttpRequestMessage r, CancellationToken ct)
    {
        using var res = await Go(r, HttpCompletionOption.ResponseContentRead, ct);
        string txt = await res.Content.ReadAsStringAsync(ct);
        JsonObject o = null; try { o = JsonNode.Parse(txt) as JsonObject; } catch { }
        if (res.StatusCode == System.Net.HttpStatusCode.Unauthorized && (bool?)o?["stale"] == true) throw new Stale((string)o["error"]);
        if ((bool?)o?["bad"] == true) throw new Damaged((string)o["error"]);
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
        var infos = files.Select(f => new FileInfo(f)).ToList(); if (infos.FirstOrDefault(f => !f.Exists) is { } lost) throw SourceError.Gone(lost.Name);
        long total = infos.Sum(f => f.Length), done = 0, limit = LimitFor(s);
        string NameOf(int i) => names != null && i < names.Count && !string.IsNullOrEmpty(names[i]) ? names[i].Replace('\\', '/') : infos[i].Name;
        var ask = new JsonObject { ["from"] = From(s), ["files"] = new JsonArray(infos.Select((f, i) => (JsonNode)new JsonObject { ["name"] = NameOf(i), ["size"] = f.Length, ["m"] = Ledger.Ms(f.LastWriteTimeUtc), ["x"] = !OperatingSystem.IsWindows() && (f.UnixFileMode & UnixFileMode.UserExecute) != 0 ? true : null }).Select(Lean).ToArray()) };
        if (resume) ask["resume"] = true;   // 끊긴 뒤 이어 보내기: 받는 쪽(짝지은 기기)이 같은 폴더에 이어 담음
        if (info != null) { ask["xid"] = info.Xid; if (info.Title != null) ask["title"] = info.Title; if (info.Note != null) ask["note"] = info.Note; if (info.Dirs.Count > 0) ask["dirs"] = new JsonArray(info.Dirs.Select(x => (JsonNode)x).ToArray()); if (info.Into) ask["into"] = true; if (info.For != null) ask["for"] = new JsonObject { ["id"] = info.For.Id, ["name"] = info.For.Name }; if (info.Via != null) ask["via"] = new JsonObject { ["name"] = info.Via }; }
        // 1.11.2 까지의 받는 쪽은 5000개 · 목록 1 MB 까지만: 잘라 보내지 않고 알려 줌
        if ((infos.Count > FolderList.OldMax || ask.ToJsonString(Plain).Length > 300_000 && Encoding.UTF8.GetByteCount(ask.ToJsonString(Plain)) >= 1 << 20) && !CanDo(await Info(baseUrl, TimeSpan.FromSeconds(8)), "many"))
            throw new InvalidOperationException(Net.T($"상대 기기의 PassOver 가 옛 버전이라 파일 {infos.Count}개를 한 번에 받지 못합니다. 상대도 업데이트하거나, 나누어 또는 압축해서 보내세요.", $"The other device has an older PassOver that can't take {infos.Count} files at once. Update it, or send them in parts or as an archive."));
        progress?.Invoke(0, total, Net.T("받는 쪽의 수락을 기다리는 중…", "Waiting for them to accept…"));
        var o = await InTime(125, ct, c => Post(s, baseUrl, "/api/ask", peerId, ask, c));
        string token = (string)o["token"];
        var can = (o["can"] as JsonArray)?.Select(x => (string)x).ToHashSet() ?? new(); bool sum = can.Contains("sum");   // sum: 파일마다 내용의 확인값을 뒤에 붙임
        if (info != null)
        {
            info.Token = token; info.Can = can; info.Asked?.Invoke();
            // 옛 버전은 묶음 이름 · 메모를 모름: 메모는 글로 따로 한 번 보냄
            if (!info.Can.Contains("note") && info.Note != null && !info.NoteSent) { info.NoteSent = true; try { await SendText(s, baseUrl, peerId, (info.Title != null ? info.Title + "\n" : "") + info.Note, false, ct); } catch (Exception) when (!ct.IsCancellationRequested) { } }
        }
        var have = o["have"] as JsonObject;
        bool stream = (bool?)o["stream"] == true;   // 받는 쪽이 1.7.0 이상: 작은 파일을 요청 하나에 이어 붙여 보냄
        int most = 200;   // 한 번에 이어 붙일 개수: 받는 쪽이 저장하는 빠르기에 맞춰 늘리고 줄임 (폰은 파일 하나에 수십 ms 가 걸려, 1000개씩 보내면 답이 늦어 끊긴 것으로 보였음)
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
                while (i + n < infos.Count && n < most && have?[(i + n).ToString()] == null && infos[i + n].Length < (8 << 20) && bytes + infos[i + n].Length <= (64 << 20)) bytes += infos[i + n++].Length;
            long before = done + skip; int first = i, count = n;
            await using var ms = new MultiFileStream(infos.GetRange(i, n), skip, sum, info);
            var content = new ProgressContent(ms, bytes + (sum ? 32L * n : 0), _ => progress?.Invoke(before + ms.Data, total, infos[Math.Min(first + ms.Index, infos.Count - 1)].Name), limit, ct) { Info = info };
            content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
            long began = Environment.TickCount64; if (info != null) info.Written = false;
            try { await Call(Req(s, HttpMethod.Put, $"{baseUrl}/api/upload?t={Uri.EscapeDataString(token)}&i={i}" + (n > 1 ? $"&n={n}" : "") + (skip > 0 ? $"&o={skip}" : "") + (sum ? "&s=1" : ""), peerId, content), ct); }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                for (var e = ex; e != null; e = e.InnerException) if (e is SourceError) throw e;
                // 받는 쪽이 스스로 멈춘 것(공간 부족 등)이면 '끊김' 이 아니라 그 까닭으로
                if (IsNetError(ex) && can.Contains("why")) { string why = null; try { why = (string)(await InTime(4, ct, c => Call(Req(s, HttpMethod.Get, $"{baseUrl}/api/why?t={Uri.EscapeDataString(token)}", peerId, null), c)))["error"]; } catch { } if (why != null) throw new InvalidOperationException(why); }
                throw;
            }
            if (n == most) most = Environment.TickCount64 - began is var took && took < 2500 ? Math.Min(1000, most * 2) : took > 8000 ? Math.Max(25, most / 2) : most;
            done += bytes + skip;
            for (int k = 0; k < count; k++) fileDone?.Invoke(first + k);
            i += n;
        }
        progress?.Invoke(total, total, Net.T("완료", "Done"));
    }

    static async Task<bool> Counted(SendInfo i, Task<bool> t) { i.Counting = true; try { return await t; } finally { i.Counting = false; } }

    public static Task SendText(Settings s, string baseUrl, string peerId, string text, bool clip = false, CancellationToken ct = default) =>
        InTime(30, ct, c => Post(s, baseUrl, "/api/text", peerId, new JsonObject { ["from"] = From(s), ["text"] = text, ["clip"] = clip }, c));
    static JsonNode Lean(JsonNode n) { var o = (JsonObject)n; if (o["x"] == null) o.Remove("x"); return o; }
    static readonly System.Text.Json.JsonSerializerOptions Plain = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    /// <summary>답이 없는 상대를 끝없이 기다리지 않게</summary>
    static async Task<T> InTime<T>(int seconds, CancellationToken ct, Func<CancellationToken, Task<T>> f)
    {
        using var t = CancellationTokenSource.CreateLinkedTokenSource(ct); t.CancelAfter(seconds * 1000);
        try { return await f(t.Token); } catch (OperationCanceledException) when (!ct.IsCancellationRequested) { throw new TimeoutException(Net.T("상대 기기가 답하지 않습니다", "The other device does not answer")); }
    }

    /// <summary>받는 쪽이 보여 주는 PIN 으로 짝짓기 → 서로 믿는 기기. 양쪽이 1.12.0 이상이면 PIN 도 열쇠도 망에 내보내지 않음 (Pake)</summary>
    public static async Task<TrustedPeer> Pair(Settings s, string baseUrl, string pin, CancellationToken ct = default)
    {
        pin = pin.Trim().Replace(" ", ""); var me = From(s); if (s.Port != Settings.DefaultPort) me["port"] = s.Port;   // 받는 포트를 바꿔 쓰는 기기: 상대가 나중에 이쪽을 찾을 수 있게
        HttpRequestMessage Ask(string path, JsonObject b) => new(HttpMethod.Post, baseUrl + path) { Content = Json(b) };
        var info = await Info(baseUrl, TimeSpan.FromSeconds(8), s); string there = (string)info["id"]; TrustedPeer tp;
        if (there == s.Id) throw new InvalidOperationException(Net.T("이 기기 자신의 주소입니다", "That is this device's own address"));
        if (CanDo(info, "pake") && Node.GoodId(there))
        {
            string sid = Node.NewToken(12); using var k = Tunnel.NewKey(); string yc = Tunnel.B64(await Task.Run(() => Pake.Share(k, Pake.Base(pin, sid, s.Id, there)), ct));
            var o = await InTime(20, ct, c => Call(Ask("/api/pair2", new JsonObject { ["from"] = me.DeepClone(), ["sid"] = sid, ["y"] = yc }), c)); string ys = (string)o["y"];
            var r = Pake.Finish(k, Tunnel.UnB64(ys, 32), sid, s.Id, there, yc, ys) ?? throw new InvalidOperationException("pair2");
            o = await InTime(20, ct, c => Call(Ask("/api/pair2", new JsonObject { ["sid"] = sid, ["c"] = r.FromClient }), c));
            if (!Proof.Same((string)o["m"], r.FromServer)) throw new InvalidOperationException(Net.T("상대 기기를 확인하지 못해 짝짓지 않았습니다", "Not paired: the other device could not be confirmed"));
            tp = new TrustedPeer(there, Net.OneLine((string)o["name"], 60) ?? there, r.Key, new Uri(baseUrl).Authority) { Proves = true, Locks = true, Fresh = true };
        }
        else
        {
            var o = await InTime(20, ct, c => Call(Ask("/api/pair", new JsonObject { ["from"] = me, ["pin"] = pin }), c));
            tp = new TrustedPeer((string)o["id"], Net.OneLine((string)o["name"], 60) ?? (string)o["id"], (string)o["key"], new Uri(baseUrl).Authority);
        }
        s.Trust(l => l.Where(x => x.Id != tp.Id).Append(tp));
        return tp;
    }

    /// <summary>
    /// 여러 파일을 차례로 읽는 스트림 (이어 보내기). 보내겠다고 한 크기만큼만 읽고, 다 읽은 순간 원본이 그사이 바뀌었으면 마지막 조각을 내놓지 않고 멈춤 (반쯤 옛 내용 · 반쯤 새 내용인 파일이 가지 않게).
    /// sum: 파일마다 뒤에 전체 내용의 SHA-256 을 붙임. Index = 지금 읽는 파일, Data = 지금까지 내놓은 내용 바이트
    /// </summary>
    sealed class MultiFileStream : Stream
    {
        readonly List<(string path, string name, long len, DateTime at)> _files; readonly bool _sum; readonly SendInfo _info; FileStream _cur; System.Security.Cryptography.IncrementalHash _sha; byte[] _tail; int _tailAt; long _left, _skip;
        public int Index { get; private set; } public long Data { get; private set; }
        public MultiFileStream(List<FileInfo> files, long skip, bool sum, SendInfo info) { _files = files.Select(f => (f.FullName, f.Name, f.Length, f.LastWriteTimeUtc)).ToList(); _skip = skip; _sum = sum; _info = info; }
        public override async ValueTask<int> ReadAsync(Memory<byte> b, CancellationToken ct = default)
        {
            while (true)
            {
                if (_tail != null) { int k = Math.Min(b.Length, 32 - _tailAt); _tail.AsMemory(_tailAt, k).CopyTo(b); _tailAt += k; if (_tailAt == 32) { _tail = null; Index++; } return k; }
                if (Index >= _files.Count) return 0;
                var f = _files[Index];
                try
                {
                    if (_cur == null)
                    {
                        _cur = new FileStream(f.path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16, true); if (_sum) _sha = System.Security.Cryptography.IncrementalHash.CreateHash(System.Security.Cryptography.HashAlgorithmName.SHA256);
                        _left = f.len - _skip; if (_skip > 0) await Ahead(ct); if (_left == 0) Same(f);
                    }
                    if (_left > 0)
                    {
                        int n = await _cur.ReadAsync(b[..(int)Math.Min(b.Length, _left)], ct); if (n <= 0) throw SourceError.Changed(f.name);
                        _left -= n; _sha?.AppendData(b.Span[..n]); if (_left == 0) Same(f); Data += n; return n;
                    }
                }
                catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException) { throw SourceError.Gone(f.name); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { throw SourceError.Closed(f.name); }
                await _cur.DisposeAsync(); _cur = null; if (_sum) { _tail = _sha.GetHashAndReset(); _tailAt = 0; _sha.Dispose(); } else Index++;
            }
        }
        /// <summary>이어 보낼 때: 이미 가 있는 앞부분도 확인값에 넣음 (받는 쪽도 똑같이 하므로 그동안은 멈춘 것이 아님)</summary>
        async Task Ahead(CancellationToken ct)
        {
            if (!_sum) { _cur.Position = _skip; _skip = 0; return; }
            long t0 = Environment.TickCount64; if (_info != null) _info.Counting = true;
            try { var b = new byte[1 << 20]; while (_skip > 0) { int n = await _cur.ReadAsync(b.AsMemory(0, (int)Math.Min(b.Length, _skip)), ct); if (n <= 0) throw new EndOfStreamException(); _sha.AppendData(b, 0, n); _skip -= n; } }
            finally { if (_info != null) { _info.Counting = false; _info.Grace = Environment.TickCount64 + (Environment.TickCount64 - t0) * 8; } }
        }
        static void Same((string path, string name, long len, DateTime at) f) { var i = new FileInfo(f.path); if (!i.Exists) throw SourceError.Gone(f.name); if (i.Length != f.len || i.LastWriteTimeUtc != f.at) throw SourceError.Changed(f.name); }
        public override int Read(byte[] b, int o, int c) => ReadAsync(b.AsMemory(o, c)).AsTask().GetAwaiter().GetResult();
        public override bool CanRead => true; public override bool CanSeek => false; public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException(); public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { } public override long Seek(long o, SeekOrigin so) => throw new NotSupportedException();
        public override void SetLength(long v) => throw new NotSupportedException(); public override void Write(byte[] b, int o, int c) => throw new NotSupportedException();
        protected override void Dispose(bool d) { _cur?.Dispose(); _sha?.Dispose(); base.Dispose(d); }
        public override async ValueTask DisposeAsync() { if (_cur != null) await _cur.DisposeAsync(); await base.DisposeAsync(); }
    }

    sealed class ProgressContent : HttpContent
    {
        readonly Stream _s; readonly long _len; readonly Action<long> _p; readonly long _limit; readonly CancellationToken _ct;
        public ProgressContent(Stream s, long len, Action<long> p, long limit = 0, CancellationToken ct = default) { _s = s; _len = len; _p = p; _limit = limit; _ct = ct; }
        protected override async Task SerializeToStreamAsync(Stream target, System.Net.TransportContext c)
        {
            // 읽기 · 확인값 셈과 암호화 · 내보내기를 나란히: 칸 둘을 번갈아 씀
            byte[] buf = new byte[Math.Clamp(_len, 1 << 16, 1 << 17)], next = new byte[buf.Length]; long sent = 0; int n; var sw = System.Diagnostics.Stopwatch.StartNew(); long last = -1000;
            async Task<int> Fill(byte[] b) { int got = 0; for (int k; got < b.Length && (k = await _s.ReadAsync(b.AsMemory(got), _ct)) > 0;) got += k; return got; }
            var coming = Fill(buf);
            try
            {
            while ((n = await coming) > 0)
            {
                var to = next; coming = n < buf.Length ? Task.FromResult(0) : Task.Run(() => Fill(to));
                await target.WriteAsync(buf.AsMemory(0, n), _ct); sent += n; (buf, next) = (next, buf);
                if (_limit > 0) { long ahead = sent * 1000 / _limit - sw.ElapsedMilliseconds; if (ahead > 5) await Task.Delay((int)Math.Min(ahead, 2000), _ct); }
                if (sw.ElapsedMilliseconds - last > 200) { last = sw.ElapsedMilliseconds; _p(sent); }
            }
            }
            catch { try { await coming; } catch (Exception e) when (e is SourceError) { throw; } catch { } throw; }   // 읽던 것이 끝난 뒤에 파일을 닫게 · 원본의 문제면 그 까닭으로
            _p(sent); if (Info != null) Info.Written = true;
        }
        public SendInfo Info;
        protected override bool TryComputeLength(out long length) { length = _len; return true; }
    }
}
