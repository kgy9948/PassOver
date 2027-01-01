using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;

namespace ShareNow;

// 잠긴 길 (1.12.0~): 짝지은 기기끼리 오가는 모든 것(파일 · 글 · 클립보드 · 폴더 짝)을 암호화.
//  GET /api/lock?who=<내 id>&e=<한 번 쓰는 공개 열쇠> → {e, m} 뒤로는 같은 연결이 AES-256-GCM 조각이 되고, 그 안에서 여느 HTTP 가 그대로 오감.
//  열쇠 = 한 번 쓰는 ECDH(P-256) + 짝 열쇠: 짝 열쇠가 나중에 새어도 지난 전송은 풀리지 않고, 짝 열쇠가 없으면 사이에 끼어들 수도 없음. Android 는 Tunnel.kt (같은 값)
public static class Tunnel
{
    public const string Path = "/api/lock";
    public static string B64(byte[] b) => Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    public static byte[] UnB64(string s, int len)
    {
        try { var b = Convert.FromBase64String((s ?? "").Replace('-', '+').Replace('_', '/').PadRight(((s ?? "").Length + 3) / 4 * 4, '=')); return b.Length == len ? b : null; } catch (FormatException) { return null; }
    }
    internal static byte[] Mac(byte[] key, params byte[][] parts) { using var h = IncrementalHash.CreateHMAC(HashAlgorithmName.SHA256, key); foreach (var p in parts) h.AppendData(p); return h.GetHashAndReset(); }
    internal static byte[] U(string s) => Encoding.UTF8.GetBytes(s);

    public static ECDiffieHellman NewKey() => ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
    /// <summary>공개 열쇠 65바이트 (04 · x · y)</summary>
    public static byte[] Public(ECDiffieHellman k) { var q = k.ExportParameters(false).Q; return new byte[] { 4 }.Concat(q.X).Concat(q.Y).ToArray(); }
    /// <summary>상대의 공개 열쇠와 나눈 비밀 (x 좌표). 곡선 위의 점이 아니면 예외</summary>
    public static byte[] Agree(ECDiffieHellman mine, byte[] theirs)
    {
        if (theirs is not { Length: 65 } || theirs[0] != 4) throw new CryptographicException("point");
        using var o = ECDiffieHellman.Create(new ECParameters { Curve = ECCurve.NamedCurves.nistP256, Q = new ECPoint { X = theirs[1..33], Y = theirs[33..] } });
        return mine.DeriveRawSecretAgreement(o.PublicKey);
    }

    public sealed record Keys(byte[] ToServer, byte[] ToClient, byte[] Seal);
    public static Keys Derive(string pairKey, byte[] shared, string client, string server, string ec, string es)
    {
        var prk = Mac(U(pairKey), shared, SHA256.HashData(U($"passover-lock-1|{client}|{server}|{ec}|{es}")));
        return new(Mac(prk, U("to server")), Mac(prk, U("to client")), Mac(prk, U("server")));
    }

    /// <summary>받는 쪽: 짝지은 기기의 청이면 답(JSON)과 그 뒤에 쓸 열쇠. 아니면 null</summary>
    public static (TrustedPeer peer, JsonObject answer, Keys keys)? Answer(Settings s, Req r)
    {
        var t = s.Trusted.FirstOrDefault(x => x.Id == r.Q("who")); var e = UnB64(r.Q("e"), 65); if (t == null || e == null) return null;
        try
        {
            using var k = NewKey(); string mine = B64(Public(k)); var ks = Derive(t.Key, Agree(k, e), t.Id, s.Id, r.Q("e"), mine);
            return (t, new JsonObject { ["ok"] = true, ["e"] = mine, ["m"] = B64(ks.Seal) }, ks);
        }
        catch (CryptographicException) { return null; }
    }

    /// <summary>그 주소의 기기가 짝 열쇠를 가지고 있지 않음 (짝을 끊었거나 다른 기기)</summary>
    public sealed class Refused : Exception { }

    /// <summary>보내는 쪽: 연결하고 잠금. 상대가 짝 열쇠로 만든 표(m)가 맞아야만 이어 감</summary>
    public static async Task<Stream> Connect(DnsEndPoint to, string myId, TrustedPeer t, CancellationToken ct)
    {
        var so = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        try
        {
            await so.ConnectAsync(to, ct); var ns = new NetworkStream(so, true);
            using var k = NewKey(); string e = B64(Public(k)); using var quiet = CancellationTokenSource.CreateLinkedTokenSource(ct); quiet.CancelAfter(15_000);
            try
            {
                await ns.WriteAsync(U($"GET {Path}?who={Uri.EscapeDataString(myId)}&e={e} HTTP/1.1\r\nHost: {(to.Host.Contains(':') ? "[" + to.Host + "]" : to.Host)}:{to.Port}\r\nConnection: close\r\n\r\n"), quiet.Token);
                var (code, body) = await ReadAnswer(ns, quiet.Token); if (code != 200) throw new Refused();
                JsonObject o; try { o = JsonNode.Parse(body) as JsonObject; } catch (System.Text.Json.JsonException) { throw new Refused(); }
                string es = (string)o?["e"]; var ks = UnB64(es, 65) is { } b ? Derive(t.Key, Agree(k, b), myId, t.Id, e, es) : null;
                if (ks == null || UnB64((string)o["m"], 32) is not { } m || !CryptographicOperations.FixedTimeEquals(m, ks.Seal)) throw new Refused();
                return new LockedStream(ns, ks.ToClient, ks.ToServer);
            }
            catch (CryptographicException) { throw new Refused(); }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested) { throw new TimeoutException(Net.T("상대 기기가 답하지 않습니다", "The other device does not answer")); }
        }
        catch { so.Dispose(); throw; }
    }
    static async Task<(int code, string body)> ReadAnswer(Stream s, CancellationToken ct)
    {
        var b = new List<byte>(512); var one = new byte[1];   // 잠긴 조각을 미리 읽어 버리지 않게 머리는 한 바이트씩
        while (b.Count < 8192) { if (await s.ReadAsync(one, ct) == 0) throw new IOException("closed"); b.Add(one[0]); int n = b.Count; if (n >= 4 && b[n - 1] == 10 && b[n - 2] == 13 && b[n - 3] == 10) break; }
        var head = Encoding.ASCII.GetString(b.ToArray()).Split("\r\n"); int code = head[0].Split(' ') is { Length: > 1 } p && int.TryParse(p[1], out int c) ? c : 0;
        int len = head.Select(l => l.Split(':', 2)).Where(x => x.Length == 2 && x[0].Trim().Equals("Content-Length", StringComparison.OrdinalIgnoreCase)).Select(x => int.TryParse(x[1], out int v) ? v : 0).FirstOrDefault();
        if (code != 200 || len is <= 0 or > 4096) return (code == 200 ? 0 : code, "");
        var d = new byte[len]; await s.ReadExactlyAsync(d, ct); return (code, Encoding.UTF8.GetString(d));
    }
}

/// <summary>AES-256-GCM 조각의 흐름: [길이 4바이트][암호문][확인표 16바이트]. 번호는 세어 가므로 조각을 빼거나 되풀이하거나 순서를 바꾸면 풀리지 않음</summary>
public sealed class LockedStream : Stream
{
    public const int Max = 1 << 17; const int Tag = 16;
    readonly Stream _s; readonly AesGcm _rx, _tx; ulong _nr, _nw;
    readonly byte[] _in = new byte[2 * (Max + Tag + 4)], _plain = new byte[Max], _out = new byte[Max + Tag + 4]; int _from, _to, _pAt, _pLen; readonly SemaphoreSlim _w = new(1, 1);
    public LockedStream(Stream s, byte[] rx, byte[] tx) { _s = s; _rx = new AesGcm(rx, Tag); _tx = new AesGcm(tx, Tag); }
    /// <summary>오는 길에 바뀌었거나 열쇠가 다름: 더 말하지 않고 끊어야 함</summary>
    public bool Broken { get; private set; }
    Exception Bad() { Broken = true; return new IOException("locked stream damaged"); }
    static void Nonce(Span<byte> n, ulong i) { n.Clear(); BinaryPrimitives.WriteUInt64BigEndian(n[4..], i); }

    public override async ValueTask<int> ReadAsync(Memory<byte> m, CancellationToken ct = default)
    {
        if (m.Length == 0) return 0;
        while (_pAt == _pLen)
        {
            if (Next(m, out int direct)) { if (direct > 0) return direct; break; }
            if (_from > 0) { Buffer.BlockCopy(_in, _from, _in, 0, _to - _from); _to -= _from; _from = 0; }
            int n = await _s.ReadAsync(_in.AsMemory(_to), ct);
            if (n == 0) return _to == 0 ? 0 : throw new IOException("locked stream cut");
            _to += n;
        }
        int k = Math.Min(m.Length, _pLen - _pAt); _plain.AsMemory(_pAt, k).CopyTo(m); _pAt += k; return k;
    }
    /// <summary>모인 것 가운데 조각 하나를 풂. 아직 모자라면 false</summary>
    bool Next(Memory<byte> m, out int direct)
    {
        direct = 0; if (_to - _from < 4) return false; uint len = BinaryPrimitives.ReadUInt32BigEndian(_in.AsSpan(_from)); if (len is 0 or > Max) throw Bad();
        if (_to - _from < 4 + len + Tag) return false; Span<byte> n = stackalloc byte[12]; Nonce(n, _nr++); bool fit = m.Length >= len; var into = fit ? m.Span[..(int)len] : _plain.AsSpan(0, (int)len);   // 넉넉하면 옮겨 담지 않고 바로
        try { _rx.Decrypt(n, _in.AsSpan(_from + 4, (int)len), _in.AsSpan(_from + 4 + (int)len, Tag), into, _in.AsSpan(_from, 4)); } catch (CryptographicException) { throw Bad(); }
        _from += 4 + (int)len + Tag; if (_from == _to) _from = _to = 0; if (fit) direct = (int)len; else { _pAt = 0; _pLen = (int)len; } return true;
    }
    public override async ValueTask WriteAsync(ReadOnlyMemory<byte> m, CancellationToken ct = default)
    {
        await _w.WaitAsync(ct);
        try { while (m.Length > 0) { int k = Math.Min(m.Length, Max); Seal(m.Span[..k], _out); await _s.WriteAsync(_out.AsMemory(0, k + Tag + 4), ct); m = m[k..]; } }
        finally { _w.Release(); }
    }
    void Seal(ReadOnlySpan<byte> p, byte[] o)
    {
        BinaryPrimitives.WriteUInt32BigEndian(o, (uint)p.Length); Span<byte> n = stackalloc byte[12]; Nonce(n, _nw++);
        _tx.Encrypt(n, p, o.AsSpan(4, p.Length), o.AsSpan(4 + p.Length, Tag), o.AsSpan(0, 4));
    }
    public override Task FlushAsync(CancellationToken ct) => _s.FlushAsync(ct); public override void Flush() => _s.Flush();
    public override Task<int> ReadAsync(byte[] b, int o, int c, CancellationToken ct) => ReadAsync(b.AsMemory(o, c), ct).AsTask(); public override Task WriteAsync(byte[] b, int o, int c, CancellationToken ct) => WriteAsync(b.AsMemory(o, c), ct).AsTask();
    public override int Read(byte[] b, int o, int c) => ReadAsync(b.AsMemory(o, c)).AsTask().GetAwaiter().GetResult(); public override void Write(byte[] b, int o, int c) => WriteAsync(b.AsMemory(o, c)).AsTask().GetAwaiter().GetResult();
    public override bool CanRead => true; public override bool CanWrite => true; public override bool CanSeek => false; public override long Length => throw new NotSupportedException(); public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
    public override long Seek(long o, SeekOrigin s) => throw new NotSupportedException(); public override void SetLength(long v) => throw new NotSupportedException();
    protected override void Dispose(bool d) { if (d) { _s.Dispose(); _rx.Dispose(); _tx.Dispose(); } base.Dispose(d); }
}

/// <summary>
/// PIN 으로 짝짓기 (1.12.0~): PIN 도 짝 열쇠도 망에 내보내지 않음. CPace (P-256, x 좌표만): PIN 에서 만든 점으로 ECDH 를 해, PIN 이 같을 때만 같은 열쇠가 나옴.
/// 오가는 것을 모두 엿본 사람은 아무것도 시험해 볼 수 없고, 사이에 끼어든 사람도 한 번에 PIN 하나만 찍어 볼 수 있음 (받는 쪽이 세어 다섯 번에서 멈춤)
/// </summary>
public static class Pake
{
    static readonly BigInteger P = BigInteger.Parse("00FFFFFFFF00000001000000000000000000000000FFFFFFFFFFFFFFFFFFFFFFFF", System.Globalization.NumberStyles.HexNumber), B = BigInteger.Parse("5AC635D8AA3A93E7B3EBBD55769886BC651D06B0CC53B0F63BCE3C3E27D2604B", System.Globalization.NumberStyles.HexNumber);
    static BigInteger Num(byte[] b) => new(b, true, true);
    static byte[] Bytes(BigInteger v) { var b = v.ToByteArray(true, true); var r = new byte[32]; b.CopyTo(r, 32 - b.Length); return r; }
    /// <summary>x 좌표에서 점을 찾음 (y 는 짝수 쪽). 곡선 위에 없으면 null</summary>
    static byte[] Lift(byte[] x32)
    {
        var x = Num(x32); if (x >= P) return null; var a = (BigInteger.ModPow(x, 3, P) + 3 * (P - x) + B) % P; var y = BigInteger.ModPow(a, (P + 1) / 4, P); if (y * y % P != a || y.IsZero) return null;
        if (!y.IsEven) y = P - y; return new byte[] { 4 }.Concat(Bytes(x)).Concat(Bytes(y)).ToArray();
    }
    /// <summary>PIN 에서 만든 점. 몇 번 만에 찾았는지가 걸린 시간으로 새지 않게 늘 같은 횟수를 셈</summary>
    public static byte[] Base(string pin, string sid, string client, string server)
    {
        byte[] got = null; for (int i = 0; i < 40; i++) { var p = Lift(SHA256.HashData(Tunnel.U($"passover-pake-1|{pin}|{sid}|{client}|{server}|{i}"))); got ??= p; }
        return got ?? throw new CryptographicException("pin point");
    }
    public static byte[] Share(ECDiffieHellman k, byte[] point) => Tunnel.Agree(k, point);
    public sealed record Result(string Key, string FromClient, string FromServer);
    /// <summary>나눈 것에서 짝 열쇠와 두 확인표. 상대가 준 것이 쓸 수 없는 값이면 null</summary>
    public static Result Finish(ECDiffieHellman mine, byte[] theirs, string sid, string client, string server, string yc, string ys)
    {
        if (theirs is not { Length: 32 } || yc == ys || Lift(theirs) is not { } pt) return null;
        var prk = Tunnel.Mac(Tunnel.U("passover-pake-1"), Tunnel.Agree(mine, pt), SHA256.HashData(Tunnel.U($"{sid}|{client}|{server}|{yc}|{ys}")));
        return new(Tunnel.B64(Tunnel.Mac(prk, Tunnel.U("key")))[..32], Tunnel.B64(Tunnel.Mac(prk, Tunnel.U("client"))), Tunnel.B64(Tunnel.Mac(prk, Tunnel.U("server"))));
    }
}
