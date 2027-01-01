// 명령줄 passover 의 본문. 따로 쓰는 프로그램(cli/)과 리눅스 앱(linux/)이 같이 씀
using System.Diagnostics;
using System.Text;
using System.Text.Json.Nodes;
using QRCoder;
using ShareNow;

namespace ShareNow;

public static class PassCli
{
    /// <summary>리눅스 앱: 앱에서 고른 언어 · 자동 실행에 적을 실행 파일 (AppImage 는 안쪽 경로가 매번 바뀜) · 앱에만 있는 명령의 도움말</summary>
    public static string Lang, SelfPath, More;
    public static async Task<int> Run(string[] args)
    {
Console.OutputEncoding = Encoding.UTF8;
var S = Settings.Load(); if (Lang != null) S.Lang = Lang;
bool KO = S.Lang == "ko" || (S.Lang != "en" && ((Environment.GetEnvironmentVariable("LANG") ?? "").StartsWith("ko") || System.Globalization.CultureInfo.CurrentUICulture.Name.StartsWith("ko") || OperatingSystem.IsWindows() && System.Globalization.CultureInfo.InstalledUICulture.Name.StartsWith("ko")));
string L(string ko, string en) => KO ? ko : en;
Net.En = !KO;
void Err(string m) { Console.Error.WriteLine("✗ " + m); }

var argv = args.ToList();
string Opt(string name) { int i = argv.IndexOf(name); if (i < 0 || i + 1 >= argv.Count) return null; string v = argv[i + 1]; argv.RemoveRange(i, 2); return v; }
bool Flag(params string[] names) { bool f = false; foreach (var n in names) while (argv.Remove(n)) f = true; return f; }

if (argv.Count == 0 || Flag("-h", "--help", "help")) { Help(); return 0; }
if (Flag("-v", "--version", "version")) { Console.WriteLine("passover " + Settings.Version); return 0; }
string cmd = argv[0]; argv.RemoveAt(0);
LookAtPairs();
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
        case "recall": return await Recall();
        case "kept": return await Kept();
        case "rule": case "rules": return await Rule();
        case "folder": case "folders": return await Folder();
        case "config": return Config();
        case "service": return Service();
        case "web": Console.WriteLine("https://kgy9948.github.io/PassOver/app/"); return 0;
        default: Err(L("모르는 명령: ", "Unknown command: ") + cmd); Help(); return 2;
    }
}
catch (Exception ex) { Err(Client.Why(ex)); return 1; }

// 1.11.2 보안 고침 뒤 한 번: 짝지은 기기를 살펴보라고 알림
void LookAtPairs()
{
    string f = Path.Combine(Settings.Dir, "pairs-checked"); if (S.PairsLooked || S.Trusted.Count == 0 || File.Exists(f)) return;
    Console.Error.WriteLine(L("! 보안 업데이트: 짝지은 기기를 한 번 확인하세요. 모르는 것은 끊으세요 (passover untrust <이름>).", "! Security update: please look through your paired devices once. Unpair any you don't know (passover untrust <name>)."));
    foreach (var t in S.Trusted) Console.Error.WriteLine($"    {t.Name}  ({t.Id}){(Settings.PairedFromHere(t) ? L("  ← 이 기기 안에서 짝지은 것입니다. 직접 하지 않았다면 끊으세요", "  ← paired from inside this device; unpair it unless you did that yourself") : "")}");
    try { File.WriteAllText(f, Settings.Version); } catch { }
}

void Help()
{
    Console.WriteLine((KO ? $$"""
    PassOver {{Settings.Version}} — 어디서나 보내고 받기 (Windows · Linux · macOS)

    보내기
      passover send <파일...> [--to 기기]          파일 보내기 (기기: 이름 · IP · Tailscale 이름)
          [--title "이름"] [--note "메모"]         묶음 이름 · 메모를 붙임
          [--wait]                                 짝지은 기기가 켜질 때까지 기다렸다 보냄
          [--new]                                  상대에게 이미 똑같이 있는 파일은 빼고 보냄 (짝지은 기기)
          [--leave-with 기기2]                     꺼져 있는 --to 기기 대신 켜져 있는 기기2 에 맡김 (켜지면 전해 줌)
      passover recall [--yes]                      마지막에 보낸 것 거두기 (상대가 아직 열지 않은 파일만, 하루 안에)
      passover text "<글>" [--to 기기]            글 · 링크 보내기
      passover clip [--to 기기]                   내 클립보드(텍스트)를 보내기
      passover link <파일...> [--text "글"] [--minutes 60]
                                                  QR · 링크로 공유 (받는 쪽은 브라우저만)
    받기
      passover recv [--dir 폴더] [--yes]          켜 둔 동안 받기 (--yes: 묻지 않고)
      passover daemon [--yes] [--upnp]            계속 받기 (Taildrop 처럼, 믿는 기기는 바로 · --upnp: 공유기에 포트 열어 인터넷에서도)
      passover service install|uninstall          (Linux) 로그인하면 데몬 자동 실행 (systemd)
      passover kept [list | throw <번호>]         이 기기가 맡아 둔 것 (맡아 주려면: passover config keep on)
      passover rule [list | add --dir 폴더 | rm <번호>]   받을 자리 규칙 (add: --kind image|video|audio|doc|zip|app
                                                   --from 기기 --has "이름에 든 말" --name "{년}/{날짜} {이름}")
    기기
      passover list                               주변 기기
      passover pin                                이 기기의 짝짓기 PIN (recv · daemon · 앱이 켜져 있을 때)
      passover pair <기기> <PIN>                  짝짓기 → 서로 묻지 않고 받기 · 클립보드 동기화
      passover untrust <기기>                     짝 끊기
      passover add-peer <주소>                    멀티캐스트가 안 되는 망(Tailscale 등) 기기 추가
    폴더 짝 (PC · 명령줄끼리)
      passover folder [list]                       맞추는 폴더와 청해 온 것
      passover folder add <폴더> --to 기기         청하기 (상대: passover folder accept <번호> <폴더>)
      passover folder look <번호>                  무엇이 바뀌는지 보기만
      passover folder sync <번호> [--delete] [--yes]  맞추기 (--delete: 지운 것도 따라, 보관함으로 옮김)
      passover folder rm <번호>                    짝 끊기 (파일은 그대로)
    그 밖
      passover memo [list | add "글" | get <이름> | rm <이름> | token <GitHub 토큰>]
      passover config [name|dir|port|auto-accept|recall|hidden|keep|new|delta|lang <값>]
      passover web                                인터넷 너머로 보내는 웹 주소
    """ : $$"""
    PassOver {{Settings.Version}} — send and receive anywhere (Windows · Linux · macOS)

    Send
      passover send <files...> [--to device]      send files (device: name, IP or Tailscale name)
          [--title "name"] [--note "note"]         give the bundle a name and a note
          [--wait]                                 wait until a paired device comes on, then send
          [--new]                                  leave out files the other side already has (paired devices)
          [--leave-with device2]                   leave it with device2, which hands it over when --to comes on
      passover recall [--yes]                      take back what you sent last (only files not opened yet, within a day)
      passover text "<text>" [--to device]        send text or a link
      passover clip [--to device]                 send your clipboard text
      passover link <files...> [--text "t"] [--minutes 60]
                                                  share by QR / link (receiver only needs a browser)
    Receive
      passover recv [--dir folder] [--yes]        receive while running (--yes: don't ask)
      passover daemon [--yes] [--upnp]            keep receiving (like Taildrop; paired devices go straight in; --upnp: open the port on the router)
      passover service install|uninstall          (Linux) run the daemon at login (systemd)
      passover kept [list | throw <number>]       what this device keeps for others (to do so: passover config keep on)
      passover rule [list | add --dir folder | rm <number>]   where things go (add: --kind image|video|audio|doc|zip|app
                                                   --from device --has "text in the name" --name "{year}/{date} {name}")
    Devices
      passover list                               nearby devices
      passover pin                                this device's pairing PIN (needs recv / daemon / app running)
      passover pair <device> <PIN>                pair: receive without asking, clipboard sync
      passover untrust <device>                   unpair
      passover add-peer <address>                 add a device on a network without multicast (Tailscale etc.)
    Folder pairs (between PCs and the command line)
      passover folder [list]                       paired folders and requests
      passover folder add <folder> --to device     ask (there: passover folder accept <number> <folder>)
      passover folder look <number>                only show what would change
      passover folder sync <number> [--delete] [--yes]  match (--delete: follow deletions too, into the bin)
      passover folder rm <number>                  unpair (files stay)
    Other
      passover memo [list | add "text" | get <name> | rm <name> | token <GitHub token>]
      passover config [name|dir|port|auto-accept|recall|hidden|keep|new|delta|lang <value>]
      passover web                                web address for sending over the internet
    """) + (More != null ? "\n" + More : ""));
}

// ── 이 기기에서 이미 켜진 노드(데몬 · PC 앱) ──
async Task<JsonNode> Local(string path)
{
    using var h = new HttpClient { Timeout = TimeSpan.FromSeconds(2) }; if (Guard.LocalKey(Settings.Dir) is { } key) h.DefaultRequestHeaders.Add(Guard.LocalHeader, key);
    for (int p = S.Port; p < S.Port + 3; p++)
        if (Net.Listening(p)) try { return JsonNode.Parse(await h.GetStringAsync($"http://127.0.0.1:{p}{path}")); } catch { }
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
        try { var info = await Client.Info(Net.ToBaseUrl(t.Addr), TimeSpan.FromSeconds(2), S); if ((string)info["id"] == t.Id) { var u = new Uri(Net.ToBaseUrl(t.Addr)); list.Add(new Peer { Id = t.Id, Name = t.Name, Addr = u.Host, Port = u.Port, Manual = true }); } } catch { }
    return list;
}

async Task<(string url, string id, string name)> Target(string to)
{
    string addrErr = null;
    if (to != null && (to.Contains('.') || to.Contains(':')) && !to.Contains(' '))
    {
        // 주소처럼 보이면 바로 (이름에 점이 있는 기기면 아래 목록에서 다시)
        try { string u = Net.ToBaseUrl(to); var info = await Client.Info(u, TimeSpan.FromSeconds(5), S); string iid = (string)info["id"]; return (u, iid, S.Trusted.FirstOrDefault(t => t.Id == iid)?.Name ?? Net.OneLine((string)info["name"], 60) ?? to); }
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
    string to = Opt("--to"), title = Net.OneLine(Opt("--title"), 80), note = Net.Clip(Opt("--note"), 1000); bool wait = Flag("--wait"), fresh = Flag("--new", "--skip-same") || S.SkipSame; string keeper = Opt("--leave-with");
    var list = new FolderList(); var files = list.Files; var names = list.Names;
    foreach (var a in argv)
    {
        if (Directory.Exists(a)) list.Add(a);   // 폴더째: 받는 쪽에 "폴더/하위/파일" 로 알려 같은 구조로 저장
        else if (File.Exists(a)) { files.Add(Path.GetFullPath(a)); names.Add(Path.GetFileName(a)); }
        else throw new FileNotFoundException(L("파일이 없습니다: ", "No such file: ") + a);
    }
    if (files.Count == 0) throw new ArgumentException(argv.Count == 0 ? L("보낼 파일을 적으세요", "Give files to send") : L("보낼 파일이 없습니다 (빈 폴더)", "There is no file to send (empty folder)"));
    foreach (var x in list.Links) Console.Error.WriteLine(L("  바로가기라 보내지 않음: ", "  a link, not sent: ") + x);
    foreach (var x in list.Skipped) Err(L("열 수 없어 빠짐: ", "left out, can't be opened: ") + x);
    TrustedPeer last = null; if (keeper != null) last = S.Trusted.FirstOrDefault(x => x.Id == to || x.Name.Equals(to ?? "", StringComparison.OrdinalIgnoreCase)) ?? throw new ArgumentException(L("--to 에 받을 짝지은 기기의 이름을 적으세요: ", "Name the paired device that should receive it with --to: ") + string.Join(", ", S.Trusted.Select(x => x.Name)));
    var (url, id, name) = keeper != null ? await Target(keeper) : wait ? await WaitFor(to, files) : await Target(to); int all = files.Count;
    if (fresh && last == null && S.Trusted.Any(t => t.Id == id))
    {
        Console.Error.WriteLine(L("상대에게 이미 있는 것을 살펴보는 중…", "Looking for what is already there…")); var need = await Client.Missing(S, url, id, files, names);
        if (need == null) Console.Error.WriteLine(L("  상대가 옛 버전이라 알 수 없어 모두 보냅니다", "  The other side has an older version, so everything is sent"));
        else { files = need.Select(i => files[i]).ToList(); names = need.Select(i => names[i]).ToList(); Console.WriteLine(L($"  이미 똑같이 있는 {all - files.Count}개는 뺐습니다", $"  {all - files.Count} already there, left out")); if (files.Count == 0) { Console.WriteLine(L("✓ 보낼 것이 없습니다", "✓ Nothing to send")); return 0; } }
    }
    Console.WriteLine(L($"→ {name} 로 {files.Count}개 ({Net.NiceSize(files.Sum(f => new FileInfo(f).Length))})", $"→ {name}: {files.Count} file(s) ({Net.NiceSize(files.Sum(f => new FileInfo(f).Length))})"));
    var sw = Stopwatch.StartNew();
    var info = new SendInfo { Title = title, Note = note, Dirs = list.Empty, Into = fresh && last == null, For = last };
    using var stop = new CancellationTokenSource(); ConsoleCancelEventHandler onStop = (_, e) => { e.Cancel = true; stop.Cancel(); }; Console.CancelKeyPress += onStop;
    try { await Client.Deliver(S, url, id, files, names, info, (d, t, what) => Bar(d, t, what, sw), m => Console.Error.WriteLine("\n" + m), stop.Token); }
    catch (Exception) when (stop.IsCancellationRequested) { throw new OperationCanceledException(L("취소했습니다", "Cancelled")); }
    finally { Console.CancelKeyPress -= onStop; }
    if (info.Token == null || last == null && !info.Can.Contains("recall")) try { File.Delete(LastPath()); } catch { }   // 옛 버전 · 거두기를 끈 기기로 보냄: 그 전에 보낸 것을 잘못 거두지 않게
    else SaveLast(new JsonObject { ["xid"] = info.Xid, ["t"] = info.Token, ["peer"] = id, ["name"] = name, ["url"] = url, ["keeper"] = last != null, ["title"] = title ?? (files.Count == 1 ? Path.GetFileName(files[0]) : L($"{files.Count}개 파일", $"{files.Count} files")) });
    Console.WriteLine();
    if (list.Empty.Count > 0 && !info.Can.Contains("dirs")) Console.WriteLine(L($"  빈 폴더 {list.Empty.Count}개는 만들지 못했습니다 (상대가 옛 버전)", $"  {list.Empty.Count} empty folder(s) were not created (older version over there)"));
    if (list.Skipped.Count > 0) { Err(L($"{files.Count}개는 보냈지만 {list.Skipped.Count}개는 열 수 없어 빠졌습니다", $"{files.Count} sent, but {list.Skipped.Count} could not be opened and are missing")); return 1; }
    if (last != null) { Console.WriteLine(L($"✓ {name} 에 맡겼습니다. {last.Name} 이(가) 켜지면 전해 줍니다 ({Keeper.Days}일 동안). 도로 물리려면: passover recall", $"✓ Left with {name}. It hands it over when {last.Name} comes on (within {Keeper.Days} days). To take it back: passover recall")); return 0; }
    Console.WriteLine(L($"✓ 보냈습니다 ({sw.Elapsed.TotalSeconds:0.0}초)", $"✓ Sent ({sw.Elapsed.TotalSeconds:0.0}s)"));
    return 0;
}

// 마지막에 보낸 것 (passover recall 용)
string LastPath() => Path.Combine(Settings.Dir, "last-sent.json");
void SaveLast(JsonObject o) { try { File.WriteAllText(LastPath(), o.ToJsonString()); if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(LastPath(), UnixFileMode.UserRead | UnixFileMode.UserWrite); } catch { } }

/// 짝지은 기기가 켜질 때까지 기다림. 원본이 바뀌거나 없어지면 멈춤
async Task<(string url, string id, string name)> WaitFor(string to, List<string> files)
{
    var t = S.Trusted.FirstOrDefault(x => x.Id == to || x.Name.Equals(to ?? "", StringComparison.OrdinalIgnoreCase)) ?? (to == null && S.Trusted.Count == 1 ? S.Trusted[0] : null)
        ?? throw new ArgumentException(L("--wait 는 짝지은 기기에만 됩니다. --to 에 기기 이름을 적으세요: ", "--wait works with paired devices only. Name one with --to: ") + string.Join(", ", S.Trusted.Select(x => x.Name)));
    var w = new WaitItem { PeerId = t.Id, PeerName = t.Name, Files = files.Select(f => { var i = new FileInfo(f); return new WaitItem.F { Path = f, Size = i.Length, M = Ledger.Ms(i.LastWriteTimeUtc) }; }).ToList() };
    using var d = new Discovery(S); d.Start(S.Port); Console.WriteLine(L($"{t.Name} 가 켜지기를 기다립니다. 그만두려면 Ctrl+C", $"Waiting for {t.Name} to come on. Ctrl+C to stop")); bool told = false;
    while (true)
    {
        var (changed, gone) = w.Look();
        if (gone.Count > 0) throw new FileNotFoundException(L("기다리는 사이 원본이 없어졌습니다: ", "The original went away while waiting: ") + gone[0].Path);
        if (changed.Count > 0) throw new InvalidOperationException(L("기다리는 사이 원본이 바뀌었습니다: ", "The original changed while waiting: ") + changed[0].Path);
        if (await Client.FindRoute(S, t.Id, d.Peers.Where(p => p.Id == t.Id).Select(p => p.BaseUrl)) is { } way)
        {
            if (way.proven) return (way.url, t.Id, t.Name);
            if (!told) { told = true; Console.WriteLine(L("그 기기는 1.11.0 보다 옛 버전이라 혼자 보내지 않습니다. --wait 없이 보내세요.", "That device has a version before 1.11.0, so nothing is sent on its own. Send without --wait.")); }
        }
        await Task.Delay(5000);
    }
}

async Task<int> Recall()
{
    bool yes = Flag("--yes", "-y"); JsonObject o = null; try { o = JsonNode.Parse(File.ReadAllText(LastPath())) as JsonObject; } catch { }
    if (o == null) throw new InvalidOperationException(L("거둘 것이 없습니다. 이 명령줄로 보낸 마지막 묶음만 거둘 수 있습니다.", "Nothing to take back. Only the last bundle sent from this command line can be taken back."));
    string id = (string)o["peer"], url = (await Client.FindRoute(S, id, new[] { (string)o["url"] }))?.url ?? (S.Trusted.Any(t => t.Id == id) ? null : (string)o["url"]);
    if (url == null) throw new InvalidOperationException(L("상대 기기에 닿지 않습니다. 켜져 있어야 거둘 수 있습니다.", "The other device can't be reached. It has to be on to take files back."));
    if ((bool?)o["keeper"] == true)
    {
        string st = await Client.TakeKept(S, url, id, (string)o["xid"]); Console.WriteLine(st == "back" ? L("✓ 맡긴 것을 도로 물렸습니다", "✓ Taken back from the keeper") : st == "sent" ? L("이미 전해 주어 물릴 수 없습니다", "It was already handed over") : L("맡아 둔 것이 없습니다 (이미 전해 주었거나 지움)", "Nothing is kept there (already handed over, or deleted)"));
        if (st == "back") try { File.Delete(LastPath()); } catch { } return st == "back" ? 0 : 1;
    }
    var r = await Client.Recall(S, url, id, (string)o["xid"], (string)o["t"], false); Console.WriteLine($"{o["title"]} → {o["name"]}");
    if (r.Off) { Console.WriteLine(L("상대 기기에서 거두기를 꺼 두었습니다", "Taking back is switched off on the other device")); return 1; }
    if (r.Late) { Console.WriteLine(L("보낸 지 하루가 지나 거둘 수 없습니다", "More than a day has passed")); return 1; }
    Console.WriteLine(L($"  거둘 수 있음 {r.Taken} · 이미 엶 {r.Opened} · 고침 {r.Changed} · 그 자리에 없음 {r.Gone}", $"  can be taken back {r.Taken} · opened {r.Opened} · edited {r.Changed} · not there {r.Gone}"));
    Console.WriteLine(L("  다른 프로그램에서 보았거나 복사해 둔 것은 알 수도, 거둘 수도 없습니다.", "  If it was viewed in another program or copied elsewhere, that can't be known or undone."));
    if (r.Taken == 0) return 1;
    if (!yes) { if (Console.IsInputRedirected) return 1; Console.Write(L("거둘까요? [y/N] ", "Take back? [y/N] ")); if (Console.ReadLine()?.Trim().ToLowerInvariant() is not ("y" or "yes" or "ㅇ" or "네" or "예")) return 1; }
    r = await Client.Recall(S, url, id, (string)o["xid"], (string)o["t"], true); Console.WriteLine(L($"✓ {r.Taken}개를 거두었습니다", $"✓ Took back {r.Taken}")); return 0;
}

async Task<int> Kept()
{
    using var node = new Node(S); var l = node.Keeper.Items; string sub = argv.FirstOrDefault() ?? "list";
    if (sub == "throw")
    {
        if (!int.TryParse(argv.ElementAtOrDefault(1), out int n) || n < 1 || n > l.Count) throw new ArgumentException(L("번호를 적으세요 (passover kept)", "Give the number (passover kept)"));
        if (await Local("/api/local/throw?x=" + Uri.EscapeDataString(l[n - 1].Xid)) == null) node.Keeper.Throw(l[n - 1]); Console.WriteLine(L("버렸습니다. 맡긴 기기에도 알립니다.", "Thrown away. The device it came from is told.")); return 0;
    }
    if (sub != "list") throw new ArgumentException("kept list | throw");
    if (!S.Keep) Console.WriteLine(L("맡아 주기가 꺼져 있습니다 (passover config keep on)", "Keeping is switched off (passover config keep on)")); else if (l.Count == 0) Console.WriteLine(L("맡아 둔 것이 없습니다", "Nothing is kept"));
    for (int i = 0; i < l.Count; i++) Console.WriteLine($"  {i + 1}) {l[i].Label}  {l[i].FromName} → {l[i].ToName}  {Net.NiceSize(l[i].Total)}  {l[i].At.ToLocalTime():MM-dd HH:mm}{(l[i].Hold != null ? "  ! " + l[i].Hold : "")}");
    return 0;
}

async Task<int> Rule()
{
    string sub = argv.FirstOrDefault() ?? "list";
    if (sub == "add")
    {
        string kind = Opt("--kind") ?? "any", from = Opt("--from"), has = Opt("--has") ?? "", dir = Opt("--dir"), pat = Opt("--name") ?? ""; var t = from == null ? null : S.Trusted.FirstOrDefault(x => x.Id == from || x.Name.Equals(from, StringComparison.OrdinalIgnoreCase)) ?? throw new ArgumentException(L("짝지은 기기만 됩니다: ", "Paired devices only: ") + from);
        if (!SaveRule.Kinds.Contains(kind)) throw new ArgumentException("--kind " + string.Join("|", SaveRule.Kinds)); if (dir == null && pat.Length == 0) throw new ArgumentException(L("--dir 나 --name 을 적으세요", "Give --dir or --name"));
        S.Rules.Add(new SaveRule { Kind = kind, From = t?.Id ?? "", FromName = t?.Name ?? "", Has = has, Dir = dir == null ? "" : Path.GetFullPath(dir), Pattern = pat }); S.Save(); await Reload();
    }
    else if (sub == "rm") { if (!int.TryParse(argv.ElementAtOrDefault(1), out int n) || n < 1 || n > S.Rules.Count) throw new ArgumentException(L("규칙 번호를 적으세요", "Give the rule number")); S.Rules.RemoveAt(n - 1); S.Save(); await Reload(); }
    else if (sub != "list") throw new ArgumentException("rule list | add | rm");
    if (S.Rules.Count == 0) Console.WriteLine(L("규칙이 없습니다", "No rules"));
    for (int i = 0; i < S.Rules.Count; i++) { var r = S.Rules[i]; Console.WriteLine($"  {i + 1}) {r.Kind}{(r.From.Length > 0 ? " · " + r.FromName : "")}{(r.Has.Length > 0 ? $" · '{r.Has}'" : "")} → {(r.Dir.Length > 0 ? r.Dir : S.SaveDir)}{(r.Pattern.Length > 0 ? " · " + r.Pattern : "")}{(r.On ? "" : L(" (꺼짐)", " (off)"))}"); }
    return 0;
}

async Task<int> Folder()
{
    using var node = new Node(S); var P = node.Pairs; string sub = argv.FirstOrDefault() ?? "list"; var list = P.List;
    FolderPair Pick() => int.TryParse(argv.ElementAtOrDefault(1), out int n) && n >= 1 && n <= list.Count ? list[n - 1] : throw new ArgumentException(L("번호를 적으세요 (passover folder list)", "Give the number (passover folder list)"));
    async Task<string> Url(string id)
    {
        var near = (await Local("/api/local/peers") as JsonArray)?.OfType<JsonObject>().Where(o => (string)o["id"] == id).Select(o => $"http://{o["addr"]}:{o["port"]}").ToList() ?? new(); var way = await Client.FindRoute(S, id, near);
        if (way == null) { using var d = new Discovery(S); d.Start(S.Port); await Task.Delay(2500); way = await Client.FindRoute(S, id, d.Peers.Where(p => p.Id == id).Select(p => p.BaseUrl)); }
        if (way == null) throw new InvalidOperationException(L("상대 기기에 닿지 않습니다", "The other device can't be reached"));
        return Client.CanDo(way.Value.info, "pair") ? way.Value.url : throw new InvalidOperationException(L("상대 기기는 폴더 짝을 할 수 없습니다 (PC · 명령줄 1.11.0 이상)", "The other device can't pair folders (PC or command line, 1.11.0 or newer)"));
    }
    switch (sub)
    {
        case "list":
            if (list.Count == 0) Console.WriteLine(L("맞추는 폴더가 없습니다", "No folder pairs"));
            for (int i = 0; i < list.Count; i++) { var p = list[i]; Console.WriteLine($"  {i + 1}) {p.Name} ⇄ {p.PeerName}  " + (p.State == "asked" ? L($"상대가 청함 → passover folder accept {i + 1} <폴더>", $"asked → passover folder accept {i + 1} <folder>") : p.State == "wait" ? L("상대가 폴더를 고르기를 기다림", "waiting for the other side") : p.Dir + (p.Last == default ? "" : "  " + p.Last.ToLocalTime().ToString("yyyy-MM-dd HH:mm")))); }
            return 0;
        case "add":
            string to = Opt("--to"), nm = Opt("--name"), dir = argv.ElementAtOrDefault(1) ?? throw new ArgumentException(L("폴더를 적으세요", "Give a folder")); if (!Directory.Exists(dir)) throw new DirectoryNotFoundException(dir);
            var t = S.Trusted.FirstOrDefault(x => x.Id == to || x.Name.Equals(to ?? "", StringComparison.OrdinalIgnoreCase)) ?? (to == null && S.Trusted.Count == 1 ? S.Trusted[0] : throw new ArgumentException(L("짝지은 기기를 --to 로 고르세요: ", "Pick a paired device with --to: ") + string.Join(", ", S.Trusted.Select(x => x.Name))));
            await P.Invite(dir, nm, t.Id, t.Name, await Url(t.Id)); await Reload(); Console.WriteLine(L($"✓ {t.Name} 에 청했습니다. 그쪽에서 폴더를 고르면 'folder look' 으로 볼 수 있습니다.", $"✓ Asked {t.Name}. Once a folder is chosen there, use 'folder look'.")); return 0;
        case "accept":
            var a = Pick(); if (a.State != "asked") throw new InvalidOperationException(L("이미 시작한 짝입니다", "Already started")); P.Accept(a.Id, argv.ElementAtOrDefault(2) ?? throw new ArgumentException(L("이 기기의 폴더를 적으세요", "Give this device's folder"))); await Reload(); Console.WriteLine(L("✓ 시작했습니다. 아직 아무것도 옮기지 않았습니다.", "✓ Started. Nothing has been moved yet.")); return 0;
        case "rm": P.Remove(Pick().Id); await Reload(); Console.WriteLine(L("✓ 짝을 끊었습니다 (파일은 그대로)", "✓ Unpaired (files stay)")); return 0;
        case "look": case "sync":
        {
            bool del = Flag("--delete"), yes = Flag("--yes", "-y"); var p = Pick(); if (p.Dir == null) throw new InvalidOperationException("folder accept"); var plan = await P.Preview(p, await Url(p.PeerId));
            foreach (var i in plan.Items) { bool d = i.Act is PairAct.DelHere or PairAct.DelThere; if (d) i.On = del; Console.WriteLine($"  {i.Act switch { PairAct.Send => "→", PairAct.Get => "←", PairAct.Both => L("⇄ 둘 다 남김", "⇄ keep both"), PairAct.DelHere => L("✕ 여기서도 지움", "✕ delete here"), _ => L("✕ 저쪽도 지움", "✕ delete there") }} {i.Path}  {Net.NiceSize(i.Size)}{(i.On ? "" : L("  (안 함 · --delete)", "  (not done · --delete)"))}"); }
            foreach (var (sp, why) in plan.Skipped) Console.WriteLine($"  – {sp}  ({why})");
            int n = plan.Items.Count(i => i.On); Console.WriteLine(L($"같은 것 {plan.Same} · 맞출 것 {n}", $"{plan.Same} the same · {n} to match")); if (sub == "look" || n == 0) return 0;
            if (!yes) { if (Console.IsInputRedirected) { Err(L("맞추려면 --yes 를 붙이세요", "Add --yes to go ahead")); return 1; } Console.Write(L("맞출까요? [y/N] ", "Match? [y/N] ")); if (Console.ReadLine()?.Trim().ToLowerInvariant() is not ("y" or "yes" or "ㅇ" or "네" or "예")) return 1; }
            var (done, failed) = await P.Apply(p, plan); foreach (var i in plan.Items.Where(i => i.Error != null)) Err($"{i.Path}: {i.Error}"); await Reload();
            Console.WriteLine(L($"✓ {done}개를 맞췄습니다", $"✓ {done} matched") + (failed > 0 ? L($" · {failed}개는 못 했습니다", $" · {failed} not done") : "")); return failed > 0 ? 1 : 0;
        }
    }
    throw new ArgumentException("folder list | add | accept | look | sync | rm");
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
    // 앱이나 다른 데몬이 이미 받고 있으면 둘이 같은 이름 · 같은 설정으로 다투지 않게
    if (daemon && await Local("/api/local/peers") != null) throw new InvalidOperationException(L("이 기기에서 PassOver 가 이미 받고 있습니다", "PassOver is already receiving on this device"));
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
            if (inc.Bundle != null) Console.WriteLine("  " + inc.Bundle); if (inc.Note != null) Console.WriteLine("  “" + inc.Note.Replace("\n", "\n   ") + "”");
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
        if (inc.For != null) { if (inc.State == XferState.Done && seen.Add(inc.Token)) { Console.WriteLine(L($"⇪ {inc.FromName} 가 {inc.For.Name} 에 줄 것 {inc.Files.Count}개를 맡겼습니다", $"⇪ {inc.FromName} left {inc.Files.Count} file(s) for {inc.For.Name}")); node.Forget(inc); } return; }
        if (inc.State == XferState.Done && seen.Add(inc.Token))
        {
            Console.WriteLine(L($"✓ {inc.FromName} 에서 받음: ", $"✓ From {inc.FromName}: ") + (inc.Bundle != null ? $"[{inc.Bundle}] " : "") + (inc.Note != null ? $"“{inc.Note.Replace('\n', ' ')}” " : "") + string.Join(", ", inc.Files.Select(f => f.SavedPath)));
            node.Forget(inc);
        }
        else if (inc.State == XferState.Rejected && seen.Add(inc.Token)) Console.WriteLine(L($"✗ {inc.FromName} 의 파일을 거절했습니다", $"✗ Declined files from {inc.FromName}"));
    };
    node.Keeper.News += (xid, st, to, by) => Console.WriteLine("⇪ " + Keeper.NewsText(st, to, by));
    string Calm(string t) => new(t.Where(c => c is '\n' or '\t' || !char.IsControl(c)).ToArray());   // 다른 기기가 보낸 글로 터미널을 조종하지 못하게
    node.TextReceived += m =>
    {
        // 클립보드에는 비밀번호가 지나갈 수 있음: 데몬의 기록(journal)에 내용을 남기지 않음
        if (m.Clip) { Console.WriteLine($"✉ {m.FromName}: " + (Clipboard.Set(m.Text) ? L($"클립보드에 넣었습니다 ({m.Text.Length}자)", $"copied to the clipboard ({m.Text.Length} characters)") : L("클립보드를 쓸 수 없어 버렸습니다", "discarded, the clipboard is not available"))); return; }
        Console.WriteLine($"✉ {m.FromName}: " + (m.Quiet && daemon ? L($"클립보드 글 {m.Text.Length}자 (이 기기는 클립보드를 함께 쓰지 않습니다)", $"clipboard text, {m.Text.Length} characters (this device doesn't share its clipboard)") : Calm(m.Text)));
    };
    node.Paired += t => Console.WriteLine(L($"🔗 {t.Name} 와 짝지었습니다", $"🔗 Paired with {t.Name}"));
    node.Recalled += (g, n) => Console.WriteLine(L($"↩ {g.FromName} 가 보낸 것 {n}개를 거두어 갔습니다", $"↩ {g.FromName} took back {n} file(s)"));
    node.Pairs.Asked += p => Console.WriteLine(L($"⇄ {p.PeerName} 가 폴더 '{p.Name}' 을 짝짓자고 합니다: passover folder list", $"⇄ {p.PeerName} wants to pair the folder '{p.Name}': passover folder list"));
    node.Pairs.Synced += (p, n) => Console.WriteLine(L($"⇄ {p.Name}: {p.PeerName} 에서 {n}개를 맞췄습니다", $"⇄ {p.Name}: {n} changes made from {p.PeerName}"));
    node.Log += m => { if (daemon) Console.WriteLine(m); };
    node.Start();
    Console.WriteLine(L($"받는 중 · {S.Name} · 저장: {S.SaveDir}", $"Receiving · {S.Name} · saving to {S.SaveDir}"));
    Console.WriteLine(L("  브라우저에서 보내기: ", "  Send from a browser: ") + string.Join("  ", node.Urls()));
    if (daemon) Console.WriteLine(S.AutoAccept ? L("  모든 기기에서 묻지 않고 받습니다", "  Accepting from everyone") : L("  짝지은 기기에서만 받습니다 (다른 기기 · 브라우저는 거절). 모두 받으려면 --yes", "  Accepting from paired devices only (others are declined). Use --yes to accept all"));
    else Console.WriteLine(L("  끝내려면 Ctrl+C", "  Ctrl+C to stop"));
    if (S.Hidden) Console.WriteLine(L("  짝지은 기기에만 보입니다", "  Visible to paired devices only"));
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
        Console.WriteLine($"  {p.Name,-24} {p.Addr + ":" + p.Port,-24} {p.Os,-8} {(S.Trusted.Any(t => t.Id == p.Id) ? L("짝지음", "paired") + (S.Trusted.First(t => t.Id == p.Id).Locks ? L(" · 암호화", " · encrypted") : "") : "")}{(p.Manual ? L(" · 직접 추가", " · manual") : "")}");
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
    Console.WriteLine(tp.Fresh ? L("  주고받는 것은 모두 암호화합니다", "  Everything between you is encrypted") : L("  상대가 1.12.0 보다 옛 버전이라 암호화하지 않습니다. 업데이트한 뒤 다시 짝지으세요.", "  Not encrypted: the other side is older than 1.12.0. Update it, then pair again."));
    return 0;
}

int Untrust()
{
    string who = argv.FirstOrDefault() ?? throw new ArgumentException(L("기기 이름을 적으세요", "Give a device name"));
    int had = S.Trusted.Count; S.Trust(l => l.Where(t => t.Id != who && !t.Name.Equals(who, StringComparison.OrdinalIgnoreCase))); int n = had - S.Trusted.Count;
    Reload().Wait(5000);   // 켜져 있는 앱 · 데몬에도 바로 (기다리지 않으면 알리기 전에 끝나, 끊은 짝이 계속 통했음)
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
        Console.WriteLine($"name         {S.Name}\nid           {S.Id}\ndir          {S.SaveDir}\nport         {S.Port}\nauto-accept  {S.AutoAccept}\nclip-sync    {S.ClipSync}\nrecall       {S.AllowRecall}\nhidden       {S.Hidden}\nkeep         {S.Keep}\nnew          {S.SkipSame}\ndelta (labs) {S.Lab("lab.delta")}\nlang         {S.Lang}\npaired       {string.Join(", ", S.Trusted.Select(t => t.Name))}\npeers        {string.Join(", ", S.ManualPeers)}\nconfig       {Settings.Dir}");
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
        case "recall": S.AllowRecall = v is "true" or "on" or "1" or "yes"; break;
        case "hidden": S.Hidden = v is "true" or "on" or "1" or "yes"; break;
        case "keep": S.Keep = v is "true" or "on" or "1" or "yes"; break;
        case "new": case "skip-same": S.SkipSame = v is "true" or "on" or "1" or "yes"; break;
        case "delta": S.SetLab("lab.delta", v is "true" or "on" or "1" or "yes"); break;
        case "clip-sync": S.ClipSync = v is "true" or "on" or "1" or "yes"; break;
        case "lang": S.Lang = v; break;
        default: throw new ArgumentException(L("모르는 설정: ", "Unknown setting: ") + k);
    }
    S.Save(); Reload().Wait(5000);
    Console.WriteLine("✓ " + k + " = " + v);
    return 0;
}

int Service()
{
    string sub = argv.FirstOrDefault() ?? "status";
    if (!OperatingSystem.IsLinux()) { Console.WriteLine(L("서비스 등록은 Linux(systemd) 용입니다. Windows 는 PassOver 앱의 '시작할 때 켜기'를 쓰세요.", "Service setup is for Linux (systemd). On Windows use the PassOver app's 'start with Windows'.")); return 1; }
    string unitDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config", "systemd", "user");
    string unit = Path.Combine(unitDir, "passover.service"), oldUnit = Path.Combine(unitDir, "sharenow.service");
    string exe = SelfPath ?? Environment.ProcessPath;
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
    }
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
