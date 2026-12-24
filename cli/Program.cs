using System.Diagnostics;
using System.Text;
using System.Text.Json.Nodes;
using QRCoder;
using ShareNow;

Console.OutputEncoding = Encoding.UTF8;
var S = Settings.Load();
bool KO = S.Lang == "ko" || (S.Lang != "en" && ((Environment.GetEnvironmentVariable("LANG") ?? "").StartsWith("ko") || System.Globalization.CultureInfo.CurrentUICulture.Name.StartsWith("ko") || OperatingSystem.IsWindows() && System.Globalization.CultureInfo.InstalledUICulture.Name.StartsWith("ko")));
string L(string ko, string en) => KO ? ko : en;
void Err(string m) { Console.Error.WriteLine("✗ " + m); }

var argv = args.ToList();
string Opt(string name) { int i = argv.IndexOf(name); if (i < 0 || i + 1 >= argv.Count) return null; string v = argv[i + 1]; argv.RemoveRange(i, 2); return v; }
bool Flag(params string[] names) { bool f = false; foreach (var n in names) while (argv.Remove(n)) f = true; return f; }

if (argv.Count == 0 || Flag("-h", "--help", "help")) { Help(); return 0; }
if (Flag("-v", "--version", "version")) { Console.WriteLine("passover " + Settings.Version); return 0; }
string cmd = argv[0]; argv.RemoveAt(0);
try
{
    switch (cmd)
    {
        case "send": return await Send();
        case "text": return await SendText(false);
        case "clip": return await SendText(true);
        case "recv": case "receive": return await Recv(false);
        case "daemon": return await Recv(true);
        case "link": case "share": return await Link();
        case "list": case "ls": return await List();
        case "pin": return await Pin();
        case "pair": return await Pair();
        case "untrust": return Untrust();
        case "add-peer": S.ManualPeers.Add(argv.FirstOrDefault() ?? throw new ArgumentException(L("주소를 적으세요", "Give an address"))); S.Save(); await Reload(); Console.WriteLine(L("추가했습니다: ", "Added: ") + argv[0]); return 0;
        case "memo": return await Memo();
        case "config": return Config();
        case "service": return Service();
        case "web": Console.WriteLine("https://kgy9948.github.io/PassOver/app/"); return 0;
        default: Err(L("모르는 명령: ", "Unknown command: ") + cmd); Help(); return 2;
    }
}
catch (Exception ex) { Err(ex.Message); return 1; }

void Help()
{
    Console.WriteLine(KO ? $$"""
    PassOver {{Settings.Version}} — 어디서나 보내고 받기 (Windows · Linux · macOS)

    보내기
      passover send <파일...> [--to 기기]          파일 보내기 (기기: 이름 · IP · Tailscale 이름)
      passover text "<글>" [--to 기기]            글 · 링크 보내기
      passover clip [--to 기기]                   내 클립보드(텍스트)를 보내기
      passover link <파일...> [--text "글"] [--minutes 60]
                                                  QR · 링크로 공유 (받는 쪽은 브라우저만)
    받기
      passover recv [--dir 폴더] [--yes]          켜 둔 동안 받기 (--yes: 묻지 않고)
      passover daemon [--yes] [--upnp]            계속 받기 (Taildrop 처럼, 믿는 기기는 바로 · --upnp: 공유기에 포트 열어 인터넷에서도)
      passover service install|uninstall          (Linux) 로그인하면 데몬 자동 실행 (systemd)
    기기
      passover list                               주변 기기
      passover pin                                이 기기의 짝짓기 PIN (recv · daemon · 앱이 켜져 있을 때)
      passover pair <기기> <PIN>                  짝짓기 → 서로 묻지 않고 받기 · 클립보드 동기화
      passover untrust <기기>                     짝 끊기
      passover add-peer <주소>                    멀티캐스트가 안 되는 망(Tailscale 등) 기기 추가
    그 밖
      passover memo [list | add "글" | get <이름> | rm <이름> | token <GitHub 토큰>]
      passover config [name|dir|port|auto-accept|lang <값>]
      passover web                                인터넷 너머로 보내는 웹 주소
    """ : $$"""
    PassOver {{Settings.Version}} — send and receive anywhere (Windows · Linux · macOS)

    Send
      passover send <files...> [--to device]      send files (device: name, IP or Tailscale name)
      passover text "<text>" [--to device]        send text or a link
      passover clip [--to device]                 send your clipboard text
      passover link <files...> [--text "t"] [--minutes 60]
                                                  share by QR / link (receiver only needs a browser)
    Receive
      passover recv [--dir folder] [--yes]        receive while running (--yes: don't ask)
      passover daemon [--yes] [--upnp]            keep receiving (like Taildrop; paired devices go straight in; --upnp: open the port on the router)
      passover service install|uninstall          (Linux) run the daemon at login (systemd)
    Devices
      passover list                               nearby devices
      passover pin                                this device's pairing PIN (needs recv / daemon / app running)
      passover pair <device> <PIN>                pair: receive without asking, clipboard sync
      passover untrust <device>                   unpair
      passover add-peer <address>                 add a device on a network without multicast (Tailscale etc.)
    Other
      passover memo [list | add "text" | get <name> | rm <name> | token <GitHub token>]
      passover config [name|dir|port|auto-accept|lang <value>]
      passover web                                web address for sending over the internet
    """);
}

// ── 이 기기에서 이미 켜진 노드(데몬 · PC 앱) ──
async Task<JsonNode> Local(string path)
{
    using var h = new HttpClient { Timeout = TimeSpan.FromSeconds(2) };
    for (int p = S.Port; p < S.Port + 3; p++)
        try { return JsonNode.Parse(await h.GetStringAsync($"http://127.0.0.1:{p}{path}")); } catch { }
    return null;
}
async Task Reload() => await Local("/api/local/reload");

async Task<List<Peer>> Discover(double seconds = 2.5)
{
    if (await Local("/api/local/peers") is JsonArray arr && arr.Count > 0)
        return arr.OfType<JsonObject>().Select(o => new Peer { Id = (string)o["id"], Name = (string)o["name"], Os = (string)o["os"], Addr = (string)o["addr"], Port = (int?)o["port"] ?? Settings.DefaultPort, Manual = (bool?)o["manual"] == true }).ToList();
    var d = new Discovery(S);
    d.Start(S.Port);
    await Task.Delay(TimeSpan.FromSeconds(seconds));
    var list = d.Peers; d.Dispose();
    // 짝지은 기기는 마지막 주소로도
    foreach (var t in S.Trusted.Where(t => t.Addr != null && list.All(p => p.Id != t.Id)))
        try { var info = await Client.Info(Net.ToBaseUrl(t.Addr), TimeSpan.FromSeconds(2)); if ((string)info["id"] == t.Id) { var u = new Uri(Net.ToBaseUrl(t.Addr)); list.Add(new Peer { Id = t.Id, Name = t.Name, Addr = u.Host, Port = u.Port, Manual = true }); } } catch { }
    return list;
}

async Task<(string url, string id, string name)> Target(string to)
{
    string addrErr = null;
    if (to != null && (to.Contains('.') || to.Contains(':')) && !to.Contains(' '))
    {
        // 주소처럼 보이면 바로 (이름에 점이 있는 기기면 아래 목록에서 다시)
        try { string u = Net.ToBaseUrl(to); var info = await Client.Info(u, TimeSpan.FromSeconds(5)); return (u, (string)info["id"], (string)info["name"]); }
        catch (Exception e) { addrErr = L($"{to} 에 연결할 수 없습니다 ({e.Message}). 받는 쪽에 PassOver 가 켜져 있는지, 방화벽이 막지 않는지 확인하세요.", $"Cannot reach {to} ({e.Message}). Check PassOver is running there and no firewall blocks it."); }
    }
    Console.Error.WriteLine(L("주변 기기를 찾는 중…", "Looking for nearby devices…"));
    var peers = await Discover();
    if (to != null)
    {
        var m = peers.Where(p => p.Id == to || p.Name.Equals(to, StringComparison.OrdinalIgnoreCase)).ToList();
        if (m.Count == 0) m = peers.Where(p => p.Name.StartsWith(to, StringComparison.OrdinalIgnoreCase) || p.Name.Contains(to, StringComparison.OrdinalIgnoreCase)).ToList();
        if (m.Count == 1) return (m[0].BaseUrl, m[0].Id, m[0].Name);
        if (m.Count > 1) peers = m; else throw new InvalidOperationException(addrErr ?? L($"'{to}' 기기를 찾지 못했습니다. 같은 망인지, 받는 쪽에 PassOver 가 켜져 있는지 확인하세요. (다른 망이면 주소로: --to 100.x.y.z)", $"Device '{to}' not found. Check it's on the same network and PassOver is running there (other networks: --to 100.x.y.z)."));
    }
    if (peers.Count == 0) throw new InvalidOperationException(L("주변에 PassOver 기기가 없습니다. --to 로 주소를 직접 적거나, 브라우저로 받으려면 'passover link' 를 쓰세요.", "No PassOver devices nearby. Use --to <address>, or 'passover link' to share with a browser."));
    if (peers.Count == 1) return (peers[0].BaseUrl, peers[0].Id, peers[0].Name);
    if (Console.IsInputRedirected) throw new InvalidOperationException(L("기기가 여럿입니다. --to 로 고르세요: ", "Several devices; pick one with --to: ") + string.Join(", ", peers.Select(p => p.Name)));
    for (int i = 0; i < peers.Count; i++) Console.WriteLine($"  {i + 1}) {peers[i].Name}  ({peers[i].Addr}, {peers[i].Os})");
    Console.Write(L("번호: ", "Number: "));
    if (!int.TryParse(Console.ReadLine(), out int n) || n < 1 || n > peers.Count) throw new OperationCanceledException(L("취소했습니다", "Cancelled"));
    return (peers[n - 1].BaseUrl, peers[n - 1].Id, peers[n - 1].Name);
}

async Task<int> Send()
{
    string to = Opt("--to");
    var files = new List<string>(); var names = new List<string>();
    foreach (var a in argv)
    {
        if (Directory.Exists(a))
        {
            // 폴더째: 받는 쪽에 "폴더/하위/파일" 로 알려 같은 구조로 저장
            string root = Path.GetFullPath(a).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar), top = Path.GetFileName(root);
            foreach (var f in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories).Take(5000)) { files.Add(f); names.Add((top + "/" + Path.GetRelativePath(root, f)).Replace('\\', '/')); }
        }
        else if (File.Exists(a)) { files.Add(Path.GetFullPath(a)); names.Add(Path.GetFileName(a)); }
        else throw new FileNotFoundException(L("파일이 없습니다: ", "No such file: ") + a);
    }
    if (files.Count == 0) throw new ArgumentException(L("보낼 파일을 적으세요", "Give files to send"));
    var (url, id, name) = await Target(to);
    Console.WriteLine(L($"→ {name} 로 {files.Count}개 ({Net.NiceSize(files.Sum(f => new FileInfo(f).Length))})", $"→ {name}: {files.Count} file(s) ({Net.NiceSize(files.Sum(f => new FileInfo(f).Length))})"));
    var sw = Stopwatch.StartNew();
    await Client.SendFiles(S, url, id, files, (d, t, what) => Bar(d, t, what, sw), names: names);
    Console.WriteLine();
    Console.WriteLine(L($"✓ 보냈습니다 ({sw.Elapsed.TotalSeconds:0.0}초)", $"✓ Sent ({sw.Elapsed.TotalSeconds:0.0}s)"));
    return 0;
}

void Bar(long d, long t, string what, Stopwatch sw)
{
    if (Console.IsOutputRedirected) return;
    double f = t == 0 ? 1 : (double)d / t; int w = 24, n = (int)(f * w);
    double speed = sw.Elapsed.TotalSeconds > 0.3 ? d / sw.Elapsed.TotalSeconds : 0;
    string line = $"\r[{new string('█', n)}{new string('░', w - n)}] {f * 100,5:0.0}%  {Net.NiceSize(d)}/{Net.NiceSize(t)}  {Net.NiceSize((long)speed)}/s  {what}";
    int max = Math.Max(20, (Console.IsOutputRedirected ? 100 : Console.WindowWidth) - 1);
    Console.Write(line.Length > max ? line[..max] : line.PadRight(max));
}

async Task<int> SendText(bool clip)
{
    string to = Opt("--to");
    string text = clip ? Clipboard.Get() : string.Join(' ', argv);
    if (!clip && text.Length == 0 && Console.IsInputRedirected) text = await Console.In.ReadToEndAsync();
    if (string.IsNullOrEmpty(text)) throw new ArgumentException(clip ? L("클립보드에 텍스트가 없습니다", "Clipboard has no text") : L("보낼 글을 적으세요", "Give some text"));
    var (url, id, name) = await Target(to);
    await Client.SendText(S, url, id, text, clip);
    Console.WriteLine(L($"✓ {name} 로 보냈습니다", $"✓ Sent to {name}"));
    return 0;
}

async Task<int> Recv(bool daemon)
{
    string dir = Opt("--dir"); if (dir != null) S.SaveDir = Path.GetFullPath(dir);
    bool yes = Flag("--yes", "-y");
    if (yes) S.AutoAccept = true;
    if (Flag("--upnp")) { S.Upnp = true; S.Save(); }   // 공유기에 포트 열기 (끄기: passover config upnp off)
    using var node = new Node(S);
    node.Upnp.Changed += () => { if (node.Upnp.Status.Length > 0) Console.WriteLine("  UPnP · " + node.Upnp.Status); };
    var gate = new SemaphoreSlim(1, 1);
    node.Ask = daemon || Console.IsInputRedirected ? null : async inc =>
    {
        await gate.WaitAsync();
        try
        {
            Console.WriteLine();
            Console.WriteLine(L($"? {inc.FromName} 가 {inc.Files.Count}개 ({Net.NiceSize(inc.Total)})를 보내려 합니다:", $"? {inc.FromName} wants to send {inc.Files.Count} file(s) ({Net.NiceSize(inc.Total)}):"));
            foreach (var f in inc.Files.Take(8)) Console.WriteLine($"    {f.Name}  {Net.NiceSize(f.Size)}");
            if (inc.Files.Count > 8) Console.WriteLine($"    … +{inc.Files.Count - 8}");
            Console.Write(L("  받을까요? [y/N] ", "  Accept? [y/N] "));
            var t = Task.Run(Console.ReadLine);
            var ans = await Task.WhenAny(t, Task.Delay(85000)) == t ? t.Result : null;
            return ans != null && (ans.Trim().ToLowerInvariant() is "y" or "yes" or "ㅇ" or "네" or "예");
        }
        finally { gate.Release(); }
    };
    var seen = new HashSet<string>();
    node.InChanged += inc =>
    {
        if (inc.State == XferState.Done && seen.Add(inc.Token))
        {
            Console.WriteLine(L($"✓ {inc.FromName} 에서 받음: ", $"✓ From {inc.FromName}: ") + string.Join(", ", inc.Files.Select(f => f.SavedPath)));
            node.Forget(inc);
        }
        else if (inc.State == XferState.Rejected && seen.Add(inc.Token)) Console.WriteLine(L($"✗ {inc.FromName} 의 파일을 거절했습니다", $"✗ Declined files from {inc.FromName}"));
    };
    node.TextReceived += m =>
    {
        Console.WriteLine(L($"✉ {m.FromName}: ", $"✉ {m.FromName}: ") + m.Text);
        if (m.Clip && Clipboard.Set(m.Text)) Console.WriteLine(L("  (클립보드에 넣었습니다)", "  (copied to clipboard)"));
    };
    node.Paired += t => Console.WriteLine(L($"🔗 {t.Name} 와 짝지었습니다", $"🔗 Paired with {t.Name}"));
    node.Log += m => { if (daemon) Console.WriteLine(m); };
    node.Start();
    Console.WriteLine(L($"받는 중 · {S.Name} · 저장: {S.SaveDir}", $"Receiving · {S.Name} · saving to {S.SaveDir}"));
    Console.WriteLine(L("  브라우저에서 보내기: ", "  Send from a browser: ") + string.Join("  ", node.Urls()));
    if (daemon) Console.WriteLine(S.AutoAccept ? L("  모든 기기에서 묻지 않고 받습니다", "  Accepting from everyone") : L("  짝지은 기기에서만 받습니다 (다른 기기 · 브라우저는 거절). 모두 받으려면 --yes", "  Accepting from paired devices only (others are declined). Use --yes to accept all"));
    else Console.WriteLine(L("  끝내려면 Ctrl+C", "  Ctrl+C to stop"));
    var quit = new TaskCompletionSource();
    Console.CancelKeyPress += (s, e) => { e.Cancel = true; quit.TrySetResult(); };
    AppDomain.CurrentDomain.ProcessExit += (s, e) => quit.TrySetResult();
    using var sig = System.Runtime.InteropServices.PosixSignalRegistration.Create(System.Runtime.InteropServices.PosixSignal.SIGTERM, c => { c.Cancel = true; quit.TrySetResult(); });
    await quit.Task;
    return 0;
}

async Task<int> Link()
{
    string text = Opt("--text");
    int minutes = int.TryParse(Opt("--minutes"), out var mm) ? Math.Clamp(mm, 1, 24 * 60) : 60;
    var files = argv.Select(a => File.Exists(a) ? Path.GetFullPath(a) : throw new FileNotFoundException(L("파일이 없습니다: ", "No such file: ") + a)).ToList();
    if (files.Count == 0 && text == null) throw new ArgumentException(L("공유할 파일이나 --text 를 적으세요", "Give files or --text"));
    using var node = new Node(S);
    node.Start();
    var sh = node.CreateShare(files, text, TimeSpan.FromMinutes(minutes));
    string url = node.MainUrl("/s/" + sh.Token);
    PrintQr(url);
    Console.WriteLine(url);
    foreach (var u in node.Urls("/s/" + sh.Token).Skip(1)) Console.WriteLine("  " + u);
    Console.WriteLine(L($"같은 Wi-Fi 의 기기에서 QR 을 찍거나 주소를 여세요. {minutes}분 뒤 또는 Ctrl+C 로 끝납니다.", $"Scan the QR or open the address on a device on the same Wi-Fi. Ends in {minutes} min or with Ctrl+C."));
    var quit = new TaskCompletionSource();
    Console.CancelKeyPress += (s, e) => { e.Cancel = true; quit.TrySetResult(); };
    int last = 0;
    while (!quit.Task.IsCompleted && DateTime.Now < sh.Expires)
    {
        await Task.WhenAny(quit.Task, Task.Delay(1000));
        if (sh.Downloads != last) { last = sh.Downloads; Console.WriteLine(L($"  ↓ 내려받기 {last}회", $"  ↓ {last} download(s)")); }
    }
    return 0;
}

void PrintQr(string text)
{
    using var gen = new QRCodeGenerator();
    var m = gen.CreateQrCode(text, QRCodeGenerator.ECCLevel.L).ModuleMatrix;
    int n = m.Count; bool D(int y, int x) => y >= 0 && y < n && x >= 0 && x < n && m[y][x];
    var sb = new StringBuilder();
    const string W = "\x1b[97m", B = "\x1b[30m", BW = "\x1b[107m", BB = "\x1b[40m", R = "\x1b[0m";
    for (int y = -1; y < n + 1; y += 2)
    {
        bool? ft = null, fb = null;
        for (int x = -1; x < n + 1; x++)
        {
            bool top = D(y, x), bot = D(y + 1, x);
            if (ft != top) { sb.Append(top ? B : W); ft = top; }
            if (fb != bot) { sb.Append(bot ? BB : BW); fb = bot; }
            sb.Append('▀');
        }
        sb.Append(R).Append('\n');
    }
    Console.Write(sb.ToString());
}

async Task<int> List()
{
    Console.Error.WriteLine(L("찾는 중…", "Searching…"));
    var peers = await Discover(3);
    if (peers.Count == 0) { Console.WriteLine(L("주변에 PassOver 기기가 없습니다", "No PassOver devices nearby")); return 0; }
    foreach (var p in peers)
        Console.WriteLine($"  {p.Name,-24} {p.Addr + ":" + p.Port,-24} {p.Os,-8} {(S.Trusted.Any(t => t.Id == p.Id) ? L("짝지음", "paired") : "")}{(p.Manual ? L(" · 직접 추가", " · manual") : "")}");
    return 0;
}

async Task<int> Pin()
{
    var o = await Local("/api/local/pin" + (Flag("--new") ? "?renew=1" : ""));
    if (o == null) throw new InvalidOperationException(L("이 기기에서 PassOver 가 받는 중이 아닙니다. 먼저 'passover recv' 나 'passover daemon' 을 켜세요.", "PassOver isn't receiving on this device. Start 'passover recv' or 'passover daemon' first."));
    Console.WriteLine(L($"PIN: {o["pin"]}   (10분 동안 · 다른 기기에서: passover pair {o["name"]} {o["pin"]})", $"PIN: {o["pin"]}   (valid 10 min · on the other device: passover pair {o["name"]} {o["pin"]})"));
    return 0;
}

async Task<int> Pair()
{
    if (argv.Count < 2) throw new ArgumentException(L("사용법: passover pair <기기> <PIN>", "Usage: passover pair <device> <PIN>"));
    var (url, id, name) = await Target(argv[0]);
    var tp = await Client.Pair(S, url, argv[1]);
    await Reload();
    Console.WriteLine(L($"✓ {tp.Name} 와 짝지었습니다. 이제 서로 묻지 않고 받습니다.", $"✓ Paired with {tp.Name}. You can now send to each other without asking."));
    return 0;
}

int Untrust()
{
    string who = argv.FirstOrDefault() ?? throw new ArgumentException(L("기기 이름을 적으세요", "Give a device name"));
    int n = S.Trusted.RemoveAll(t => t.Id == who || t.Name.Equals(who, StringComparison.OrdinalIgnoreCase));
    S.Save(); _ = Reload();
    Console.WriteLine(n > 0 ? L("짝을 끊었습니다", "Unpaired") : L("그런 짝이 없습니다", "No such paired device"));
    return n > 0 ? 0 : 1;
}

async Task<int> Memo()
{
    string sub = argv.FirstOrDefault() ?? "list";
    if (sub == "token")
    {
        S.GistToken = argv.ElementAtOrDefault(1) ?? ""; S.Save();
        Console.WriteLine(S.GistToken.Length > 0 ? L("GitHub 토큰을 저장했습니다 (gist 권한만 있으면 됩니다)", "Saved the GitHub token (needs only the gist scope)") : L("토큰을 지웠습니다", "Token removed"));
        return 0;
    }
    if (string.IsNullOrEmpty(S.GistToken)) throw new InvalidOperationException(L("먼저 GitHub 토큰을 넣으세요: passover memo token <토큰>  (github.com/settings/tokens 에서 gist 권한으로 만들기)", "Set a GitHub token first: passover memo token <token>  (create one with the gist scope at github.com/settings/tokens)"));
    var g = new Gist(S.GistToken);
    switch (sub)
    {
        case "list":
            var l = await g.List();
            if (l.Count == 0) Console.WriteLine(L("메모가 없습니다", "No memos"));
            foreach (var m in l) Console.WriteLine($"  {m.Name,-28} {m.Text.Replace('\n', ' ')[..Math.Min(60, m.Text.Replace('\n', ' ').Length)]}");
            return 0;
        case "add":
            string text = string.Join(' ', argv.Skip(1));
            if (text.Length == 0) text = Console.IsInputRedirected ? await Console.In.ReadToEndAsync() : Clipboard.Get();
            if (string.IsNullOrWhiteSpace(text)) throw new ArgumentException(L("메모할 글을 적으세요", "Give the memo text"));
            Console.WriteLine(L("저장했습니다: ", "Saved: ") + await g.Save(null, text)); return 0;
        case "get":
            var memo = (await g.List()).FirstOrDefault(x => x.Name == argv.ElementAtOrDefault(1) || x.Name.StartsWith(argv.ElementAtOrDefault(1) ?? "\0"));
            if (memo == null) throw new FileNotFoundException(L("그런 메모가 없습니다", "No such memo"));
            Console.WriteLine(memo.Text); return 0;
        case "rm":
            await g.Delete(argv.ElementAtOrDefault(1) ?? throw new ArgumentException(L("지울 메모 이름", "Memo name"))); Console.WriteLine(L("지웠습니다", "Deleted")); return 0;
        case "url": Console.WriteLine(await g.Url()); return 0;
    }
    throw new ArgumentException(L("모르는 memo 명령: ", "Unknown memo command: ") + sub);
}

int Config()
{
    if (argv.Count == 0)
    {
        Console.WriteLine($"name         {S.Name}\nid           {S.Id}\ndir          {S.SaveDir}\nport         {S.Port}\nauto-accept  {S.AutoAccept}\nclip-sync    {S.ClipSync}\nlang         {S.Lang}\npaired       {string.Join(", ", S.Trusted.Select(t => t.Name))}\npeers        {string.Join(", ", S.ManualPeers)}\nconfig       {Settings.Dir}");
        return 0;
    }
    string k = argv[0], v = argv.ElementAtOrDefault(1) ?? throw new ArgumentException(L("값을 적으세요", "Give a value"));
    switch (k)
    {
        case "name": S.Name = v; break;
        case "dir": S.SaveDir = Path.GetFullPath(v); break;
        case "port": S.Port = int.Parse(v); break;
        case "upnp": S.Upnp = v is "true" or "on" or "1" or "yes"; if (!S.Upnp) Upnp.RemoveAsync(S, CancellationToken.None).Wait(TimeSpan.FromSeconds(10)); break;
        case "auto-accept": S.AutoAccept = v is "true" or "on" or "1" or "yes"; break;
        case "clip-sync": S.ClipSync = v is "true" or "on" or "1" or "yes"; break;
        case "lang": S.Lang = v; break;
        default: throw new ArgumentException(L("모르는 설정: ", "Unknown setting: ") + k);
    }
    S.Save(); _ = Reload();
    Console.WriteLine("✓ " + k + " = " + v);
    return 0;
}

int Service()
{
    string sub = argv.FirstOrDefault() ?? "status";
    if (!OperatingSystem.IsLinux()) { Console.WriteLine(L("서비스 등록은 Linux(systemd) 용입니다. Windows 는 PassOver 앱의 '시작할 때 켜기'를 쓰세요.", "Service setup is for Linux (systemd). On Windows use the PassOver app's 'start with Windows'.")); return 1; }
    string unitDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config", "systemd", "user");
    string unit = Path.Combine(unitDir, "passover.service"), oldUnit = Path.Combine(unitDir, "sharenow.service");
    string exe = Environment.ProcessPath;
    int Run(string a) { try { var p = Process.Start(new ProcessStartInfo("systemctl", "--user " + a) { UseShellExecute = false }); p.WaitForExit(); return p.ExitCode; } catch (Exception e) { Err(e.Message); return 1; } }
    void DropOld() { if (!File.Exists(oldUnit)) return; Run("disable --now sharenow.service"); try { File.Delete(oldUnit); } catch { } }   // 옛 이름으로 등록한 서비스
    if (sub == "install")
    {
        Directory.CreateDirectory(unitDir); DropOld();
        File.WriteAllText(unit, $"[Unit]\nDescription=PassOver receiver\nAfter=network-online.target\n\n[Service]\nExecStart=\"{exe}\" daemon{(Flag("--yes") ? " --yes" : "")}\nRestart=on-failure\nRestartSec=5\n\n[Install]\nWantedBy=default.target\n");
        Run("daemon-reload"); int rc = Run("enable --now passover.service");
        Console.WriteLine(rc == 0 ? L("✓ 등록했습니다. 로그아웃해도 계속 받으려면: loginctl enable-linger $USER", "✓ Installed. To keep receiving after logout: loginctl enable-linger $USER") : L("systemctl 실행에 실패했습니다", "systemctl failed"));
        return rc;
    }
    if (sub == "uninstall") { DropOld(); Run("disable --now passover.service"); try { File.Delete(unit); } catch { } Run("daemon-reload"); Console.WriteLine(L("✓ 지웠습니다", "✓ Removed")); return 0; }
    return Run("status " + (File.Exists(unit) || !File.Exists(oldUnit) ? "passover" : "sharenow") + ".service");
}

static class Clipboard
{
    static string Run(string file, string args, string input = null)
    {
        try
        {
            var p = Process.Start(new ProcessStartInfo(file, args) { RedirectStandardInput = input != null, RedirectStandardOutput = input == null, UseShellExecute = false, StandardOutputEncoding = input == null ? Encoding.UTF8 : null });
            if (input != null) { p.StandardInput.Write(input); p.StandardInput.Close(); p.WaitForExit(3000); return p.ExitCode == 0 ? "" : null; }
            string o = p.StandardOutput.ReadToEnd(); p.WaitForExit(3000); return p.ExitCode == 0 ? o : null;
        }
        catch { return null; }
    }
    static bool Has(string f) => (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator).Any(d => File.Exists(Path.Combine(d, f)));
    public static string Get()
    {
        if (OperatingSystem.IsWindows()) return Run("powershell", "-NoProfile -Command \"[Console]::OutputEncoding=[Text.Encoding]::UTF8; Get-Clipboard -Raw\"")?.TrimEnd('\r', '\n') ?? "";
        if (OperatingSystem.IsMacOS()) return Run("pbpaste", "") ?? "";
        if (Environment.GetEnvironmentVariable("WAYLAND_DISPLAY") != null && Has("wl-paste")) return Run("wl-paste", "--no-newline") ?? "";
        if (Has("xclip")) return Run("xclip", "-selection clipboard -o") ?? "";
        if (Has("xsel")) return Run("xsel", "-b -o") ?? "";
        return "";
    }
    public static bool Set(string t)
    {
        if (OperatingSystem.IsWindows()) return Run("powershell", "-NoProfile -Command \"$input | Out-String | ForEach-Object { Set-Clipboard -Value $_.TrimEnd() }\"", t) != null;
        if (OperatingSystem.IsMacOS()) return Run("pbcopy", "", t) != null;
        if (Environment.GetEnvironmentVariable("WAYLAND_DISPLAY") != null && Has("wl-copy")) return Run("wl-copy", "", t) != null;
        if (Has("xclip")) return Run("xclip", "-selection clipboard", t) != null;
        if (Has("xsel")) return Run("xsel", "-b -i", t) != null;
        return false;
    }
}
