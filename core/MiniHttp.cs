using System.Net;
using System.Net.Sockets;
using System.Text;

namespace ShareNow;

/// <summary>요청 하나 (연결당 하나, Connection: close)</summary>
public sealed class Req
{
    public string Method, Path, RawQuery = "";
    public Dictionary<string, string> Headers = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, string> Query = new(StringComparer.OrdinalIgnoreCase);
    public long Length = -1;
    public Stream Body;
    public IPAddress Remote;
    /// <summary>잠긴 길로 온 짝지은 기기 (열쇠로 확인됨). 잠기지 않은 연결이면 null</summary>
    public TrustedPeer Peer;
    /// <summary>연결을 끊음 (이어 받기가 새로 왔거나, 아무것도 안 온 지 오래됨)</summary>
    public Action Abort = () => { };
    /// <summary>상대가 연결을 끊었는지 (받을지 묻는 동안 보낸 쪽이 취소함)</summary>
    public Func<bool> Gone = () => false;
    public string Q(string k) => Query.TryGetValue(k, out var v) ? v : null;
    public string H(string k) => Headers.TryGetValue(k, out var v) ? v : null;
    public async Task<string> TextAsync(int max = 4 << 20)
    {
        if (Length > max) throw new InvalidDataException(Net.T($"너무 깁니다 (한 번에 {Net.NiceSize(max)} 까지)", $"Too long (up to {Net.NiceSize(max)} at once)"));
        // 큰 목록은 한꺼번에 셋까지만 메모리에 올리고, 한 글자씩 흘리며 붙잡고 있는 상대는 끊음
        bool big = Length > 1 << 20; using var late = new CancellationTokenSource(TimeSpan.FromSeconds(30 + Math.Max(0, Length) / 32768)); if (big) await Big.WaitAsync(late.Token);
        try { using var r = new StreamReader(Body, Encoding.UTF8); return await r.ReadToEndAsync(late.Token); }
        catch (OperationCanceledException) { Abort(); throw new IOException("slow body"); }
        finally { if (big) Big.Release(); }
    }
    static readonly SemaphoreSlim Big = new(3, 3);
}

public sealed class Res
{
    readonly Stream _s;
    public bool Sent;
    public Res(Stream s) { _s = s; }

    public async Task Send(int status, string type, byte[] body, params (string, string)[] headers)
    {
        await Head(status, type, body.Length, headers);
        await _s.WriteAsync(body);
    }
    public Task Text(int status, string text, string type = "text/plain; charset=utf-8") => Send(status, type, Encoding.UTF8.GetBytes(text));
    public Task Json(System.Text.Json.Nodes.JsonNode n, int status = 200) => Text(status, n.ToJsonString(), "application/json; charset=utf-8");
    public Task Html(string html) => Text(200, html, "text/html; charset=utf-8");

    public async Task Head(int status, string type, long length, params (string, string)[] headers)
    {
        Sent = true;
        var sb = new StringBuilder();
        sb.Append("HTTP/1.1 ").Append(status).Append(' ').Append(Reason(status)).Append("\r\n");
        sb.Append("Content-Type: ").Append(type).Append("\r\n");
        if (length >= 0) sb.Append("Content-Length: ").Append(length).Append("\r\n");
        sb.Append("Connection: close\r\nCache-Control: no-store\r\nX-Content-Type-Options: nosniff\r\nReferrer-Policy: no-referrer\r\n");
        foreach (var (k, v) in headers) sb.Append(k).Append(": ").Append(v).Append("\r\n");
        sb.Append("\r\n");
        await _s.WriteAsync(Encoding.UTF8.GetBytes(sb.ToString()));
    }

    public async Task File(string path, string downloadName, CancellationToken ct = default)
    {
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16, true);
        string enc = Uri.EscapeDataString(downloadName);
        await Head(200, MimeOf(downloadName), fs.Length, ("Content-Disposition", $"attachment; filename=\"{Ascii(downloadName)}\"; filename*=UTF-8''{enc}"));
        await fs.CopyToAsync(_s, 1 << 16, ct);
    }

    static string Ascii(string s) => new string(s.Select(c => c < 128 && c != '"' && c != '\\' ? c : '_').ToArray());
    public static string MimeOf(string name) => Path.GetExtension(name).ToLowerInvariant() switch
    {
        ".png" => "image/png", ".jpg" or ".jpeg" => "image/jpeg", ".gif" => "image/gif", ".webp" => "image/webp",
        ".mp4" => "video/mp4", ".mp3" => "audio/mpeg", ".pdf" => "application/pdf", ".txt" => "text/plain; charset=utf-8",
        ".zip" => "application/zip", _ => "application/octet-stream"
    };
    static string Reason(int s) => s switch { 200 => "OK", 204 => "No Content", 400 => "Bad Request", 401 => "Unauthorized", 403 => "Forbidden", 429 => "Too Many Requests", 415 => "Unsupported Media Type", 404 => "Not Found", 409 => "Conflict", 410 => "Gone", 413 => "Payload Too Large", 500 => "Internal Server Error", _ => "OK" };
}

/// <summary>아주 작은 HTTP/1.1 서버 (TcpListener, IPv4 + IPv6). 외부 라이브러리 · 관리자 권한 없이 Windows · Linux 에서 동작</summary>
public sealed class MiniHttp : IDisposable
{
    TcpListener _l;
    readonly Func<Req, Res, Task> _handler;
    /// <summary>잠긴 길 열기 (Tunnel.Answer). null 이면 이 서버는 잠글 줄 모름</summary>
    public Func<Req, (TrustedPeer peer, System.Text.Json.Nodes.JsonObject answer, Tunnel.Keys keys)?> Locker;
    /// <summary>한꺼번에 열어 둘 수 있는 연결: 주소 하나 · 모두 (같은 Wi-Fi 의 누가 연결만 잔뜩 열어 메모리를 채우지 못하게)</summary>
    public const int PerAddress = 64, InAll = 400;
    readonly Dictionary<IPAddress, int> _open = new(); int _all;
    readonly CancellationTokenSource _cts = new();
    public int Port { get; private set; }
    public event Action<string> Log;

    public MiniHttp(Func<Req, Res, Task> handler) { _handler = handler; }

    /// <summary>port 가 쓰이고 있으면 다음 번호로 (최대 +20)</summary>
    /// <summary>시험용 (환경 변수 SHARENOW_LOCAL=1): 이 PC 안에서만 받고 주변 기기를 찾지 않음</summary>
    public static readonly bool LocalOnly = Environment.GetEnvironmentVariable("SHARENOW_LOCAL") == "1";
    public int Start(int port)
    {
        bool v4 = false;
        for (int p = port; p < port + 20; p++)
        {
            try
            {
                var l = new TcpListener(LocalOnly ? IPAddress.Loopback : v4 ? IPAddress.Any : IPAddress.IPv6Any, p);
                if (!LocalOnly && !v4) try { l.Server.DualMode = true; } catch { l = new TcpListener(IPAddress.Any, p); }
                l.Start(64);
                _l = l; Port = p;
                _ = Task.Run(AcceptLoop);
                return p;
            }
            catch (SocketException e) when (e.SocketErrorCode is SocketError.AddressFamilyNotSupported or SocketError.ProtocolFamilyNotSupported && !v4) { v4 = true; p--; }   // IPv6 를 꺼 둔 리눅스
            catch (SocketException) { }
        }
        throw new InvalidOperationException($"포트 {port}~{port + 19} 를 열 수 없습니다");
    }

    async Task AcceptLoop()
    {
        while (!_cts.IsCancellationRequested)
        {
            TcpClient c;
            try { c = await _l.AcceptTcpClientAsync(_cts.Token); } catch (SocketException) when (!_cts.IsCancellationRequested) { await Task.Delay(50); continue; } catch { break; }   // 받기도 전에 끊은 연결 하나 때문에 서버가 멈추지 않게
            var from = From(c); bool ok; lock (_open) { _open.TryGetValue(from, out int n); if (ok = n < PerAddress && _all < InAll) { _open[from] = n + 1; _all++; } }
            if (!ok) { try { c.Client.Close(0); } catch { } c.Dispose(); continue; }
            _ = Task.Run(async () => { try { await Serve(c); } finally { lock (_open) { _all--; if (--_open[from] == 0) _open.Remove(from); } } });
        }
    }

    static IPAddress From(TcpClient c) { try { var a = (c.Client.RemoteEndPoint as IPEndPoint)?.Address; return a == null ? IPAddress.None : a.IsIPv4MappedToIPv6 ? a.MapToIPv4() : a; } catch (Exception e) when (e is SocketException or ObjectDisposedException) { return IPAddress.None; } }
    async Task Serve(TcpClient c)
    {
        using (c)
        {
            c.NoDelay = true;
            Stream ns; try { ns = c.GetStream(); } catch (InvalidOperationException) { return; }
            var res = new Res(ns); var remote = From(c);
            try
            {
                using var quiet = new CancellationTokenSource(20_000);   // 연결만 해 놓고 말이 없는 상대
                var req = await ReadHead(ns, quiet.Token);
                if (req == null) return; TrustedPeer peer = null;
                if (req.Path == Tunnel.Path && Locker != null && req.Method == "GET")
                {
                    req.Remote = remote; if (!Guard.OwnPage(req) || Locker(req) is not { } k) { await res.Json(new System.Text.Json.Nodes.JsonObject { ["ok"] = false }, 403); return; }
                    await res.Json(k.answer); ns = new LockedStream(ns, k.keys.ToServer, k.keys.ToClient); res = new Res(ns); peer = k.peer;
                    if ((req = await ReadHead(ns, quiet.Token)) == null) return;
                }
                req.Abort = () => { try { c.Client.Close(0); } catch { } };
                req.Gone = () => { try { return c.Client.Poll(0, SelectMode.SelectRead) && c.Client.Available == 0; } catch { return true; } };
                req.Remote = remote; req.Peer = peer;
                var body = new Limited(ns, Math.Max(0, req.Length)); req.Body = body;
                if (req.Method == "OPTIONS") await res.Text(403, "no"); else   // 다른 사이트의 웹 페이지가 미리 물어보는 것: 허락하지 않음
                await _handler(req, res);
                if (ns is LockedStream { Broken: true }) { req.Abort(); return; }   // 답을 지어내지 않고 끊음: 보내는 쪽이 끊긴 것으로 알고 이어 보냄
                if (!res.Sent) await res.Text(404, "not found");
                // 본문을 다 읽지 않고 답함(거절): 바로 끊으면 상대가 까닭을 못 읽고 '연결 끊김' 으로 앎 → 조금 더 읽어 버림
                if (body.Left > 0) { using var t = new CancellationTokenSource(3000); var sink = new byte[1 << 16]; for (long n = 0; n < 64 << 20;) { int k = await body.ReadAsync(sink, t.Token); if (k <= 0) break; n += k; } }
            }
            catch (Exception ex)
            {
                if (ns is LockedStream { Broken: true }) { try { c.Client.Close(0); } catch { } return; }
                Log?.Invoke("http: " + ex.Message);
                if (!res.Sent) try { await res.Text(500, ex.Message); } catch { }
            }
            finally { if (ns is LockedStream) try { await ns.FlushAsync(); } catch { } }
            try { await ns.FlushAsync(); c.Client.Shutdown(SocketShutdown.Send); } catch { }
        }
    }

    static async Task<Req> ReadHead(Stream s, CancellationToken ct)
    {
        var buf = new List<byte>(1024);
        var one = new byte[1];
        while (buf.Count < 32768)
        {
            int n = await s.ReadAsync(one, ct);
            if (n == 0) return null;
            buf.Add(one[0]);
            int k = buf.Count;
            if (k >= 4 && buf[k - 1] == '\n' && buf[k - 2] == '\r' && buf[k - 3] == '\n' && buf[k - 4] == '\r') break;
        }
        var lines = Encoding.UTF8.GetString(buf.ToArray()).Split("\r\n");
        var first = lines[0].Split(' ');
        if (first.Length < 2) return null;
        var r = new Req { Method = first[0].ToUpperInvariant() };
        string target = first[1];
        int q = target.IndexOf('?');
        r.Path = Uri.UnescapeDataString(q < 0 ? target : target[..q]);
        if (q >= 0)
        {
            r.RawQuery = target[(q + 1)..];
            foreach (var kv in r.RawQuery.Split('&', StringSplitOptions.RemoveEmptyEntries))
            {
                int e = kv.IndexOf('=');
                string k = Uri.UnescapeDataString((e < 0 ? kv : kv[..e]).Replace('+', ' '));
                string v = e < 0 ? "" : Uri.UnescapeDataString(kv[(e + 1)..].Replace('+', ' '));
                r.Query[k] = v;
            }
        }
        foreach (var l in lines.Skip(1))
        {
            int c = l.IndexOf(':');
            if (c > 0) r.Headers[l[..c].Trim()] = l[(c + 1)..].Trim();
        }
        if (r.Headers.TryGetValue("Content-Length", out var cl) && long.TryParse(cl, out var len)) r.Length = len;
        if (r.Headers.TryGetValue("Expect", out var ex) && ex.Equals("100-continue", StringComparison.OrdinalIgnoreCase))
            await s.WriteAsync("HTTP/1.1 100 Continue\r\n\r\n"u8.ToArray());
        return r;
    }

    public void Dispose() { _cts.Cancel(); try { _l?.Stop(); } catch { } }

    /// <summary>본문 길이만큼만 읽는 스트림</summary>
    sealed class Limited : Stream
    {
        readonly Stream _s; long _left; public long Left => _left;
        public Limited(Stream s, long len) { _s = s; _left = len; }
        public override int Read(byte[] b, int o, int c) => ReadAsync(b, o, c).GetAwaiter().GetResult();
        public override async ValueTask<int> ReadAsync(Memory<byte> m, CancellationToken ct = default)
        {
            if (_left <= 0) return 0;
            int n = await _s.ReadAsync(m[..(int)Math.Min(m.Length, _left)], ct);
            _left -= n; return n;
        }
        public override Task<int> ReadAsync(byte[] b, int o, int c, CancellationToken ct) => ReadAsync(b.AsMemory(o, c), ct).AsTask();
        public override bool CanRead => true; public override bool CanSeek => false; public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException(); public override long Position { get => 0; set { } }
        public override void Flush() { } public override long Seek(long o, SeekOrigin s) => throw new NotSupportedException();
        public override void SetLength(long v) { } public override void Write(byte[] b, int o, int c) => throw new NotSupportedException();
    }
}
