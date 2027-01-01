using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using ShareNow;

string Root = Path.Combine(Path.GetTempPath(), "passover-tests-" + Guid.NewGuid().ToString("N")[..8]);
Environment.SetEnvironmentVariable("SHARENOW_HOME", Path.Combine(Root, "home")); Environment.SetEnvironmentVariable("SHARENOW_LOCAL", "1");
Directory.CreateDirectory(Root); Console.OutputEncoding = Encoding.UTF8; Net.En = true;
int ok = 0, bad = 0; int nextPort = 48500 + Random.Shared.Next(200) * 4;
void Is(bool c, string what) { if (Environment.GetEnvironmentVariable("TESTS_SAY") == "1") Console.Error.WriteLine((c ? "ok " : "NO ") + what); if (c) ok++; else { bad++; Console.WriteLine("FAIL " + what); } }
void Eq<T>(T got, T want, string what) => Is(Equals(got, want), $"{what}: got {got}, want {want}");
async Task Fails(Func<Task> f, string what) { try { await f(); Is(false, what + " should fail"); } catch (Exception e) when (e is not NullReferenceException) { ok++; } }
string D(params string[] p) { string d = Path.Combine(new[] { Root }.Concat(p).ToArray()); Directory.CreateDirectory(d); return d; }
string F(string path, byte[] b) { Directory.CreateDirectory(Path.GetDirectoryName(path)); File.WriteAllBytes(path, b); return path; }
byte[] Rnd(int n) { var b = new byte[n]; Random.Shared.NextBytes(b); return b; }
string H(string f) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(f)));

(Node n, string url) Make(string name)
{
    var s = new Settings { Id = name + "-id-0001", Name = name, Port = nextPort, SaveDir = D(name, "save") }; nextPort += 4;
    var n = new Node(s, D(name, "data")); n.Start(); return (n, $"http://127.0.0.1:{n.Port}");
}
void Pair(Node a, Node b) { string k = Node.NewToken(24); a.S.Trusted.Add(new(b.S.Id, b.S.Name, k, "127.0.0.1:" + b.Port)); b.S.Trusted.Add(new(a.S.Id, a.S.Name, k, "127.0.0.1:" + a.Port)); }
Task Give(Node a, string url, string id, SendInfo i, string[] files, string[] names = null, CancellationToken ct = default, bool resume = false, Action<string> st = null) => Client.Deliver(a.S, url, id, files, names, i, null, st, ct, resume);

try
{
    // ───── 이름 · 경로 ─────
    foreach (var (a, b) in new[] { ("a.jpg", "a.jpg"), ("..\\..\\x.txt", "x.txt"), ("C:\\Windows\\a.dll", "a.dll"), ("CON", "_CON"), ("nul.txt", "_nul.txt"), ("Com1.tar.gz", "_Com1.tar.gz"), ("com10.txt", "com10.txt"), ("a. .", "a"), ("..", "file"), ("", "file"), ("console.log", "console.log") }) Eq(Net.SafeName(a), b, "SafeName " + a);
    char s = Path.DirectorySeparatorChar;
    Eq(Net.SafeRelDir("../../a/./b/c.txt"), $"a{s}b", "SafeRelDir"); Eq(Net.SafeRelDir("aux/x.txt"), "_aux", "SafeRelDir reserved"); Is(!Net.SafeRelDir("C:/x/y.txt").Contains(':'), "SafeRelDir drive");
    foreach (var x in new[] { "a/b.txt", "사진/여름 1.jpg", ".config/x", "a.b.c" }) Is(SafePath.Ok(x), "path ok " + x);
    foreach (var x in new[] { "", "/a", "a//b", "../a", "a/../b", "a/..", "C:/a", "C:a", "a\\b", "\\\\srv\\x", "a/con", "NUL", "nul.txt", "a/COM1.log", "a.", "a ", " a", "a/b.txt:stream", "a\nb", "a?b", "a/" + SafePath.Bin + "/x", ".PassOver-Bin/x", new string('a', 300) }) Is(!SafePath.Ok(x), "path refused " + x);
    string pr = D("paths"); Eq(SafePath.In(pr, "a/b"), Path.Combine(pr, "a", "b"), "SafePath.In");

    // ───── 받을 자리 규칙 ─────
    var t0 = new DateTime(2026, 3, 9, 14, 5, 7);
    Eq(SaveRule.Fill("{년}/{월}/{날짜} {이름}", "IMG_1.jpg", "Phone", t0), ($"2026{s}03", "2026-03-09 IMG_1.jpg"), "pattern ko");
    Eq(SaveRule.Fill("{from}_{name}", "a.tar.gz", "My/Pc", t0), ("", "Pc_a.tar.gz"), "pattern from");
    Eq(SaveRule.Fill("../../{name}", "a.txt", "x", t0), ("", "a.txt"), "pattern can't climb");
    Eq(SaveRule.Fill("{name}", "{date}.txt", "x", t0), ("", "{date}.txt"), "file name with braces is not a pattern");
    Eq(SaveRule.Fill("in/", "a.txt", "x", t0), ("in", "a.txt"), "pattern folder only"); Eq(SaveRule.Fill("", "a.txt", "x", t0), ("", "a.txt"), "empty pattern");
    Is(new SaveRule { Kind = "image" }.Matches(null, "x.HEIC", false) && !new SaveRule { Kind = "image" }.Matches(null, "x.txt", false) && !new SaveRule { Kind = "image" }.Matches(null, "x.jpg", true) && new SaveRule().Matches(null, "x.jpg", true), "rule kinds and folders");
    Is(new SaveRule { From = "p", Has = "청구" }.Matches("p", "3월 청구서.pdf", false) && !new SaveRule { From = "p" }.Matches(null, "a", false) && !new SaveRule { On = false }.Matches("p", "a", false), "rule from, text, off");
    var rj = SaveRule.FromJson(new SaveRule { Kind = "doc", From = "x", Dir = "/d", Pattern = "p", On = false }.ToJson()); Is(rj.Kind == "doc" && rj.From == "x" && rj.Dir == "/d" && rj.Pattern == "p" && !rj.On, "rule json");

    var (A, ua) = Make("Alpha"); var (B, ub) = Make("Bravo"); Pair(A, B); string src = D("src");

    // ───── 열쇠 확인 ─────
    var (inf, proven) = await Client.Check(A.S, ub, B.S.Id, TimeSpan.FromSeconds(5)); Is(proven && Client.CanDo(inf, "recall") && (string)inf["app"] == "ShareNow", "proof");
    Eq(Proof.Make("test-key", "nonce-0123456789", "abc"), "e4a7cc9683fc9bec4bbf696cc0e44ed12281196d1c537fa196b4caf078d7b683", "same answer as the phone");
    var liar = new Settings { Id = "liar-id-0001" }; liar.Trusted.Add(new(B.S.Id, "Bravo", "wrong-key", null)); Is(!(await Client.Check(liar, ub, B.S.Id, TimeSpan.FromSeconds(5))).proven, "wrong key is not proven");

    // ───── 웹 페이지 · 다른 프로그램이 말을 걸 때 ─────
    async Task<(int code, string body, HttpResponseMessage res)> Ask(HttpMethod m, string q, string json = null, params string[] head)
    { using var h = new HttpClient(); var r = new HttpRequestMessage(m, ub + q); if (json != null) r.Content = new StringContent(json, Encoding.UTF8, "application/json"); for (int k = 0; k < head.Length; k += 2) r.Headers.TryAddWithoutValidation(head[k], head[k + 1]); var x = await h.SendAsync(r); return ((int)x.StatusCode, await x.Content.ReadAsStringAsync(), x); }
    string hello = "{\"from\":{\"id\":\"w\",\"name\":\"w\"},\"text\":\"hi\"}", lk = Guard.LocalKey(D("Bravo", "data")); int texts = 0; B.TextReceived += _ => texts++;
    foreach (var o in new[] { "https://evil.example", "null", "http://127.0.0.1:1" }) { Eq((await Ask(HttpMethod.Post, "/api/text", hello, "Origin", o)).code, 403, "text from a page of " + o); Eq((await Ask(HttpMethod.Get, "/api/info", null, "Origin", o)).code, 403, "info for a page of " + o); }
    Eq((await Ask(HttpMethod.Get, "/api/local/pin", null, "Sec-Fetch-Site", "cross-site", Guard.LocalHeader, lk)).code, 403, "hidden request of a page"); Eq(texts, 0, "nothing arrived");
    Eq((await Ask(HttpMethod.Post, "/api/text", hello, "Origin", ub)).code, 200, "own page"); Eq((await Ask(HttpMethod.Get, "/", null, "Sec-Fetch-Site", "cross-site")).code, 200, "a link to the page"); Is(!(await Ask(HttpMethod.Get, "/api/info")).res.Headers.Contains("Access-Control-Allow-Origin"), "no answer readable by other pages");
    foreach (var path in new[] { "/", "/api/info", "/s/x", "/s/x/info", "/api/local/pin", "/api/local/peers", "/api/local/reload", "/api/blocks", "/api/pf/get" })
    { string home = "127.0.0.1:" + B.Port; foreach (var o in new[] { "Origin=https://evil.example", $"Host=evil.example:{B.Port}|Origin=http://evil.example:{B.Port}", $"Host=evil.example:{B.Port}|User-Agent=Mozilla/5.0", "Origin=https://evil.example|Upgrade=websocket|Sec-WebSocket-Version=13|Sec-WebSocket-Key=dGhlIHNhbXBsZSBub25jZQ==", $"Origin=http://user@{home}" })
        Eq((await Ask(HttpMethod.Get, path, null, o.Split('|').SelectMany(x => x.Split('=', 2)).ToArray())).code, 403, "GET " + path + " " + o); }
    foreach (var path in new[] { "/api/ask", "/api/text", "/api/pair", "/api/recall", "/api/drop", "/api/pf/list", "/api/upload", "/api/patch", "/api/local/pin" })
    {
        foreach (var m in new[] { HttpMethod.Post, HttpMethod.Put, HttpMethod.Options, HttpMethod.Delete }) { var x = await Ask(m, path, "{}", "Origin", "https://evil.example", "Access-Control-Request-Method", "PUT", "Access-Control-Request-Private-Network", "true"); Is(x.code == 403 && !x.res.Headers.Any(z => z.Key.StartsWith("Access-Control")), $"{m} {path} from another site: {x.code}"); }
        if (path.Contains("upload") || path.Contains("patch")) continue;
        using var h = new HttpClient(); foreach (var ct in new[] { "text/plain", "application/x-www-form-urlencoded", "multipart/form-data; boundary=x" }) { var r = new HttpRequestMessage(HttpMethod.Post, ub + path) { Content = new StringContent(hello) }; r.Content.Headers.Remove("Content-Type"); r.Content.Headers.TryAddWithoutValidation("Content-Type", ct); Eq((int)(await h.SendAsync(r)).StatusCode, 415, path + " as " + ct); }
    }
    foreach (var x in new[] { "127.0.0.1:47290", "[fe80::1]:47290", "localhost", "my-pc:47290", "pc.local", "my-pc.tail1.ts.net:47290", "192.168.0.5" }) Is(Guard.HomeName(x), "home name " + x); foreach (var x in new[] { "evil.example", "evil.example:47290", "127.0.0.1.evil.example", "a@evil.example", "", null, "xn--local.com" }) Is(!Guard.HomeName(x), "not a home name " + x);
    Eq(texts, 1, "nothing more arrived");
    Eq((await Ask(HttpMethod.Get, "/api/local/pin")).code, 403, "PIN without the key of this user"); Is((await Ask(HttpMethod.Get, "/api/local/pin", null, Guard.LocalHeader, lk)).body.Contains(B.CurrentPin()), "own command line gets the PIN");

    // ───── 아이디만 베낀 기기 · 열쇠를 보내지 않기 ─────
    {
        var (P, up) = Make("Papa"); var (Q, uq) = Make("Quebec"); Pair(P, Q); TextMsg txt = null; Q.TextReceived += x => txt = x;
        // mode: 0 새 버전이라고 함 · 1 옛 버전인 척 · 2 진짜에게 물어 답을 옮김(증명은 되지만 표만 얻음)
        async Task<(bool threw, List<string> heads, int posts)> Try(int mode, Settings me)
        {
            var l = new HttpListener(); var free = new TcpListener(IPAddress.Loopback, 0); free.Start(); int port = ((IPEndPoint)free.LocalEndpoint).Port; free.Stop(); l.Prefixes.Add($"http://127.0.0.1:{port}/"); l.Start(); var heads = new List<string>(); int posts = 0;
            _ = Task.Run(async () => { using var h = new HttpClient(); while (true) { HttpListenerContext c; try { c = await l.GetContextAsync(); } catch { return; }
                foreach (string k in c.Request.Headers) if (k.StartsWith("X-")) heads.Add(k + "=" + c.Request.Headers[k]); if (c.Request.HttpMethod == "POST") posts++;
                var b = Encoding.UTF8.GetBytes(mode == 2 && c.Request.HttpMethod == "GET" ? await h.GetStringAsync(uq + c.Request.RawUrl) : new JsonObject { ["app"] = "ShareNow", ["id"] = Q.S.Id, ["name"] = "Quebec", ["ver"] = mode == 0 ? "1.11.2" : "1.10.0", ["can"] = mode == 0 ? new JsonArray("proof") : null, ["ok"] = true }.ToJsonString()); c.Response.OutputStream.Write(b); c.Response.Close(); } });
            bool threw = false; try { await Client.SendText(me, $"http://127.0.0.1:{port}", Q.S.Id, "secret", true); } catch (Client.NotThem) { threw = true; } l.Close(); return (threw, heads, posts);
        }
        var r0 = await Try(0, P.S); Is(r0.threw && r0.heads.Count == 0 && r0.posts == 0, "copied id: nothing is sent"); string pk = P.S.Trusted[0].Key;
        await Client.SendText(P.S, uq, Q.S.Id, "hello"); Is(txt is { Trusted: true, Text: "hello" } && P.S.Trusted[0].Proves, "the real one gets it, and is remembered as able to prove itself");
        var r1 = await Try(1, P.S); Is(r1.threw && r1.heads.Count == 0 && r1.posts == 0, "copied id posing as an old version"); var r2 = await Try(2, P.S); Is(r2.threw && r2.posts == 0 && !r2.heads.Any(x => x.Contains(pk)), "a go-between that only passes on the proof gets nothing");
        using var h2 = new HttpClient(); async Task<int> With(string head, string val) { var r = new HttpRequestMessage(HttpMethod.Post, uq + "/api/text") { Content = new StringContent(new JsonObject { ["from"] = new JsonObject { ["id"] = P.S.Id }, ["text"] = "x" }.ToJsonString(), Encoding.UTF8, "application/json") }; r.Headers.Add(head, val); return (int)(await h2.SendAsync(r)).StatusCode; }
        string chal = Guard.Chal(IPAddress.Loopback); Eq(await With(Guard.AuthHeader, Guard.Ticket(pk, P.S.Id, chal)), 200, "ticket"); Is(txt.Trusted, "ticket is trusted"); Eq(await With(Guard.AuthHeader, Guard.Ticket("wrong", P.S.Id, chal)), 401, "ticket with another key"); Eq(await With(Guard.AuthHeader, Guard.Ticket(pk, P.S.Id, Guard.Chal(IPAddress.Parse("10.0.0.9")))), 401, "ticket for another address"); Eq(await With(Guard.AuthHeader, Guard.Ticket(pk, P.S.Id, "1-" + chal.Split('-')[1])), 401, "made up time");
        Eq(await With("X-ShareNow-Key", pk), 200, "older versions still send the key"); Is(txt.Trusted, "and are trusted"); Eq(await With("X-ShareNow-Key", "no"), 200, "wrong key"); Is(!txt.Trusted, "is a stranger");
        Q.S.Trust(l => l.Where(x => x.Id != P.S.Id)); await Fails(() => Client.SendText(P.S, uq, Q.S.Id, "x"), "unpaired over there"); Is(Settings.PairedFromHere(P.S.Trusted[0]) && !Settings.PairedFromHere(new("a", "b", "c", "8.8.8.8:1")) && !Settings.PairedFromHere(new("a", "b", "c", null)), "paired from this device itself is seen");
        P.Dispose(); Q.Dispose();
    }

    // ───── 잠긴 길 · PIN 짝짓기 (1.12.0) ─────
    {
        // Android(TunnelTest.kt) 와 같은 값이 나와야 함
        static ECDiffieHellman Fixed(byte d) { var k = new byte[32]; k[31] = d; k[0] = 7; return ECDiffieHellman.Create(new ECParameters { Curve = ECCurve.NamedCurves.nistP256, D = k }); }
        using var k1 = Fixed(1); using var k2 = Fixed(2); string e1 = Tunnel.B64(Tunnel.Public(k1)), e2 = Tunnel.B64(Tunnel.Public(k2)); var sh1 = Tunnel.Agree(k1, Tunnel.Public(k2)); Is(sh1.SequenceEqual(Tunnel.Agree(k2, Tunnel.Public(k1))), "both sides agree");
        var ks = Tunnel.Derive("pair-key", sh1, "phone", "pc", e1, e2); string vec = Tunnel.B64(ks.ToServer) + " " + Tunnel.B64(ks.Seal); var g = Pake.Base("123456", "sid-1", "phone", "pc"); var y1 = Pake.Share(k1, g); var y2 = Pake.Share(k2, g); var pf1 = Pake.Finish(k1, y2, "sid-1", "phone", "pc", Tunnel.B64(y1), Tunnel.B64(y2)); var pf2 = Pake.Finish(k2, y1, "sid-1", "phone", "pc", Tunnel.B64(y1), Tunnel.B64(y2));
        string pv = Tunnel.B64(g) + " " + Tunnel.B64(y1) + " " + pf1.Key; if (Environment.GetEnvironmentVariable("VECTORS") == "1") Console.WriteLine($"{e1}\n{vec}\n{pv}");
        Is(pf1 == pf2 && pf1.Key.Length == 32, "same PIN, same key"); var g9 = Pake.Base("123457", "sid-1", "phone", "pc"); var w1 = Pake.Share(k1, g9); Is(Pake.Finish(k1, y2, "sid-1", "phone", "pc", Tunnel.B64(w1), Tunnel.B64(y2)).Key != Pake.Finish(k2, w1, "sid-1", "phone", "pc", Tunnel.B64(w1), Tunnel.B64(y2)).Key, "another PIN, another key");
        Is(Pake.Finish(k1, new byte[31], "s", "a", "b", "x", "y") == null && Pake.Finish(k1, Enumerable.Repeat((byte)255, 32).ToArray(), "s", "a", "b", "x", "y") == null && Pake.Finish(k1, y1, "s", "a", "b", "x", "x") == null, "values that are no point are refused");

        // 사이에서 엿보고, 시키면 한 바이트를 바꾸는 사람
        var (M, um) = Make("Mike"); var (N, un) = Make("Nova"); var tapped = new MemoryStream(); int hurt = -1; var tl = new TcpListener(IPAddress.Loopback, 0); tl.Start(); int tp = ((IPEndPoint)tl.LocalEndpoint).Port; string ut = $"http://127.0.0.1:{tp}";
        _ = Task.Run(async () => { while (true) { TcpClient c; try { c = await tl.AcceptTcpClientAsync(); } catch { return; } var u = new TcpClient("127.0.0.1", N.Port); int seen = 0;
            async Task Pump(Stream a, Stream b, bool up, Socket bs) { var buf = new byte[65536]; try { for (int n; (n = await a.ReadAsync(buf)) > 0;) { lock (tapped) tapped.Write(buf, 0, n); if (up && hurt >= 0 && seen <= hurt && hurt < seen + n) buf[hurt - seen] ^= 1; if (up) seen += n; await b.WriteAsync(buf.AsMemory(0, n)); } bs.Shutdown(SocketShutdown.Send); } catch { c.Close(); u.Close(); } }
            _ = Pump(c.GetStream(), u.GetStream(), true, u.Client); _ = Pump(u.GetStream(), c.GetStream(), false, c.Client); } });
        string Tapped() { lock (tapped) return Encoding.UTF8.GetString(tapped.ToArray()); }
        await Fails(() => Client.Pair(M.S, ut, "000000"), "pairing while no PIN is shown"); string pin = N.CurrentPin(true); string bad1 = pin == "111111" ? "222222" : "111111"; await Fails(() => Client.Pair(M.S, ut, bad1), "wrong PIN"); Is(M.S.Trusted.Count == 0 && N.S.Trusted.Count == 0, "nobody paired");
        lock (tapped) tapped.SetLength(0); var gotp = await Client.Pair(M.S, ut, pin); var back = N.S.Trusted.Single(); Is(gotp.Key == back.Key && gotp.Fresh && back.Fresh && gotp.Locks && back.Id == M.S.Id && back.Name == "Mike", "paired by PIN");
        Is(!Tapped().Contains(pin) && !Tapped().Contains(gotp.Key), "neither the PIN nor the key was on the line"); await Fails(() => Client.Pair(M.S, ut, pin), "a PIN works once");
        pin = N.CurrentPin(true); for (int i = 0; i < 4; i++) await Fails(() => Client.Pair(M.S, ut, pin == "111111" ? "222222" : "111111"), "wrong PIN " + i); await Fails(() => Client.Pair(M.S, ut, pin), "right PIN after five wrong ones"); Eq(N.S.Trusted.Count, 1, "still one");

        TextMsg heard = null; N.TextReceived += x => heard = x; lock (tapped) tapped.SetLength(0); await Client.SendText(M.S, ut, N.S.Id, "very-secret-words", true); Is(heard is { Trusted: true, Text: "very-secret-words" } && !Tapped().Contains("very-secret") && !Tapped().Contains("\"Mike\""), "text can't be read on the way");
        string plain = F(Path.Combine(D("lk"), "letter-name.txt"), Encoding.UTF8.GetBytes(string.Concat(Enumerable.Repeat("a line of the letter. ", 9000)))); string bigm = F(Path.Combine(D("lk"), "m.bin"), Rnd(5 << 20)); lock (tapped) tapped.SetLength(0);
        await Give(M, ut, N.S.Id, new() { Title = "bundle-title" }, new[] { plain, bigm }); Is(H(Path.Combine(N.S.SaveDir, "m.bin")) == H(bigm) && File.Exists(Path.Combine(N.S.SaveDir, "letter-name.txt")), "files arrive over the locked way"); Is(!Tapped().Contains("letter") && !Tapped().Contains("bundle-title") && !Tapped().Contains("/api/upload"), "neither names nor contents can be read on the way");
        File.Delete(Path.Combine(N.S.SaveDir, "m.bin")); hurt = 3_000_000; var hi = new SendInfo(); var said = new List<string>(); var t1 = Give(M, ut, N.S.Id, hi, new[] { bigm }, st: x => { lock (said) said.Add(x); hurt = -1; }); await t1; Is(H(Path.Combine(N.S.SaveDir, "m.bin")) == H(bigm) && said.Count > 0, "a byte changed on the way: noticed, sent again"); hurt = -1;
        // 잠금을 벗기려는 사람: 잠글 줄 모르는 척
        Is(M.S.Trusted[0].Locks, "remembered as locking"); string fk = M.S.Trusted[0].Key; var fl = new HttpListener(); var fp = new TcpListener(IPAddress.Loopback, 0); fp.Start(); int fport = ((IPEndPoint)fp.LocalEndpoint).Port; fp.Stop(); fl.Prefixes.Add($"http://127.0.0.1:{fport}/"); fl.Start(); int fposts = 0;
        _ = Task.Run(async () => { while (true) { HttpListenerContext c; try { c = await fl.GetContextAsync(); } catch { return; } if (c.Request.HttpMethod == "POST") fposts++; var b = Encoding.UTF8.GetBytes(new JsonObject { ["app"] = "ShareNow", ["id"] = N.S.Id, ["can"] = new JsonArray("proof"), ["proof"] = Proof.Make(fk, c.Request.QueryString["n"] ?? "", N.S.Id), ["chal"] = "1-00000000000000000000", ["ok"] = true }.ToJsonString()); c.Response.OutputStream.Write(b); c.Response.Close(); } });
        try { await Client.SendText(M.S, $"http://127.0.0.1:{fport}", N.S.Id, "x"); Is(false, "unlocked"); } catch (Client.NotLocked) { Is(fposts == 0, "the lock can't be taken off"); } fl.Close();
        // 짝 열쇠를 모르는 사람이 문을 두드림
        using (var s1 = new TcpClient("127.0.0.1", N.Port)) { var ns = s1.GetStream(); using var ek = Tunnel.NewKey(); ns.Write(Encoding.ASCII.GetBytes($"GET /api/lock?who={M.S.Id}&e={Tunnel.B64(Tunnel.Public(ek))} HTTP/1.1\r\n\r\n")); ns.ReadTimeout = 4000; var b = new byte[4096]; int n = ns.Read(b); ns.Write(new byte[] { 0, 0, 0, 30 }.Concat(Rnd(46)).ToArray()); int more = 0; try { while (ns.Read(b) > 0) more++; } catch (IOException) { } Is(n > 0 && more <= 1, "garbage after the handshake is dropped"); }
        using (var h = new HttpClient()) { Eq((int)(await h.GetAsync(un + "/api/lock?who=nobody&e=" + e1)).StatusCode, 403, "strangers can't lock"); Eq((int)(await h.GetAsync(un + "/api/lock?who=" + M.S.Id + "&e=" + Tunnel.B64(new byte[65]))).StatusCode, 403, "a point off the curve"); }

        // ── 짝지은 기기에만 보이기 ──
        using (var h = new HttpClient())
        {
            N.S.Hidden = true; N.CurrentPin(true); Is((int)(await h.GetAsync(un + "/api/info")).StatusCode == 200, "visible while the PIN is shown"); var fi = typeof(Node).GetField("_pinUntil", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance); fi.SetValue(N, DateTime.Now.AddMinutes(-1));
            var hid = await h.GetAsync(un + "/api/info"); string hb = await hid.Content.ReadAsStringAsync(); Is((int)hid.StatusCode == 403 && !hb.Contains("Nova") && !hb.Contains(N.S.Id), "hidden: no name, no id"); Eq((int)(await h.GetAsync(un + "/")).StatusCode, 403, "hidden: no page");
            foreach (var path in new[] { "/api/text", "/api/ask" }) Eq((int)(await h.PostAsync(un + path, new StringContent("{\"from\":{\"id\":\"w\",\"name\":\"w\"},\"text\":\"hi\",\"files\":[{\"name\":\"a\",\"size\":1}]}", Encoding.UTF8, "application/json"))).StatusCode, 403, "hidden: " + path);
            await Client.SendText(M.S, un, N.S.Id, "from a friend"); Eq(heard.Text, "from a friend", "hidden: paired devices still reach it"); var hs = N.CreateShare(null, "note", TimeSpan.FromMinutes(1)); Eq((int)(await h.GetAsync(un + "/s/" + hs.Token + "/info")).StatusCode, 200, "links made on purpose still open"); N.S.Hidden = false;
            // 짝의 번호 · 이름을 베낀 낯선 기기
            await h.PostAsync(un + "/api/text", new StringContent(new JsonObject { ["from"] = new JsonObject { ["id"] = M.S.Id, ["name"] = "Mike\n\u001b[31m" }, ["text"] = "x" }.ToJsonString(), Encoding.UTF8, "application/json")); Is(!heard.Trusted && heard.FromId == null && heard.FromName == "Mike  [31m", "a stranger with a copied id and odd name");
            int asked = 0; bool twin = false; N.Ask = x => { asked++; twin |= x.Lookalike; return Task.FromResult(false); }; var codes = new List<int>(); for (int i = 0; i < 5; i++) codes.Add((int)(await h.PostAsync(un + "/api/ask", new StringContent("{\"from\":{\"id\":\"w\",\"name\":\"mike\"},\"files\":[{\"name\":\"a\",\"size\":1}]}", Encoding.UTF8, "application/json"))).StatusCode); Is(asked == 3 && codes[2] == 403 && codes[3] == 429 && twin, "declined three times: not asked again"); N.Ask = null;
        }

        // ── 이미 있는 것 빼기 ──
        string sd = D("lk", "album"); for (int i = 0; i < 6; i++) F(Path.Combine(sd, "in", $"p{i}.bin"), Rnd(3000 + i)); F(Path.Combine(sd, "empty.txt"), Array.Empty<byte>()); var fo = new FolderList().Add(sd); await Give(M, un, N.S.Id, new(), fo.Files.ToArray(), fo.Names.ToArray());
        Eq((await Client.Missing(M.S, un, N.S.Id, fo.Files, fo.Names)).Count, 0, "nothing is missing"); var p3 = Path.Combine(sd, "in", "p3.bin"); var was = File.ReadAllBytes(p3); was[5] ^= 1; File.WriteAllBytes(p3, was); F(Path.Combine(sd, "in", "new.bin"), Rnd(99)); fo = new FolderList().Add(sd); var miss = await Client.Missing(M.S, un, N.S.Id, fo.Files, fo.Names);
        Eq(string.Join(",", miss.Select(i => Path.GetFileName(fo.Files[i])).Order()), "new.bin,p3.bin", "same name and size but other contents is sent, and what is new"); await Give(M, un, N.S.Id, new() { Into = true }, miss.Select(i => fo.Files[i]).ToArray(), miss.Select(i => fo.Names[i]).ToArray());
        Is(!Directory.Exists(Path.Combine(N.S.SaveDir, "album (2)")) && File.Exists(Path.Combine(N.S.SaveDir, "album", "in", "new.bin")) && H(Path.Combine(N.S.SaveDir, "album", "in", "p3 (2).bin")) == H(p3), "put into the same folder, nothing overwritten"); Eq((await Client.Missing(M.S, un, N.S.Id, fo.Files, fo.Names)).Count, 0, "now nothing is missing");
        var odd = new[] { plain }; Eq((await Client.Missing(M.S, un, N.S.Id, odd, null)).Count, 0, "a single file"); N.S.Rules.Add(new SaveRule { Kind = "doc", Dir = D("lk", "docs") }); Eq((await Client.Missing(M.S, un, N.S.Id, odd, null)).Count, 1, "rules: looked up where it would go"); N.S.Rules.Clear();

        // ── 맡기기: M 이 N 에 맡기고, 꺼져 있던 O 가 켜지면 받음 ──
        {
            var os = new Settings { Id = "Oscar-id-0001", Name = "Oscar", Port = nextPort, SaveDir = D("Oscar", "save") }; nextPort += 4; string uo = "127.0.0.1:" + os.Port; string kmo = Node.NewToken(24), kno = Node.NewToken(24);
            M.S.Trusted.Add(new(os.Id, "Oscar", kmo, uo)); os.Trusted.Add(new(M.S.Id, "Mike", kmo, "127.0.0.1:" + M.Port)); N.S.Trusted.Add(new(os.Id, "Oscar", kno, uo)); os.Trusted.Add(new(N.S.Id, "Nova", kno, "127.0.0.1:" + N.Port)); var near = new List<Peer> { new() { Id = N.S.Id, Name = "Nova", Addr = "127.0.0.1", Port = N.Port } };
            Eq((await Client.Keepers(M.S, os.Id, near)).Count, 0, "nobody keeps unless switched on"); var me = M.S.Trusted.First(t => t.Id == os.Id); await Fails(() => Give(M, un, N.S.Id, new() { For = me }, new[] { plain }), "not switched on"); N.S.Keep = true; Eq((await Client.Keepers(M.S, os.Id, near)).Count, 1, "found a keeper"); Eq((await Client.Keepers(M.S, "someone-else", near)).Count, 0, "the keeper doesn't know that one"); await Fails(() => Give(M, un, N.S.Id, new() { For = new("x-1", "x", "k", null) }, new[] { plain }), "for a device the keeper doesn't know");
            var news = new List<string>(); M.Keeper.News += (x, st, to, by) => { lock (news) news.Add($"{x}|{st}|{to}|{by}"); }; int had0 = Directory.GetFiles(N.S.SaveDir).Length; var ki = new SendInfo { For = me, Title = "left with", Note = "a note", Dirs = { "album/nothing here" } }; await Give(M, un, N.S.Id, ki, fo.Files.ToArray(), fo.Names.Select(x => x.Replace("p1.bin", "../../p1: ?.bin")).ToArray());
            Is(N.Keeper.Items.Count == 1 && N.Keeper.Items[0].Files.Count == fo.Files.Count && Directory.GetFiles(N.S.SaveDir).Length == had0 && N.Keeper.Items[0].Files.All(f => Path.GetFileName(f.Path).All(char.IsAsciiDigit)), "kept under plain numbers, not among the received files"); string kd = N.Keeper.Items[0].Dir; Is(new Keeper(N, D("Nova", "data")).Items.Count == 1, "the list survives a restart");
            var k2i = new SendInfo { For = me }; await Give(M, un, N.S.Id, k2i, new[] { bigm }); Eq(await Client.TakeKept(M.S, un, N.S.Id, k2i.Xid), "back", "taken back"); Is(N.Keeper.Items.Count == 1 && Directory.GetDirectories(Path.GetDirectoryName(kd)).Length == 1, "and gone from the disk"); Eq(await Client.TakeKept(os, un, N.S.Id, ki.Xid), "none", "another device can't take it back");
            var O = new Node(os, D("Oscar", "data")); Incoming oi = null; O.InChanged += x => oi = x; O.Start(); N.Keeper.Kick(); for (int i = 0; i < 300 && (N.Keeper.Items.Count > 0 || news.Count == 0); i++) { await Task.Delay(100); if (i % 50 == 49) typeof(Keeper).GetField("_next", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(N.Keeper).GetType().GetMethod("Clear").Invoke(typeof(Keeper).GetField("_next", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(N.Keeper), null); N.Keeper.Kick(); }
            string oa = Path.Combine(os.SaveDir, "album"); Is(oi is { State: XferState.Done, Via: "Mike", Bundle: "left with", Note: "a note" } && oi.FromName.Contains("Nova"), "says who it is from and who handed it over"); Is(H(Path.Combine(oa, "in", "p3.bin")) == H(p3) && Directory.Exists(Path.Combine(oa, "nothing here")) && Directory.GetFiles(oa, "*", SearchOption.AllDirectories).Length == fo.Files.Count - 1 + Directory.GetFiles(oa, "p1*", SearchOption.AllDirectories).Length, "everything arrived under its own name"); Is(Directory.GetFiles(Path.GetDirectoryName(os.SaveDir), "*", SearchOption.AllDirectories).All(x => x.StartsWith(os.SaveDir) || x.Contains("data")), "an odd name stays inside the folder");
            Is(!Directory.Exists(Path.GetDirectoryName(kd)) && news.Count == 1 && news[0] == $"{ki.Xid}|sent|Oscar|Nova", "deleted after handing over, and the sender was told: " + string.Join(" ; ", news)); O.Dispose();
        }
        tl.Stop(); M.Dispose(); N.Dispose();
    }

    // ───── 묶음 이름 · 메모 · 규칙 · 거두기 ─────
    string pics = D("rule-pics"); B.S.Rules.Add(new SaveRule { Kind = "image", Dir = pics, Pattern = "{from}/{name}" });
    var i1 = new SendInfo { Title = "여름\n여행", Note = "둘째 날\n사진" }; string f1 = F(Path.Combine(src, "a.jpg"), Rnd(5000)), f2 = F(Path.Combine(src, "b.txt"), Rnd(3000)), f3 = F(Path.Combine(src, "c.txt"), Rnd(20)), f4 = F(Path.Combine(src, "d.txt"), Rnd(20));
    Incoming last = null; B.InChanged += x => last = x;
    await Give(A, ub, B.S.Id, i1, new[] { f1, f2, f3, f4 });
    Is(last.State == XferState.Done && last.Bundle == "여름 여행" && last.Note == "둘째 날\n사진" && last.Title == "여름 여행", "title and note arrive");
    string g1 = Path.Combine(pics, "Alpha", "a.jpg"), g2 = Path.Combine(B.S.SaveDir, "b.txt"); Is(File.Exists(g1) && H(g1) == H(f1) && File.Exists(g2), "rule put the picture in its folder");
    File.AppendAllText(Path.Combine(B.S.SaveDir, "c.txt"), "x"); B.Ledger.Opened(new[] { g2 });
    var look = await Client.Recall(A.S, ub, B.S.Id, i1.Xid, i1.Token, false); Eq(look, new RecallResult(2, 1, 1, 0, false, false), "recall look"); Is(File.Exists(g1), "look takes nothing");
    await Fails(() => Client.Recall(A.S, ub, B.S.Id, i1.Xid, "nope", true), "recall with a wrong token");
    await Fails(() => Client.Recall(liar, ub, B.S.Id, i1.Xid, i1.Token, true), "recall by another device");
    var stolen = new Settings { Id = A.S.Id }; await Fails(() => Client.Recall(stolen, ub, B.S.Id, i1.Xid, i1.Token, true), "recall without the pairing key");
    int told = 0; B.Recalled += (_, n) => told += n;
    Eq(await Client.Recall(A.S, ub, B.S.Id, i1.Xid, i1.Token, true), new RecallResult(2, 1, 1, 0, false, false), "recall take"); Is(!File.Exists(g1) && File.Exists(g2) && File.Exists(Path.Combine(B.S.SaveDir, "c.txt")) && told == 2, "recall removed only untouched files");
    Eq((await Client.Recall(A.S, ub, B.S.Id, i1.Xid, i1.Token, true)).Taken, 0, "recall twice");
    B.S.AllowRecall = false; Is((await Client.Recall(A.S, ub, B.S.Id, i1.Xid, i1.Token, true)).Off && !Client.CanDo(await Client.Info(ub, TimeSpan.FromSeconds(3)), "recall"), "recall can be switched off"); B.S.AllowRecall = true;
    var again = new Ledger(D("Bravo", "data")).Find(i1.Xid, A.S.Id); Is(again != null && again.Files.Count == 4 && again.Files.Count(x => x.Taken) == 2 && again.Files.Any(x => x.Opened), "ledger survives a restart");
    B.S.Rules[0].Dir = OperatingSystem.IsWindows() ? "Q:\\none\\here" : "/proc/none"; await Give(A, ub, B.S.Id, new(), new[] { f1 }); Is(last.RuleMissed && File.Exists(Path.Combine(B.S.SaveDir, "a.jpg")), "missing rule folder falls back"); B.S.Rules.Clear();
    // 폴더째 · 거두면 빈 폴더도
    var i2 = new SendInfo(); await Give(A, ub, B.S.Id, i2, new[] { f2, f3 }, new[] { "짐/안/b.txt", "짐/c.txt" }); Is(File.Exists(Path.Combine(B.S.SaveDir, "짐", "안", "b.txt")), "folder structure");
    await Client.Recall(A.S, ub, B.S.Id, i2.Xid, i2.Token, true); Is(!Directory.Exists(Path.Combine(B.S.SaveDir, "짐")) && Directory.Exists(B.S.SaveDir), "empty folder is tidied, save folder stays");

    // ───── 끊긴 뒤 이어 보내기 (다른 길로) ─────
    string big = F(Path.Combine(src, "big.bin"), Rnd(12_000_000)); var cut = new CutProxy(B.Port, 5_000_000); var msgs = new List<string>(); var i3 = new SendInfo();
    await Give(A, cut.Url, B.S.Id, i3, new[] { f2, big, f3 }, new[] { "묶음/b.txt", "묶음/big.bin", "묶음/c.txt" }, st: m => msgs.Add(m));
    string got = Path.Combine(B.S.SaveDir, "묶음", "big.bin"); Is(H(got) == H(big) && last.State == XferState.Done && msgs.Count >= 2, "continued over another address");
    Is(last.Files.First(x => x.Name == "big.bin").Size == 12_000_000 && cut.Passed < 7_000_000, "first way was cut"); Is(!Directory.Exists(Path.Combine(B.S.SaveDir, "묶음 (2)")) && Directory.GetFiles(Path.Combine(B.S.SaveDir, "묶음")).Length == 3, "same folder, no leftovers");
    // 앱을 껐다 켠 뒤 (새 묶음 정보, 같은 번호)
    var cut2 = new CutProxy(B.Port, 6_000_000); var i4 = new SendInfo(); A.S.Trusted[0] = A.S.Trusted[0] with { Addr = "127.0.0.1:9" }; int before = cut2.Passed;
    using (var stop = new CancellationTokenSource()) { try { await Client.SendFiles(A.S, cut2.Url, B.S.Id, new[] { f2, big }, info: i4); Is(false, "cut send should fail"); } catch (Exception e) { Is(Client.IsNetError(e), "cut is a network error: " + e.GetType().Name); } }
    await Task.Delay(300); Is(Directory.GetFiles(B.S.SaveDir, "*.part").Length == 1, "part kept"); long partLen = new FileInfo(Directory.GetFiles(B.S.SaveDir, "*.part")[0]).Length;
    long firstSeen = -1; await Client.Deliver(A.S, ub, B.S.Id, new[] { f2, big }, null, new SendInfo { Xid = i4.Xid }, (d, t, _) => { if (firstSeen < 0 && d > 3000) firstSeen = d; }, null, default, resume: true);
    Is(H(Path.Combine(B.S.SaveDir, "big.bin")) == H(big) && firstSeen >= partLen && !File.Exists(Path.Combine(B.S.SaveDir, "b (3).txt")), $"continued after a restart from {partLen}, first progress {firstSeen}"); Is(Directory.GetFiles(B.S.SaveDir, "*.part").Length == 0, "no part left");
    // 원본이 바뀌면 이어 붙이지 않음
    var cut3 = new CutProxy(B.Port, 6_000_000); var i5 = new SendInfo(); string big2 = F(Path.Combine(src, "big2.bin"), Rnd(12_000_000)); try { await Client.SendFiles(A.S, cut3.Url, B.S.Id, new[] { big2 }, info: i5); } catch { }
    await Task.Delay(300); File.WriteAllBytes(big2, Rnd(12_000_000)); File.SetLastWriteTimeUtc(big2, DateTime.UtcNow.AddMinutes(1)); await Give(A, ub, B.S.Id, new SendInfo { Xid = i5.Xid }, new[] { big2 }, resume: true); Is(Directory.GetFiles(B.S.SaveDir, "big2*").Where(x => !x.EndsWith(".part")).Any(x => H(x) == H(big2)), "changed source is sent whole");
    B.Ledger.DropParts(A.S.Id, i5.Xid);
    // 취소하면 조각을 치움
    using (var stop = new CancellationTokenSource()) { var i6 = new SendInfo(); string big3 = F(Path.Combine(src, "big3.bin"), Rnd(60_000_000)); A.S.Labs["lab.speedLimit"] = true; try { await Client.Deliver(A.S, ub, B.S.Id, new[] { big3 }, null, i6, (d, t, _) => { if (d > 3_000_000) stop.Cancel(); }, null, stop.Token); Is(false, "cancel"); } catch (Exception) { } A.S.Labs.Clear(); await Task.Delay(1500); Is(Directory.GetFiles(B.S.SaveDir, "big3*").Length == 0, "cancel leaves nothing: " + string.Join(",", Directory.GetFiles(B.S.SaveDir, "big3*").Select(Path.GetFileName))); }
    // 짝짓지 않은 기기는 조각을 남기지 않음
    var (C, uc) = Make("Charlie"); B.S.AutoAccept = true; var cut4 = new CutProxy(B.Port, 6_000_000); try { await Client.SendFiles(C.S, cut4.Url, B.S.Id, new[] { big }, info: new()); } catch { } await Task.Delay(300); Is(Directory.GetFiles(B.S.SaveDir, "*.part").Length == 0, "no part for strangers"); B.S.AutoAccept = false;
    await Fails(() => Client.SendFiles(C.S, ub, B.S.Id, new[] { f1 }, info: new()), "stranger is refused without an answer");

    // ───── 온전히 도착했는지 · 끊김 · 원본의 문제 ─────
    {
        var (P, up) = Make("Romeo"); var (Q, uq) = Make("Sierra"); Pair(P, Q); Incoming inc = null; Q.InChanged += x => inc = x; string d = D("whole"), qs = Q.S.SaveDir; var say = new List<string>();
        string[] Left() => Directory.GetFiles(qs, "*.part", SearchOption.AllDirectories); void Wipe() { foreach (var x in Directory.GetFileSystemEntries(qs)) if (File.Exists(x)) File.Delete(x); else Directory.Delete(x, true); }
        // 오는 길에 한 바이트가 바뀜: 그 파일만 다시, 끝에는 똑같이. 작은 파일 묶음도
        string w1 = F(Path.Combine(d, "w1.bin"), Rnd(3_000_000)), w2 = F(Path.Combine(d, "w2.txt"), Rnd(900)), w3 = F(Path.Combine(d, "w3.txt"), Array.Empty<byte>());
        var bent = new CutProxy(Q.Port, 0) { Bend = 1_000_000 }; await Give(P, bent.Url, Q.S.Id, new(), new[] { w3, w2, w1 }, st: say.Add); Is(say.Count >= 1 && H(Path.Combine(qs, "w1.bin")) == H(w1) && H(Path.Combine(qs, "w2.txt")) == H(w2) && new FileInfo(Path.Combine(qs, "w3.txt")).Length == 0 && Directory.GetFiles(qs).Length == 3, "a damaged file is sent again: " + string.Join("; ", say) + Directory.GetFiles(qs).Length);
        Wipe(); Q.S.Trust(l => l.Where(x => false)); Q.S.AutoAccept = true; var solo = new Settings { Id = "solo-id-01", Name = "Solo" }; bent = new CutProxy(Q.Port, 0) { Bend = 1_000_000 }; string why = null; try { await Client.Deliver(solo, bent.Url, Q.S.Id, new[] { w1 }, null, new(), null, null, default); } catch (Exception e) { why = e.Message; }
        Is(why != null && why.Contains("differs") && Directory.GetFiles(qs).Length == 0, "a stranger's damaged file: said, nothing kept: " + why); Q.S.AutoAccept = false; Q.S.Trust(_ => new[] { new TrustedPeer(P.S.Id, P.S.Name, P.S.Trusted[0].Key, null) });
        // 5000개가 넘음 · 빈 폴더 · 바로가기
        string many = D("whole", "많이"); for (int k = 0; k < 5200; k++) F(Path.Combine(many, "d" + k % 30, k + ".txt"), BitConverter.GetBytes(k)); Directory.CreateDirectory(Path.Combine(many, "빈", "안")); var fl = new FolderList().Add(many); Is(fl.Files.Count == 5200 && fl.Empty.SequenceEqual(new[] { "많이/빈/안" }) && fl.Skipped.Count == 0, "folder list");
        await Give(P, uq, Q.S.Id, new SendInfo { Dirs = fl.Empty }, fl.Files.ToArray(), fl.Names.ToArray()); var there = Directory.GetFiles(Path.Combine(qs, "많이"), "*", SearchOption.AllDirectories); Is(there.Length == 5200 && there.All(x => BitConverter.ToInt32(File.ReadAllBytes(x)).ToString() == Path.GetFileNameWithoutExtension(x)) && Directory.Exists(Path.Combine(qs, "많이", "빈", "안")), $"5200 files and an empty folder ({there.Length})");
        if (OperatingSystem.IsWindows()) { var j = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd", $"/c mklink /J \"{Path.Combine(many, "loop")}\" \"{many}\"") { CreateNoWindow = true, RedirectStandardOutput = true }); j.WaitForExit(); fl = new FolderList().Add(many); Is(fl.Files.Count == 5200 && fl.Links.Count == 1, "a junction to itself is not followed"); Directory.Delete(Path.Combine(many, "loop")); }
        Wipe();
        // 원본: 쓰는 중 · 보내는 사이 바뀜 · 없어짐
        using (var hold = new FileStream(w2, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) if (OperatingSystem.IsWindows()) { var t1 = Environment.TickCount64; try { await Give(P, uq, Q.S.Id, new(), new[] { w1, w2 }); Is(false, "file in use"); } catch (SourceError e) { Is(e.Message.Contains("w2.txt") && Environment.TickCount64 - t1 < 3000 && Directory.GetFiles(qs).Length == 0, "file in use is named at once, nothing half sent"); } }
        string live = F(Path.Combine(d, "live.bin"), Rnd(20_000_000)); P.S.Labs["lab.speedLimit"] = true; bool touched = false;
        try { await Client.Deliver(P.S, uq, Q.S.Id, new[] { live }, null, new(), (n, _, _) => { if (n > 2_000_000 && !touched) { touched = true; using var f = new FileStream(live, FileMode.Open, FileAccess.Write, FileShare.ReadWrite); f.Write(new byte[100]); } }, null, default); Is(false, "changed while sending"); } catch (SourceError e) { ok++; Is(e.Message.Contains("live.bin"), "changed while sending is said"); }
        await Task.Delay(300); Is(Directory.GetFiles(qs).Length == 0, "and nothing is left: " + string.Join(",", Directory.GetFiles(qs)));
        // 받는 중에 앱이 꺼져도 이어 받게 조각을 처음부터 적어 둠 · 옛 연결이 매달려 있어도 새 연결이 이어받음
        var sx = new SendInfo(); var stuck = new CutProxy(Q.Port, 6_000_000) { Hang = true }; var first = Client.SendFiles(P.S, stuck.Url, Q.S.Id, new[] { live }, info: sx); while (stuck.Passed < 6_000_000) await Task.Delay(50); await Task.Delay(300);
        var pt = new Ledger(D("Sierra", "data")).FindPart(P.S.Id, sx.Xid, "live.bin", 20_000_000, Ledger.Ms(File.GetLastWriteTimeUtc(live))); Is(pt != null && inc.State == XferState.Receiving, "the part is on record while it arrives"); P.S.Labs.Clear();
        long seen0 = -1; await Client.SendFiles(P.S, uq, Q.S.Id, new[] { live }, (n, _, _) => { if (seen0 < 0 && n > 0) seen0 = n; }, resume: true, info: new SendInfo { Xid = sx.Xid }); Is(seen0 > 4_000_000 && Directory.GetFiles(qs).Length == 1 && H(Path.Combine(qs, "live.bin")) == H(live), $"a hanging line is taken over from {seen0}"); stuck.Stop(); try { await first; } catch { }
        // 받는 쪽의 문제는 '끊김' 이 아니라 그 까닭으로, 바로
        Wipe(); string sv = Q.S.SaveDir; Q.S.SaveDir = F(Path.Combine(Root, "not-a-folder"), Rnd(3)); var t2 = Environment.TickCount64; try { await Give(P, uq, Q.S.Id, new(), new[] { live }); Is(false, "bad save folder"); } catch (Exception e) { Is(!Client.IsNetError(e) && Environment.TickCount64 - t2 < 15_000 && !e.Message.Contains("reach"), "receiver's own problem is told: " + e.GetType().Name + " " + e.Message); } Q.S.SaveDir = sv;
        // 묻는 동안 보낸 쪽이 그만둠
        Q.S.Trust(_ => Array.Empty<TrustedPeer>()); var never = new TaskCompletionSource<bool>(); Q.Ask = _ => never.Task; using (var stop = new CancellationTokenSource(1500)) try { await Client.SendFiles(solo, uq, Q.S.Id, new[] { w2 }, ct: stop.Token); } catch { } await Task.Delay(1500); Is(inc.State == XferState.Failed, "asking ends when the sender gives up: " + inc.State);
        // 두 묶음을 한꺼번에, 같은 이름
        Q.Ask = null; Q.S.AutoAccept = true; await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => Client.Deliver(solo, uq, Q.S.Id, new[] { w1, w2 }, null, new(), null, null, default))); Is(Directory.GetFiles(qs, "w1*").Length == 6 && Directory.GetFiles(qs, "w1*").All(x => H(x) == H(w1)) && Directory.GetFiles(qs, "w2*").Length == 6 && Left().Length == 0, "six at once with the same names");
        await Fails(() => Client.SendText(solo, uq, Q.S.Id, new string('x', 9 << 20)), "a text that is too long");
        // 보내는 쪽만 클립보드를 함께 쓸 때: 내용을 남기지 말라는 표시가 붙음
        Q.S.Trust(_ => new[] { new TrustedPeer(P.S.Id, "p", P.S.Trusted.First(x => x.Id == Q.S.Id).Key, null) }); foreach (bool on in new[] { false, true }) { Q.S.ClipSync = on; TextMsg clipGot = null; void Take(TextMsg m) => clipGot = m; Q.TextReceived += Take; await Client.SendText(P.S, uq, Q.S.Id, "secret", true); Q.TextReceived -= Take; Is(clipGot?.Clip == on && clipGot.Quiet == !on, "clipboard text while sharing is " + on); } P.Dispose(); Q.Dispose();
        // 이름: 확장자를 지키고, 그림 글자를 반으로 자르지 않음
        string ln = Net.SafeName(new string('가', 300) + ".jpeg"); Is(ln.EndsWith(".jpeg") && ln.Length <= 180, "long name keeps its extension"); ln = Net.SafeName(string.Concat(Enumerable.Repeat("😀", 200)) + ".png"); Is(ln.EndsWith("😀.png") && !ln.Contains('\ufffd'), "emoji are not cut in half"); Is(OperatingSystem.IsWindows() || Encoding.UTF8.GetByteCount(Net.SafeName(new string('가', 300) + ".jpeg")) <= 235, "short enough in bytes");
        // 설정 파일이 깨짐: 바로 전 것으로
        var set = Settings.Load(); set.Name = "Kept"; set.Trust(_ => new[] { new TrustedPeer("a", "b", "c", null) }); set.Save(); string sf = Path.Combine(Settings.Dir, "settings.json"); File.WriteAllBytes(sf, new byte[400]); var back = Settings.Load(); Is(back.Name == "Kept" && back.Trusted.Count == 1 && back.Id == set.Id && File.Exists(sf + ".broken"), "broken settings come back from the copy"); File.Delete(sf); Is(Settings.Load().Name == "Kept", "also when the file is gone");
    }

    // ───── 달라진 곳만 ─────
    for (int k = 0; k < 60; k++)
    {
        var o = Rnd(Random.Shared.Next(1, 400_000)); var l = o.ToList();
        for (int e = Random.Shared.Next(4); e > 0; e--) { int at = Random.Shared.Next(l.Count + 1); if (Random.Shared.Next(2) == 0) l.InsertRange(at, Rnd(Random.Shared.Next(1, 300))); else l.RemoveRange(at, Math.Min(l.Count - at, Random.Shared.Next(1, 300))); }
        string of = F(Path.Combine(Root, "d", "old"), o), nf = F(Path.Combine(Root, "d", "new"), l.ToArray()), df = Path.Combine(Root, "d", "delta"), rf = Path.Combine(Root, "d", "out");
        var r = Delta.Make(nf, Delta.Sign(of), df, default); if (r == null) { ok++; continue; }
        using var ds = File.OpenRead(df); string h = await Delta.Apply(of, ds, rf, l.Count); Is(h == r.Value.hash && H(rf) == H(nf), "delta round " + k);
    }
    A.S.Labs["lab.delta"] = B.S.Labs["lab.delta"] = true; long saved = 0; Client.DeltaSaved += n => saved = n;
    var v1 = Rnd(20_000_000); string pf = F(Path.Combine(src, "project.dat"), v1); await Give(A, ub, B.S.Id, new(), new[] { pf }); Eq(saved, 0L, "first time nothing to reuse");
    var v2 = v1.Take(7_000_000).Concat(Rnd(1234)).Concat(v1.Skip(7_000_000)).ToArray(); File.WriteAllBytes(pf, v2); await Give(A, ub, B.S.Id, new(), new[] { pf });
    Is(saved > 19_900_000 && H(Path.Combine(B.S.SaveDir, "project (2).dat")) == H(pf) && new FileInfo(Path.Combine(B.S.SaveDir, "project.dat")).Length == 20_000_000, $"only the change was sent (saved {saved}), old copy kept");
    saved = 0; File.WriteAllBytes(pf, Rnd(20_000_000)); await Give(A, ub, B.S.Id, new(), new[] { pf }); Is(saved == 0 && H(Path.Combine(B.S.SaveDir, "project (3).dat")) == H(pf), "completely different file goes the normal way"); A.S.Labs.Clear(); B.S.Labs.Clear();

    // ───── 폴더 짝 ─────
    Dictionary<string, (long, string)> b0(params (string, string)[] x) => x.ToDictionary(k => k.Item1, k => (1L, k.Item2)); Dictionary<string, (long, long, string)> m0(params (string, string)[] x) => x.ToDictionary(k => k.Item1, k => (1L, 1L, k.Item2));
    var cp = FolderPairs.Compare(b0(("same", "1"), ("mineCh", "1"), ("theirCh", "1"), ("both", "1"), ("goneHere", "1"), ("goneThere", "1"), ("goneHereCh", "1"), ("goneThereCh", "1"), ("goneBoth", "1"), ("locked", "1")),
        m0(("same", "1"), ("mineCh", "2"), ("theirCh", "1"), ("both", "2"), ("goneThere", "1"), ("goneThereCh", "2"), ("newMine", "9"), ("newSame", "5"), ("newDiff", "6")), m0(("same", "1"), ("mineCh", "1"), ("theirCh", "2"), ("both", "3"), ("goneHere", "1"), ("goneHereCh", "2"), ("newTheirs", "9"), ("newSame", "5"), ("newDiff", "7"), ("locked", "1")), x => x == "locked");
    string plan0 = string.Join(" ", cp.Items.OrderBy(x => x.Path, StringComparer.Ordinal).Select(x => $"{x.Path}:{x.Act}{(x.On ? "" : "?")}")); Eq(plan0, "both:Both goneHere:DelThere? goneHereCh:Get goneThere:DelHere? goneThereCh:Send mineCh:Send newDiff:Both newMine:Send newTheirs:Get theirCh:Get", "three way compare"); Is(cp.Same == 2 && cp.Base.ContainsKey("locked"), "same and locked");
    Is(FolderPairs.Compare(new(), m0(("A.txt", "1")), m0(("a.txt", "1")), _ => false) is { Items.Count: 0, Skipped.Count: 1 }, "names differing in case are skipped");

    string pa = D("pairA"), pb = D("pairB"); F(Path.Combine(pa, "one.txt"), Encoding.UTF8.GetBytes("one")); F(Path.Combine(pa, "sub", "two.txt"), Encoding.UTF8.GetBytes("two")); F(Path.Combine(pb, "three.txt"), Encoding.UTF8.GetBytes("three")); F(Path.Combine(pa, "clash.txt"), Encoding.UTF8.GetBytes("from A")); F(Path.Combine(pb, "clash.txt"), Encoding.UTF8.GetBytes("from B"));
    FolderPair askd = null; B.Pairs.Asked += x => askd = x; var pp = await A.Pairs.Invite(pa, "Work", B.S.Id, "Bravo", ub); Is(askd != null && askd.State == "asked" && pp.State == "wait", "invite");
    await Fails(() => A.Pairs.Preview(pp, ub), "preview before the other side chose a folder"); B.Pairs.Accept(askd.Id, pb); await Fails(() => A.Pairs.Invite(Path.Combine(pa, "sub"), "x", B.S.Id, "Bravo", ub), "folder inside another pair");
    string Tree(string d) => string.Join(" ", Directory.GetFiles(d, "*", SearchOption.AllDirectories).Where(x => !x.Contains(SafePath.Bin)).Select(x => Path.GetRelativePath(d, x).Replace('\\', '/') + "=" + File.ReadAllText(x)).OrderBy(x => x, StringComparer.Ordinal));
    string ta = Tree(pa), tb = Tree(pb); var pl = await A.Pairs.Preview(pp, ub); Is(Tree(pa) == ta && Tree(pb) == tb && pl.Items.Count == 4, "preview changes nothing"); Eq(await A.Pairs.Apply(pp, pl), (4, 0), "first match: " + string.Join("; ", pl.Items.Select(x => x.Error)));
    Eq(Tree(pa), "clash (Bravo).txt=from B clash.txt=from A one.txt=one sub/two.txt=two three.txt=three", "A after first"); Eq(Tree(pb), Tree(pa), "B equals A"); Is(Directory.GetFiles(Path.Combine(pb, SafePath.Bin), "clash.txt", SearchOption.AllDirectories).Length == 1, "replaced file is in the bin");
    Is((await A.Pairs.Preview(pp, ub)).Items.Count == 0 && (await B.Pairs.Preview(B.Pairs.List[0], ua)).Items.Count == 0, "nothing left to do, from either side");
    File.Delete(Path.Combine(pa, "one.txt")); File.WriteAllText(Path.Combine(pb, "three.txt"), "three!"); File.WriteAllText(Path.Combine(pa, "sub", "two.txt"), "TWO"); pl = await A.Pairs.Preview(pp, ub); Is(pl.Items.Single(x => x.Path == "one.txt") is { Act: PairAct.DelThere, On: false }, "delete is offered, not ticked");
    Eq(await A.Pairs.Apply(pp, pl), (2, 0), "without deletes" + string.Join(";", pl.Items.Select(x => x.Path + x.Act + x.Error))); Is(File.Exists(Path.Combine(pb, "one.txt")), "nothing deleted unasked"); pl = await A.Pairs.Preview(pp, ub); Is(pl.Items.Count == 1 && pl.Items[0].Act == PairAct.DelThere, "still offered next time"); pl.Items[0].On = true;
    File.WriteAllText(Path.Combine(pb, "one.txt"), "edited meanwhile"); Eq(await A.Pairs.Apply(pp, pl), (0, 1), "changed meanwhile is left alone"); Is(File.ReadAllText(Path.Combine(pb, "one.txt")) == "edited meanwhile", "still there");
    File.WriteAllText(Path.Combine(pb, "one.txt"), "one"); pl = await A.Pairs.Preview(pp, ub); foreach (var x in pl.Items) x.On = true; await A.Pairs.Apply(pp, pl); Is(!File.Exists(Path.Combine(pb, "one.txt")) && Directory.GetFiles(Path.Combine(pb, SafePath.Bin), "one.txt", SearchOption.AllDirectories).Any(x => File.ReadAllText(x) == "one"), "deleted file is in the bin"); Eq(Tree(pa), Tree(pb), "equal again");
    using (var hold = new FileStream(Path.Combine(pb, "three.txt"), FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { File.SetLastWriteTimeUtc(hold.SafeFileHandle, DateTime.UtcNow); pl = await A.Pairs.Preview(pp, ub); Is(!OperatingSystem.IsWindows() || pl.Items.Count == 0 && pl.Skipped.Any(x => x.path == "three.txt"), "a file in use is skipped, not taken for deleted"); }
    string moved = pb + "-moved"; Directory.Move(pb, moved); await Fails(() => A.Pairs.Preview(pp, ub), "missing folder is an error, not a mass delete"); Directory.Move(moved, pb); await A.Pairs.Apply(pp, await A.Pairs.Preview(pp, ub));
    // 짝지은 기기가 못된 경로를 보냄
    string who = "who=" + A.S.Id + "&pid=" + pp.Id; var body = Encoding.UTF8.GetBytes("evil"); string eh = Convert.ToHexStringLower(SHA256.HashData(body)); string outside = F(Path.Combine(Root, "outside.txt"), Encoding.UTF8.GetBytes("safe"));
    async Task<int> Raw(HttpMethod m, string q, HttpContent c, bool key = true) { using var h = new HttpClient(); var r = new HttpRequestMessage(m, ub + q) { Content = c }; if (key) r.Headers.Add("X-ShareNow-Key", B.S.Trusted.First(x => x.Id == A.S.Id).Key); return (int)(await h.SendAsync(r)).StatusCode; }
    foreach (var p in new[] { "../outside.txt", "..\\outside.txt", outside, "sub/../../outside.txt", "C:evil.txt", "NUL", "a:b", SafePath.Bin + "/x" })
    { string e = Uri.EscapeDataString(p); Is(await Raw(HttpMethod.Put, $"/api/pf/put?{who}&p={e}&h={eh}&was=", new ByteArrayContent(body)) >= 400, "put refused " + p); Is(await Raw(HttpMethod.Get, $"/api/pf/get?{who}&p={e}", null) >= 400, "get refused " + p); Is(await Raw(HttpMethod.Post, "/api/pf/del", new StringContent(new JsonObject { ["from"] = new JsonObject { ["id"] = A.S.Id }, ["pid"] = pp.Id, ["p"] = p, ["was"] = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes("safe"))) }.ToJsonString())) >= 400, "del refused " + p); }
    Is(File.ReadAllText(outside) == "safe", "outside file untouched"); Is(await Raw(HttpMethod.Get, $"/api/pf/get?{who}&p=clash.txt", null, false) == 403, "no key, no files"); Is(await Raw(HttpMethod.Put, $"/api/pf/put?{who}&p=ok.txt&h={eh}&was=", new ByteArrayContent(body)) == 200, "good put works"); Is(await Raw(HttpMethod.Put, $"/api/pf/put?{who}&p=ok.txt&h={eh}&was=", new ByteArrayContent(body)) == 409, "put never overwrites unexpectedly"); Is(await Raw(HttpMethod.Put, $"/api/pf/put?{who}&p=ok2.txt&h={new string('0', 64)}&was=", new ByteArrayContent(body)) == 400 && !File.Exists(Path.Combine(pb, "ok2.txt")), "broken content is not stored");
    if (OperatingSystem.IsWindows())
    {
        string far = D("far"); F(Path.Combine(far, "x.txt"), body); var j = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd", $"/c mklink /J \"{Path.Combine(pb, "link")}\" \"{far}\"") { CreateNoWindow = true, RedirectStandardOutput = true }); j.WaitForExit();
        Is(await Raw(HttpMethod.Put, $"/api/pf/put?{who}&p=link/y.txt&h={eh}&was=", new ByteArrayContent(body)) == 409 && !File.Exists(Path.Combine(far, "y.txt")), "junctions are not followed"); pl = await A.Pairs.Preview(pp, ub); Is(pl.Items.All(x => !x.Path.StartsWith("link")) && pl.Skipped.Any(x => x.path == "link"), "junction is skipped and reported"); Directory.Delete(Path.Combine(pb, "link"));
    }
    // 처음부터 똑같던 폴더: 한 번 살펴보기만 해도 다음에 누가 지우고 고쳤는지 앎 (양쪽 다)
    string qa = D("sameA"), qb = D("sameB"); foreach (var x in new[] { "a.txt", "b.txt", "c.txt" }) { F(Path.Combine(qa, x), Encoding.UTF8.GetBytes(x)); F(Path.Combine(qb, x), Encoding.UTF8.GetBytes(x)); }
    var q1 = await A.Pairs.Invite(qa, "Same", B.S.Id, "Bravo", ub); B.Pairs.Accept(q1.Id, qb); Is((await A.Pairs.Preview(q1, ub)).Items.Count == 0, "equal from the start");
    File.Delete(Path.Combine(qb, "a.txt")); File.WriteAllText(Path.Combine(qa, "b.txt"), "edited"); string Acts(PairPlan x) => string.Join(" ", x.Items.Select(i => i.Path + ":" + i.Act)); Eq(Acts(await A.Pairs.Preview(q1, ub)), "a.txt:DelHere b.txt:Send", "who changed what, seen from A"); Eq(Acts(await B.Pairs.Preview(B.Pairs.List.First(x => x.Id == q1.Id), ua)), "a.txt:DelThere b.txt:Get", "seen from B"); A.Pairs.Remove(q1.Id); B.Pairs.Remove(q1.Id);
    A.Pairs.Remove(pp.Id); Is(File.Exists(Path.Combine(pa, "clash.txt")) && A.Pairs.List.Count == 0, "unpairing keeps files");
    var again2 = new FolderPairs(B, D("Bravo", "data")); Is(again2.List.Count == 1 && again2.List[0].Dir == pb, "pairs survive a restart");
    foreach (var n in new[] { A, B, C }) n.Dispose();
}
catch (Exception e) { bad++; Console.WriteLine("CRASH " + e); }
finally { try { Directory.Delete(Root, true); } catch { } }
Console.WriteLine($"{ok} ok, {bad} failed");
return bad == 0 ? 0 : 1;

/// <summary>앞쪽에서 limit 바이트를 넘기면 모든 연결을 끊고 더 받지 않음 (길 하나가 사라진 것처럼)</summary>
sealed class CutProxy
{
    /// <summary>이만큼 지난 곳의 한 바이트를 한 번 바꿈 · 끊지 않고 매달려 있기만 함</summary>
    public int Bend; public bool Hang; public void Stop() { _l.Stop(); lock (_all) foreach (var x in _all) x.Close(); }
    readonly TcpListener _l = new(IPAddress.Loopback, 0); readonly int _limit; int _n; readonly List<TcpClient> _all = new(); public int Passed => _n; public string Url;
    public CutProxy(int to, int limit)
    {
        _limit = limit; _l.Start(); Url = "http://127.0.0.1:" + ((IPEndPoint)_l.LocalEndpoint).Port;
        _ = Task.Run(async () => { while (true) { TcpClient c; try { c = await _l.AcceptTcpClientAsync(); } catch { return; } var u = new TcpClient(); await u.ConnectAsync(IPAddress.Loopback, to); lock (_all) { _all.Add(c); _all.Add(u); } _ = Pump(c, u, true); _ = Pump(u, c, false); } });
    }
    async Task Pump(TcpClient a, TcpClient b, bool count)
    {
        var buf = new byte[65536];
        try { while (true) { int n = await a.GetStream().ReadAsync(buf); if (n <= 0) { b.Client.Shutdown(SocketShutdown.Send); return; } if (count && Bend > 0 && _n + n > Bend) { buf[n / 2] ^= 1; Bend = 0; } await b.GetStream().WriteAsync(buf.AsMemory(0, n)); if (count && Interlocked.Add(ref _n, n) > _limit && _limit > 0) { if (Hang) { await Task.Delay(-1); } _l.Stop(); lock (_all) foreach (var x in _all) x.Client.Close(0); return; } } } catch { a.Close(); b.Close(); }
    }
}
