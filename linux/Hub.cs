// 주고받기의 가운데: 노드(받기 · 찾기) · 보내기 · 기다림 목록 · 기록. 화면(MainWindow)은 여기의 상태를 보여 주기만 함. Windows 판 pc/src/App.cs 와 같은 규칙
using Avalonia.Threading;
using NowKit;
using ShareNow.App;

namespace ShareNow.Linux;

/// <summary>보내는 것 하나</summary>
public sealed class Sending
{
    public SendInfo Info; public string To, Title, State = Net.T("수락 기다리는 중", "Waiting for them to accept"); public long Sent, Total, First; public bool Done, Failed, NetLost; public DateTime At = DateTime.Now, Began;
    public readonly CancellationTokenSource Cts = new(); public bool Active => !Done && !Failed;
    public double Speed => Began != default && (DateTime.Now - Began).TotalSeconds > 0.5 ? (Sent - First) / (DateTime.Now - Began).TotalSeconds : 0;
}

public sealed class Hub
{
    public readonly Settings S = Settings.Load(); public readonly Node Node; public readonly WaitList Wait; public readonly List<Sending> Out = new();
    /// <summary>무엇이든 바뀜 (화면 스레드에서)</summary>
    public event Action Changed; public event Action<string> Toast;
    /// <summary>받을지 묻기 (화면이 정함)</summary>
    public Func<Incoming, Task<bool>> Ask;
    /// <summary>받은 클립보드 글을 넣기 · 창이 앞에 있는지</summary>
    public Func<string, Task<bool>> PutClip; public Func<bool> Watching = () => false;
    /// <summary>받기 서버를 열지 못한 까닭 · 명령줄 데몬이 이미 받고 있음</summary>
    public string Broken; public bool Daemon;
    Timer _tick; bool _busyWait; readonly Dictionary<string, DateTime> _next = new(); public readonly HashSet<string> WaitSending = new(); readonly HashSet<string> _seen = new();
    static void Ui(Action a) => Dispatcher.UIThread.Post(a); void Tell() => Ui(() => Changed?.Invoke());
    public bool Busy => Out.Any(x => x.Active) || Node.Keeper.Sending || Node.Transfers.Any(x => x.State == XferState.Receiving);

    public Hub()
    {
        S.Lang = Kit.Get("lang", "auto"); Node = new Node(S); Wait = new WaitList(Settings.Dir); Wait.Changed += () => { Pace(); Tell(); };
        Node.Ask = inc => { var t = new TaskCompletionSource<bool>(); Ui(async () => { try { Notice(Net.T($"{inc.FromName} 가 보내려 합니다", $"{inc.FromName} wants to send"), Net.T($"{inc.Files.Count}개 · {Net.NiceSize(inc.Total)} · PassOver 창에서 답해 주세요", $"{inc.Files.Count} file(s) · {Net.NiceSize(inc.Total)} · answer in the PassOver window")); t.TrySetResult(Ask != null && await Ask(inc)); } catch (Exception e) { Kit.Log("묻기: " + e.Message); t.TrySetResult(false); } }); return t.Task; };
        Node.InChanged += inc => Ui(() => Came(inc)); Node.TextReceived += m => Ui(() => Text(m)); Node.Paired += p => Ui(() => { Notice(Net.T("짝지었습니다", "Paired"), p.Name + Net.T(" 와 이제 묻지 않고 주고받습니다", " will now send and receive without asking")); Changed?.Invoke(); });
        Node.Disc.Changed += () => { Tell(); _ = Waiting(); }; Node.Upnp.Changed += Tell; Node.Log += m => Kit.Log(m);
        Node.Recalled += (g, n) => { History.Update(g.Xid, false, h => { h.State = Net.T($"보낸 쪽이 {n}개를 거두어 감", $"Sender took back {n}"); h.Paths.RemoveAll(p => !File.Exists(p)); }); Notice(Net.T($"{g.FromName} 가 보낸 것을 거두어 갔습니다", $"{g.FromName} took files back"), Net.T($"아직 열지 않은 파일 {n}개가 저장 폴더에서 빠졌습니다", $"{n} unopened file(s) were removed from the save folder")); Tell(); };
        Node.Pairs.Asked += p => { Notice(Net.T($"{p.PeerName} 가 폴더 짝을 청했습니다", $"{p.PeerName} wants to pair a folder"), Net.T($"'{p.Name}' · 받기 · 기기에서 이 컴퓨터의 폴더를 고르세요", $"'{p.Name}' · choose this computer's folder under Receive · Devices")); Tell(); };
        Node.Pairs.Synced += (p, n) => { Notice(Net.T("폴더 짝을 맞췄습니다 · ", "Folder pair matched · ") + p.Name, Net.T($"{p.PeerName} 에서 {n}개를 맞췄습니다", $"{n} changes made from {p.PeerName}")); Tell(); }; Node.Pairs.Changed += Tell;
        Node.Keeper.Changed += Tell; Node.Keeper.News += (xid, st, to, by) => { string t = Keeper.NewsText(st, to, by); History.Update(xid, true, h => { h.State = t; h.Ok = st == "sent"; h.Keeper = null; }); Notice(st == "sent" ? Net.T("맡긴 것을 전해 주었습니다", "What you left was handed over") : Net.T("맡긴 것이 전해지지 않았습니다", "What you left did not get there"), t); Tell(); };
        _ = Task.Run(() => History.Items);   // 옛 기록에 남은 클립보드 글을 바로 지움
        foreach (var h in Running.TakeLeft()) { h.State = Net.T("보내는 중에 PassOver 가 꺼져 멈췄습니다", "Stopped, because PassOver was closed while sending"); h.CanGoOn &= S.Trusted.Any(t => t.Id == h.PeerId); History.Add(h); }
    }

    /// <summary>받기 시작. 명령줄 데몬(systemd 등)이 이미 받고 있으면 둘이 다투지 않게 보내기만</summary>
    public async Task Start()
    {
        if (await Taken()) { Daemon = true; Node.LookOnly(); }
        else try { Node.Start(); Daemon = false; Broken = null; } catch (Exception e) { Broken = e.Message; Node.LookOnly(); }
        Pace(); Tell();
    }
    Task<bool> Taken() => Local("peers");
    /// <summary>받고 있는 데몬이 바뀐 설정(새 짝)을 읽게</summary>
    public Task Reload() => Local("reload");
    async Task<bool> Local(string what)
    {
        if (Guard.LocalKey(Settings.Dir) is not { } key) return false; using var h = new HttpClient { Timeout = TimeSpan.FromSeconds(2) }; h.DefaultRequestHeaders.Add(Guard.LocalHeader, key);
        for (int p = S.Port; p < S.Port + 3; p++) if (Net.Listening(p)) try { await h.GetStringAsync($"http://127.0.0.1:{p}/api/local/{what}"); return true; } catch (Exception e) when (e is HttpRequestException or TaskCanceledException) { }
        return false;
    }
    public void Stop() { _tick?.Dispose(); Awake(false); Node.Dispose(); }

    static void Notice(string title, string text) => _ = Task.Run(() => Notify.Send(I18n.Keep(title), I18n.Keep(text)));
    void NoticeAway(string title, string text) { if (!Watching()) Notice(title, text); }

    // ── 받은 것 ──
    void Came(Incoming inc)
    {
        // 다른 기기가 맡긴 것: 이 컴퓨터가 받은 것이 아니므로 기록에 남기지 않음
        if (inc.For != null) { if (inc.State == XferState.Done && _seen.Add(inc.Token)) NoticeAway(Net.T($"{inc.FromName} 가 맡겼습니다", $"{inc.FromName} left something here"), Net.T($"{inc.For.Name} 이(가) 켜지면 전해 줍니다 · {inc.Title} · {Net.NiceSize(inc.Total)}", $"Handed over when {inc.For.Name} comes on · {inc.Title} · {Net.NiceSize(inc.Total)}")); Pace(); Changed?.Invoke(); return; }
        if (inc.State == XferState.Done && inc.Xid != null && !_seen.Contains(inc.Token)) History.DropFailed(inc.Xid);
        if (inc.State is XferState.Done or XferState.Failed or XferState.Rejected && !inc.Replaced && _seen.Add(inc.Token))
        {
            History.Add(new HistItem { Out = false, Bundle = inc.Bundle, Note = inc.Note, Xid = inc.Xid, Peer = inc.FromName ?? "", PeerId = inc.FromId, Title = inc.Title, Ok = inc.State == XferState.Done, Bytes = inc.Total, State = inc.State switch { XferState.Done => inc.RuleMissed ? Net.T("받음 · 규칙 폴더를 쓸 수 없어 원래 폴더에", "Received · rule folder unavailable, saved to the usual one") : Net.T("받음", "Received"), XferState.Rejected => Net.T("거절함", "Declined"), _ => Net.T("실패: ", "Failed: ") + inc.Error }, Paths = inc.Files.Where(f => f.SavedPath != null).Select(f => f.SavedPath).ToList() });
            if (inc.State == XferState.Done) NoticeAway(Net.T($"{inc.FromName} 에서 받음", $"Received from {inc.FromName}"), inc.Bundle ?? (inc.Files.Count == 1 ? inc.Files[0].Name : Net.T($"{inc.Files.Count}개 파일 · {Net.NiceSize(inc.Total)}", $"{inc.Files.Count} files · {Net.NiceSize(inc.Total)}")));
        }
        Pace(); Changed?.Invoke();
    }
    async void Text(TextMsg m)
    {
        try
        {
            // 함께 쓰는 클립보드에는 비밀번호가 지나갈 수 있음: 내용을 기록 · 알림에 남기지 않음
            if (m.Clip)
            {
                LastClip = m.Text; bool ok = PutClip != null && await PutClip(m.Text); History.Add(new HistItem { Peer = m.FromName ?? "", PeerId = m.FromId, Title = Net.T($"클립보드 글 {m.Text.Length}자", $"Clipboard text, {m.Text.Length} characters"), Ok = true, State = ok ? Net.T("클립보드에 넣음", "Copied to the clipboard") : Net.T("클립보드에 넣지 못함", "Could not be put on the clipboard") });
                NoticeAway(Net.T("클립보드 · ", "Clipboard · ") + m.FromName, Net.T("복사한 글을 받아 클립보드에 넣었습니다", "Copied text was put on the clipboard"));
            }
            else if (m.Quiet) { History.Add(new HistItem { Peer = m.FromName ?? "", PeerId = m.FromId, Title = Net.T($"클립보드 글 {m.Text.Length}자", $"Clipboard text, {m.Text.Length} characters"), Ok = true, State = Net.T("받은 글에 있음", "In the received text") }); NoticeAway(Net.T("클립보드 · ", "Clipboard · ") + m.FromName, Net.T("복사한 글을 받았습니다. '글 · 클립보드' 에서 볼 수 있습니다", "Copied text arrived. See it under 'Text · Clipboard'")); }
            else { History.Add(new HistItem { Peer = m.FromName ?? "", PeerId = m.FromId, Title = "✉ " + Short(m.Text), Ok = true, State = Net.T("받은 글", "Text"), Text = m.Text.Length <= 200_000 ? m.Text : null }); NoticeAway(m.FromName + Net.T(" 가 보낸 글", " sent text"), Short(m.Text)); }
            Changed?.Invoke();
        }
        catch (Exception e) { Kit.Log("글 받기: " + e.Message); }
    }
    public static string Short(string t) => (t.Length > 60 ? t[..60] + "…" : t).Replace("\r", "").Replace('\n', ' ');

    // ── 클립보드 함께 쓰기 ──
    public string LastClip;
    public void ClipChanged(string t)
    {
        if (!S.ClipSync || string.IsNullOrEmpty(t) || t == LastClip || t.Length > 200_000) return; LastClip = t;
        foreach (var p in Node.Disc.Peers.Where(p => S.Trusted.Any(x => x.Id == p.Id))) _ = Client.SendText(S, p.BaseUrl, p.Id, t, true).ContinueWith(x => { if (x.Exception != null) Kit.Log("클립보드 보내기: " + x.Exception.GetBaseException().Message); });
    }

    // ── 보내기 ──
    public async Task<bool> SendText(Peer p, string text)
    {
        string state; bool ok = false; try { await Client.SendText(S, p.BaseUrl, p.Id, text); ok = true; state = Net.T("보냄", "Sent"); } catch (Exception e) { state = Net.T("실패: ", "Failed: ") + Client.Why(e); }
        History.Add(new HistItem { Out = true, Peer = p.Name, PeerId = p.Id, Title = "✉ " + Short(text), Ok = ok, State = state, Text = text.Length <= 200_000 ? text : null }); Changed?.Invoke(); return ok;
    }
    public async Task<Sending> Send(string url, string id, string name, List<string> files, List<string> names, SendInfo info, bool resume = false)
    {
        if (files.Count == 0) return null; var x = new Sending { Info = info, To = name, Title = info.Title ?? (files.Count == 1 ? Path.GetFileName(files[0]) : Net.T($"{files.Count}개 파일", $"{files.Count} files")) }; x.Total = await Task.Run(() => files.Sum(f => { try { return new FileInfo(f).Length; } catch (IOException) { return 0L; } }));
        Out.Insert(0, x); if (Out.Count > 40) Out.RemoveAll(o => !o.Active); Pace(); Changed?.Invoke(); bool pair = S.Trusted.Any(t => t.Id == id);
        info.Asked += () => Running.Add(new HistItem { Out = true, Peer = name, PeerId = id, Title = x.Title, Bytes = x.Total, Paths = files, Names = names, Bundle = info.Title, Note = info.Note, Xid = info.Xid, Token = info.Token, Base = url, CanGoOn = pair && info.For == null && info.Can.Contains("part") });
        int left = 0;
        try
        {
            if (S.SkipSame && !resume && info.For == null && pair)
            {
                x.State = Net.T("상대에게 이미 있는 것을 살펴보는 중", "Looking for what is already there"); Changed?.Invoke(); (files, names, left) = await Task.Run(() => Client.LeaveOut(S, url, id, files, names, info, x.Cts.Token));
                if (left > 0) { var some = files; x.Total = await Task.Run(() => some.Sum(f => { try { return new FileInfo(f).Length; } catch (IOException) { return 0L; } })); if (info.Title == null && files.Count > 0) x.Title = files.Count == 1 ? Path.GetFileName(files[0]) : Net.T($"{files.Count}개 파일", $"{files.Count} files"); } x.State = Net.T("수락 기다리는 중", "Waiting for them to accept"); Changed?.Invoke();
            }
            if (files.Count > 0) await Client.Deliver(S, url, id, files, names, info, (d, t, w) => Ui(() => { if (!x.Active) return; if (d > 0 && x.Began == default) { x.Began = DateTime.Now; x.First = d; } x.Sent = d; if (d > 0 || info.Token != null) x.State = Net.T("보내는 중", "Sending"); Changed?.Invoke(); }), m => Ui(() => { if (x.Active) { x.State = m; Changed?.Invoke(); } }), x.Cts.Token, resume, () => Node.Disc.Peers.FirstOrDefault(p => p.Id == id)?.BaseUrl);
            x.Done = true; x.Sent = x.Total; x.State = info.Missing.Count > 0 ? Net.T($"보냄 · 열 수 없는 {info.Missing.Count}개는 빠짐 ({FolderList.Some(info.Missing)})", $"Sent · {info.Missing.Count} that can't be opened are missing ({FolderList.Some(info.Missing)})") : info.For != null ? Net.T($"{info.For.Name} 에 줄 것을 맡김 · 켜지면 전해 줌", $"Left for {info.For.Name} · handed over when it comes on") : Net.T("보냄", "Sent");
            if (left > 0) x.State = files.Count == 0 ? Net.T($"{left}개가 이미 똑같이 있어 보낼 것이 없음", $"Nothing to send, all {left} are already there") : x.State + Net.T($" · 이미 있는 {left}개는 뺌", $" · {left} already there, left out");
        }
        catch (Exception) when (x.Cts.IsCancellationRequested) { x.Failed = true; x.State = Net.T("취소함", "Cancelled"); }
        catch (Exception e) { x.Failed = true; x.NetLost = Client.IsNetError(e); x.State = Net.T("실패: ", "Failed: ") + Client.Why(e); }
        finally { Running.Remove(info.Xid); }
        History.Add(new HistItem { Out = true, Peer = name, PeerId = id, Title = x.Title, Ok = x.Done, State = x.State, Bytes = x.Total, Paths = files, Names = names, Bundle = info.Title, Note = info.Note, Xid = info.Xid, Token = info.Token, Base = url, Keeper = x.Done && info.For != null ? id : null, For = info.For?.Name, CanTake = info.For == null && info.Token != null && info.Can.Contains("recall"), CanGoOn = x.NetLost && pair && info.For == null && (info.Token == null || info.Can.Contains("part")) });
        NoticeAway(x.Done ? info.For != null ? Net.T($"{name} 에 맡겼습니다", $"Left with {name}") : Net.T($"{name} 에게 보냈습니다", $"Sent to {name}") : Net.T($"{name} 에게 보내지 못했습니다", $"Could not send to {name}"), x.Title + (x.Done ? "" : " · " + x.State)); Pace(); Changed?.Invoke(); return x;
    }
    /// <summary>맡긴 것을 도로 물림</summary>
    public async Task<string> TakeKept(HistItem h)
    {
        if (await Client.FindRoute(S, h.Keeper, Node.Disc.Peers.Where(p => p.Id == h.Keeper).Select(p => p.BaseUrl).Append(h.Base), true) is not { } way) throw new IOException(Net.T("맡은 기기에 닿지 않습니다. 켜져 있어야 물릴 수 있습니다.", "The keeping device can't be reached. It has to be on."));
        string st = await Client.TakeKept(S, way.url, h.Keeper, h.Xid); History.Update(h.Xid, true, x => { x.Keeper = null; if (st == "back") { x.State = Net.T("맡긴 것을 도로 물림", "Taken back from the keeper"); x.Ok = false; } }); Tell(); return st;
    }
    public async Task<RecallResult> Recall(HistItem h, bool take)
    {
        bool paired = S.Trusted.Any(t => t.Id == h.PeerId); string url = paired ? (await Client.FindRoute(S, h.PeerId, new[] { Node.Disc.Peers.FirstOrDefault(p => p.Id == h.PeerId)?.BaseUrl, h.Base }))?.url : h.Base;
        if (url == null) throw new IOException(Net.T("상대 기기에 닿지 않습니다. 켜져 있어야 거둘 수 있습니다.", "The other device can't be reached. It has to be on to take files back."));
        using var t = new CancellationTokenSource(15_000); var r = await Client.Recall(S, url, h.PeerId, h.Xid, h.Token, take, t.Token); if (take) { History.Update(h.Xid, true, x => { if (r.Taken > 0) x.State = Net.T($"{r.Taken}개를 거둠", $"Took back {r.Taken}"); x.CanTake = false; }); Tell(); } return r;
    }

    // ── 켜지면 보내기 ──
    public void GoOnLater(HistItem h) { var w = Wait.Add(h.PeerId, h.Peer, h.Paths, h.Names, h.Bundle, h.Note, null); w.Xid = h.Xid; w.Started = h.Token != null; Wait.Save(); History.Update(h.Xid, true, x => x.CanGoOn = false); _ = Waiting(true); }
    public async Task Waiting(bool now = false)
    {
        if (_busyWait || Wait.Items.Count == 0) return; _busyWait = true;
        try
        {
            foreach (var w in Wait.Items)
            {
                if (!now && _next.TryGetValue(w.Id, out var t) && DateTime.Now < t || Out.Any(x => x.Active && x.Info.Xid == w.Xid)) continue;
                string was = w.Hold, url = await Task.Run(() => Wait.Ready(S, w, Node.Disc.Peers.Where(p => p.Id == w.PeerId).Select(p => p.BaseUrl))); if (w.Hold != was && w.Hold is "changed" or "gone" && was != w.Hold) Notice(Net.T($"기다리던 묶음을 멈췄습니다 · {w.Label}", $"Waiting bundle paused · {w.Label}"), WaitText(w));
                if (url == null) { _next[w.Id] = DateTime.Now.AddSeconds(15); continue; } await SendWaiting(w, url);
            }
        }
        catch (Exception e) { Kit.Log("기다림: " + e.Message); }
        finally { _busyWait = false; }
    }
    public async Task SendWaiting(WaitItem w, string url)
    {
        if (!WaitSending.Add(w.Id)) return;
        try
        {
            if (w.Text != null) try { await Client.SendText(S, url, w.PeerId, w.Text); w.Text = null; Wait.Save(); } catch (Exception e) { if (Client.IsNetError(e)) _next[w.Id] = DateTime.Now.AddSeconds(30); else Wait.Stop(w, "fail", e.Message); return; }
            if (w.Files.Count == 0) { Wait.Remove(w); return; }
            var info = new SendInfo { Xid = w.Xid, Title = w.Title, Note = w.Note, Dirs = w.Dirs }; bool resume = w.Started; info.Asked = () => { if (!w.Started) { w.Started = true; Wait.Save(); } };
            var x = await Send(url, w.PeerId, w.PeerName, w.Files.Select(f => f.Path).ToList(), w.Files.Select(f => f.Name).ToList(), info, resume);
            if (x.Done || x.Cts.IsCancellationRequested) Wait.Remove(w); else if (x.NetLost) _next[w.Id] = DateTime.Now.AddSeconds(30); else Wait.Stop(w, "no", x.State);
        }
        finally { WaitSending.Remove(w.Id); Changed?.Invoke(); }
    }
    public static string WaitText(WaitItem w) => w.Hold switch
    {
        "changed" => Net.T("올려 둔 뒤 원본이 바뀌었습니다: ", "The original changed since you queued it: ") + w.HoldText, "gone" => Net.T("원본이 그 자리에 없습니다: ", "The original is no longer there: ") + w.HoldText,
        "old" => Net.T("상대 기기의 PassOver 가 1.11.0 보다 옛 버전이라 혼자 보내지 않습니다", "The other device has a version before 1.11.0, so it is not sent on its own"), "no" or "fail" => w.HoldText,
        _ => w.Started ? Net.T("끊긴 데부터 이어 보내려고 기다리는 중", "Waiting to continue where it stopped") : Net.T("켜지기를 기다리는 중 · 파일은 있던 자리에 그대로 두세요", "Waiting for it to come on · leave the files where they are"),
    };

    // ── 배터리: 할 일이 있을 때만 깨어남 ──
    void Pace()
    {
        bool wait = Wait.Items.Count > 0; if (wait && _tick == null) _tick = new Timer(_ => Ui(() => _ = Waiting()), null, 20_000, 20_000); else if (!wait && _tick != null) { _tick.Dispose(); _tick = null; }
        Awake(Busy && S.Lab("lab.keepAwake"));
    }
    System.Diagnostics.Process _awake;
    /// <summary>실험실: 주고받는 동안 잠들지 않게 (systemd-inhibit, 앱이 꺼지면 함께 풀림)</summary>
    void Awake(bool on)
    {
        if (on == (_awake != null)) return;
        if (!on) { try { _awake.Kill(true); } catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { } _awake.Dispose(); _awake = null; return; }
        if (Kit.Which("systemd-inhibit") is not { } p) return; var i = Kit.Psi(p, new[] { "--what=sleep:idle", "--who=PassOver", "--why=" + Net.T("파일을 주고받는 중", "Transferring files"), "sh", "-c", "while kill -0 " + Environment.ProcessId + " 2>/dev/null; do sleep 5; done" }); i.RedirectStandardError = i.RedirectStandardOutput = true;
        try { _awake = System.Diagnostics.Process.Start(i); } catch (System.ComponentModel.Win32Exception) { }
    }

    // ── 방화벽: 명령만 보여 줌 ──
    /// <summary>켜져 있는 방화벽에서 받기 포트를 여는 명령 (방화벽이 없거나 이미 열려 있으면 null)</summary>
    public (string name, string cmd)? Firewall()
    {
        int p = Node.Port;
        try { if (File.Exists("/etc/ufw/ufw.conf") && File.ReadAllLines("/etc/ufw/ufw.conf").Any(l => l.Trim().Equals("ENABLED=yes", StringComparison.OrdinalIgnoreCase))) return ("ufw", $"sudo ufw allow {p}/tcp comment PassOver && sudo ufw allow {Discovery.UdpPort}/udp comment PassOver"); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        if (Kit.Which("firewall-cmd") is { } f && Kit.Run(f, new[] { "--state" }, out _, 4000) == 0)
        {
            bool open = Kit.Run(f, new[] { $"--query-port={p}/tcp" }, out _, 4000) == 0 && Kit.Run(f, new[] { $"--query-port={Discovery.UdpPort}/udp" }, out _, 4000) == 0;
            if (!open) return ("firewalld", $"sudo firewall-cmd --permanent --add-port={p}/tcp --add-port={Discovery.UdpPort}/udp && sudo firewall-cmd --reload");
        }
        return null;
    }
    public void Say(string t) => Toast?.Invoke(t);
}
