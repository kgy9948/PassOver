using System.Buffers.Binary;
using System.Security.Cryptography;

namespace ShareNow;

/// <summary>
/// 달라진 곳만 보내기 (실험실): 받는 쪽의 옛 파일을 조각으로 나눈 확인값과 견줘, 같은 조각은 번호만 · 다른 곳은 내용을 보냄 (rsync 와 같은 생각).
/// 조각이 밀려 있어도(가운데에 끼워 넣음) 한 바이트씩 굴러가는 확인값으로 찾음. 끝에 전체 SHA-256 으로 확인
/// </summary>
public static class Delta
{
    public const long MinSize = 4 << 20, MaxSize = 4L << 30;
    const int Strong = 16;
    static int BlockFor(long size) => size < 64 << 20 ? 8 << 10 : size < 1L << 30 ? 32 << 10 : 128 << 10;

    /// <summary>옛 파일의 조각 확인값: [조각 크기 4][약한 값 4 · 강한 값 16]…  (꽉 찬 조각만)</summary>
    public static byte[] Sign(string old)
    {
        using var fs = new FileStream(old, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 20);
        if (fs.Length > MaxSize) throw new InvalidDataException("too big");
        int bs = BlockFor(fs.Length); long n = fs.Length / bs; var o = new byte[4 + n * (4 + Strong)]; var b = new byte[bs]; Span<byte> h = stackalloc byte[32];
        BinaryPrimitives.WriteInt32LittleEndian(o, bs);
        for (long i = 0; i < n; i++)
        {
            fs.ReadExactly(b); int at = (int)(4 + i * (4 + Strong));
            var (x, y) = Weak(b, 0, bs); BinaryPrimitives.WriteUInt32LittleEndian(o.AsSpan(at), x & 0xffff | y << 16);
            SHA256.HashData(b, h); h[..Strong].CopyTo(o.AsSpan(at + 4));
        }
        return o;
    }
    static (uint, uint) Weak(byte[] b, int off, int n) { uint x = 0, y = 0; for (int i = 0; i < n; i++) { x += b[off + i]; y += x; } return (x & 0xffff, y & 0xffff); }

    /// <summary>새 파일과 확인값으로 '달라진 곳' 파일을 만듦. 줄어드는 게 별로 없으면(70% 넘으면) null. 기록: 'C' 번호 4 개수 4 · 'D' 길이 4 내용</summary>
    public static (long size, string hash)? Make(string file, byte[] sig, string outFile, CancellationToken ct)
    {
        if (sig.Length < 4) return null;
        int bs = BinaryPrimitives.ReadInt32LittleEndian(sig), n = (sig.Length - 4) / (4 + Strong);
        if (bs < 1024 || bs > 1 << 20 || n == 0) return null;
        var map = new Dictionary<uint, List<int>>(n);
        for (int i = 0; i < n; i++) { uint k = BinaryPrimitives.ReadUInt32LittleEndian(sig.AsSpan(4 + i * (4 + Strong))); if (!map.TryGetValue(k, out var l)) map[k] = l = new(1); if (l.Count < 8) l.Add(i); }
        using var src = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1 << 20); long total = src.Length, limit = total * 7 / 10;
        using var dst = new FileStream(outFile, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 20);
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        const int Lit = 1 << 20; var buf = new byte[Lit + bs + (1 << 20)]; int start = 0, pos = 0, end = 0; bool eof = false;   // start: 아직 안 쓴 내용의 처음, pos: 지금 보는 조각의 처음
        int runFrom = -1, runLen = 0; var h = new byte[32];
        void Run() { if (runLen == 0) return; Span<byte> t = stackalloc byte[9]; t[0] = (byte)'C'; BinaryPrimitives.WriteInt32LittleEndian(t[1..], runFrom); BinaryPrimitives.WriteInt32LittleEndian(t[5..], runLen); dst.Write(t); runLen = 0; }
        void Data(int to) { if (to <= start) return; Run(); Span<byte> t = stackalloc byte[5]; t[0] = (byte)'D'; BinaryPrimitives.WriteInt32LittleEndian(t[1..], to - start); dst.Write(t); dst.Write(buf, start, to - start); start = to; }
        bool Fill()
        {
            if (eof) return false;
            if (start > 0) { Buffer.BlockCopy(buf, start, buf, 0, end - start); pos -= start; end -= start; start = 0; }
            int c = src.Read(buf, end, buf.Length - end); if (c <= 0) { eof = true; return false; }
            sha.AppendData(buf, end, c); end += c; return true;
        }
        uint x = 0, y = 0; bool have = false;
        while (true)
        {
            if (pos - start >= Lit) { Data(pos); if (dst.Length > limit) return null; ct.ThrowIfCancellationRequested(); }
            if (end - pos < bs + 1 && Fill()) continue;
            if (end - pos < bs) break;
            if (!have) { (x, y) = Weak(buf, pos, bs); have = true; }
            if (map.TryGetValue(x & 0xffff | y << 16, out var c2))
            {
                SHA256.HashData(buf.AsSpan(pos, bs), h); int hit = -1;
                foreach (int i in c2) if (h.AsSpan(0, Strong).SequenceEqual(sig.AsSpan(4 + i * (4 + Strong) + 4, Strong))) { hit = i; if (runLen > 0 && i == runFrom + runLen) break; }
                if (hit >= 0)
                {
                    Data(pos);
                    if (runLen > 0 && hit == runFrom + runLen) runLen++; else { Run(); runFrom = hit; runLen = 1; }
                    pos += bs; start = pos; have = false; ct.ThrowIfCancellationRequested(); continue;
                }
            }
            if (end - pos == bs) break;   // 파일 끝: 더 굴릴 바이트가 없음
            byte a = buf[pos], b = buf[pos + bs]; x = x - a + b & 0xffff; y = y - (uint)bs * a + x & 0xffff; pos++;
        }
        Data(end); Run(); dst.Flush();
        return dst.Length > limit ? null : (dst.Length, Convert.ToHexStringLower(sha.GetHashAndReset()));
    }

    /// <summary>옛 파일 + 달라진 곳 → outFile. 만든 파일의 SHA-256 을 돌려줌</summary>
    public static async Task<string> Apply(string old, Stream delta, string outFile, long size, Action<long> progress = null)
    {
        using var o = new FileStream(old, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16, true);
        await using var dst = new FileStream(outFile, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16, true);
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        int bs = BlockFor(o.Length); long n = o.Length / bs, done = 0; var head = new byte[8]; var buf = new byte[1 << 17]; var sw = System.Diagnostics.Stopwatch.StartNew();
        async Task Copy(Stream s, long len)
        {
            if (len < 0 || done + len > size) throw new InvalidDataException("size");
            while (len > 0) { int c = await s.ReadAsync(buf.AsMemory(0, (int)Math.Min(buf.Length, len))); if (c <= 0) throw new EndOfStreamException(); sha.AppendData(buf, 0, c); await dst.WriteAsync(buf.AsMemory(0, c)); len -= c; done += c; if (sw.ElapsedMilliseconds > 250) { sw.Restart(); progress?.Invoke(done); } }
        }
        while (true)
        {
            if (await delta.ReadAsync(head.AsMemory(0, 1)) <= 0) break;
            if (head[0] == 'C')
            {
                await delta.ReadExactlyAsync(head.AsMemory(0, 8)); int from = BinaryPrimitives.ReadInt32LittleEndian(head), cnt = BinaryPrimitives.ReadInt32LittleEndian(head.AsSpan(4));
                if (from < 0 || cnt < 1 || (long)from + cnt > n) throw new InvalidDataException("block");
                o.Position = (long)from * bs; await Copy(o, (long)cnt * bs);
            }
            else if (head[0] == 'D') { await delta.ReadExactlyAsync(head.AsMemory(0, 4)); await Copy(delta, BinaryPrimitives.ReadInt32LittleEndian(head)); }
            else throw new InvalidDataException("mark");
        }
        if (done != size) throw new InvalidDataException("size");
        return Convert.ToHexStringLower(sha.GetHashAndReset());
    }
}
