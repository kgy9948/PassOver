// 앱 본체: 노드(받기 서버 · 찾기) · 트레이 · 클립보드 동기화 · 보내기 기록. 창(MainForm)은 열 때만 만듦
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace ShareNow.App;

public sealed class OutXfer
{
    /// <summary>묶음 번호 · 메모 등 (글 보내기는 null) · 연결이 끊겨 실패함 (이어 보낼 수 있음)</summary>
    public SendInfo Info; public bool NetLost;
    public string To, Title; public long Sent, Total; public string State = L("보내는 중", "Sending"); public bool Done, Failed; public DateTime Time = DateTime.Now;
    public readonly CancellationTokenSource Cts = new();
    public long SentAtStart;        // 이어 보낼 때: 이미 가 있던 만큼은 속도에서 뺌
    public DateTime SendStarted;     // 수락 받고 실제로 보내기 시작한 때
    public bool Active => !Done && !Failed;
    public double Speed => SendStarted != default && (DateTime.Now - SendStarted).TotalSeconds > 0.5 ? (Sent - SentAtStart) / (DateTime.Now - SendStarted).TotalSeconds : 0;
    public double EtaSec => Speed > 0 ? (Total - Sent) / Speed : -1;
}

public sealed partial class App : ApplicationContext
{
    public readonly Settings S;
    public readonly Node Node;
    readonly NotifyIcon _tray;
    readonly Control _ui = new();          // UI 스레드로 넘기기용
    public MainForm Form;
    public readonly List<string> Staged = new();      // 보낼 파일 (끌어다 놓은 것)
    public readonly Dictionary<string, string> StagedName = new();   // 폴더째 올린 파일 → "폴더/하위/파일" (받는 쪽이 같은 구조로 저장)
    public readonly List<OutXfer> Outgoing = new();
    public event Action Changed;            // 기기 · 기록 · 올려 둔 파일이 바뀜
    /// <summary>상대가 켜지면 보낼 묶음들</summary>
    public readonly WaitList Wait = new(Settings.Dir);
    readonly ClipWatcher _clip;
    string _lastClipSet;
    readonly bool _shot;
    System.Windows.Forms.Timer _labTimer;
    /// <summary>지금 보내거나(수락 기다림 포함) 받는 중인지</summary>
    public bool Busy => Outgoing.Any(x => x.Active) || Node.Transfers.Any(x => x.State == XferState.Receiving);

    public App(Settings s, string[] args)
    {
        S = s;
        _shot = args.Contains("--shot");
        _ui.CreateControl();
        Node = new Node(S);
        Node.Ask = inc => { var tcs = new TaskCompletionSource<bool>(); Post(() => AskForm.Show(this, inc, tcs)); return tcs.Task; };
        Node.InChanged += inc => Post(() => OnIncoming(inc));
        Node.TextReceived += m => Post(() => OnText(m));
        Node.Paired += t => Post(() => { SyncSendToDevices(); Notify(L("짝지었습니다", "Paired"), t.Name + L(" 와 이제 묻지 않고 주고받습니다", " will now send and receive without asking")); Changed?.Invoke(); });
        Node.Disc.Changed += () => Post(() => { Changed?.Invoke(); WaitTick(); });
        Node.Recalled += (g, n) => Post(() =>
        {
            History.Update(g.Xid, false, h => { h.State = L($"보낸 쪽이 {n}개를 거두어 감", $"Sender took back {n}"); h.Paths.RemoveAll(p => !File.Exists(p)); });
            Notify(L($"{g.FromName} 가 보낸 것을 거두어 갔습니다", $"{g.FromName} took files back"), L($"아직 열지 않은 파일 {n}개가 저장 폴더에서 빠졌습니다", $"{n} unopened file(s) were removed from the save folder")); Changed?.Invoke();
        });
        Node.Pairs.Asked += p => Post(() => { Notify(L($"{p.PeerName} 가 폴더 짝을 청했습니다", $"{p.PeerName} wants to pair a folder"), L($"'{p.Name}' · 누르면 이 PC 의 폴더를 고릅니다", $"'{p.Name}' · click to choose this PC's folder"), () => ShowMain("devices")); Changed?.Invoke(); });
        Node.Pairs.Synced += (p, n) => Post(() => { Notify(L("폴더 짝을 맞췄습니다 · ", "Folder pair matched · ") + p.Name, L($"{p.PeerName} 에서 {n}개를 맞췄습니다", $"{n} changes made from {p.PeerName}")); Changed?.Invoke(); });
        Node.Upnp.Changed += () => Post(() => Changed?.Invoke());
        if (!_shot)
        {
            try { Node.Start(); } catch (Exception ex) { MessageBox.Show(L("받기 서버를 열지 못했습니다: ", "Could not open the receiver: ") + ex.Message, "PassOver"); }
        }

        _tray = new NotifyIcon { Text = "PassOver", Visible = false }; NoFlicker.KeepTrayIcon(_tray);
        try { _tray.Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { _tray.Icon = SystemIcons.Application; }
        _tray.Visible = !_shot;   // 아이콘 그림을 정한 뒤에 띄움
        BuildTrayMenu();
        _tray.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) ShowMain(); };
        _tray.BalloonTipClicked += (_, _) => _balloonClick?.Invoke();

        _clip = new ClipWatcher(OnClipboard);
        if (!_shot)
        {
            // 실험실 시스템 튜닝: 지난번에 갑자기 꺼져 남은 변경이 있으면 먼저 되돌리고, 2초마다 '주고받는 중'을 보고 켜고 끔
            SysLabs.RestoreAll();
            SysLabs.Error += e => Post(() => Notify(L("실험실", "Labs"), e));
            _labTimer = new System.Windows.Forms.Timer { Interval = 2000 };
            _labTimer.Tick += (_, _) => { try { SysLabs.Tick(S, Busy); } catch { } };
            _labTimer.Start();
            _waitTimer = new System.Windows.Forms.Timer { Interval = 20_000 }; _waitTimer.Tick += (_, _) => WaitTick(); if (Wait.Items.Count > 0) _waitTimer.Start();
            Wait.Changed += () => Post(() => { if (Wait.Items.Count > 0) _waitTimer.Start(); else _waitTimer.Stop(); Changed?.Invoke(); });
            StartPairLab();
        }
        if (!_shot) { SyncSendToDevices(); HandleArgs(args, false); Commands.Start(this); }
        if (!_shot && Form == null && !S.PairsLooked && S.Trusted.Count > 0) Notify(L("보안 업데이트 · 짝지은 기기를 확인해 주세요", "Security update · please check your paired devices"), L("누르면 목록을 봅니다. 모르는 기기가 있으면 짝을 끊으세요.", "Click to see the list. Unpair any you don't recognise."), () => ShowMain("home"));
        SystemEvents.UserPreferenceChanged += OnSystemTheme;
    }

    void OnSystemTheme(object s, UserPreferenceChangedEventArgs e)
    {
        if (e.Category != UserPreferenceCategory.General || S.Theme is "light" or "dark") return;
        Post(() => { var p = Pal.For(S.Theme); if (p != Pal.Cur) { Pal.Cur = p; ReopenMain(); } });
    }

    /// <summary>화면 스레드에서 값을 읽음 (3초 안에 답이 없으면 기본값)</summary>
    public T Ui<T>(Func<T> f)
    {
        T v = default; using var done = new ManualResetEventSlim();
        Post(() => { try { v = f(); } catch { } try { done.Set(); } catch (ObjectDisposedException) { } });
        done.Wait(3000); return v;
    }

    /// <summary>새 파일 받기 켜기 · 끄기 (이번에 켜져 있는 동안만)</summary>
    public void SetReceiving(bool on) { Node.Receiving = on; BuildTrayMenu(); Changed?.Invoke(); }

    public void Post(Action a) { try { if (_ui.IsHandleCreated) _ui.BeginInvoke(a); } catch { } }

    public void HandleArgs(string[] args, bool fromOther)
    {
        int ti = Array.IndexOf(args, "--send-to");
        if (ti >= 0 && ti + 1 < args.Length)
        {
            _ = SendToId(args[ti + 1], args.Skip(ti + 2).Where(a => File.Exists(a) || Directory.Exists(a)).ToList());
            return;
        }
        int si = Array.IndexOf(args, "--send");
        if (si >= 0)
        {
            Stage(args.Skip(si + 1).Where(a => File.Exists(a) || Directory.Exists(a)));
            ShowMain("home");
            return;
        }
        if (args.Contains("--tray") && !fromOther) return;
        ShowMain();
    }

    public void Stage(IEnumerable<string> paths)
    {
        foreach (var p in paths)
        {
            if (Directory.Exists(p))
            {
                try
                {
                    string root = Path.GetFullPath(p), top = Path.GetFileName(root.TrimEnd('\\', '/'));
                    if (string.IsNullOrEmpty(top)) top = "folder";   // 드라이브 뿌리 (D:\)
                    foreach (var f in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories).Take(5000))
                        if (!Staged.Contains(f)) { Staged.Add(f); StagedName[f] = (top + "/" + Path.GetRelativePath(root, f)).Replace('\\', '/'); }
                }
                catch { }
            }
            else if (File.Exists(p) && !Staged.Contains(p)) Staged.Add(p);
        }
        Changed?.Invoke();
    }

    /// <summary>탐색기 '보내기 › PassOver · 기기' : 창을 열지 않고 그 기기로 바로 보냄 (주변에 없으면 짝지을 때 주소로)</summary>
    async Task SendToId(string id, List<string> paths)
    {
        var files = new List<string>(); var names = new List<string>();
        foreach (var p in paths)
            if (Directory.Exists(p))
            {
                string root = Path.GetFullPath(p), top = Path.GetFileName(root.TrimEnd('\\', '/'));
                if (string.IsNullOrEmpty(top)) top = "folder";
                try { foreach (var f in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories).Take(5000)) { files.Add(f); names.Add((top + "/" + Path.GetRelativePath(root, f)).Replace('\\', '/')); } } catch { }
            }
            else { files.Add(p); names.Add(null); }
        if (files.Count == 0) return;
        Peer peer = null;
        for (int i = 0; i < 20 && (peer = Node.Disc.Peers.FirstOrDefault(x => x.Id == id)) == null; i++) await Task.Delay(250);   // 막 켜졌으면 찾을 때까지 잠깐
        var tp = S.Trusted.FirstOrDefault(x => x.Id == id);
        string baseUrl = peer?.BaseUrl ?? (tp?.Addr is { Length: > 0 } a ? Net.ToBaseUrl(a.Contains(':') ? a : $"{a}:{Settings.DefaultPort}") : null);
        string name = peer?.Name ?? tp?.Name ?? id;
        if (baseUrl == null) { Notify(L("보내지 못했습니다", "Could not send"), L($"{name} 을(를) 찾지 못했습니다. 그 기기에서 PassOver 를 켜 주세요.", $"Could not find {name}. Open PassOver on it.")); return; }
        Notify(L($"{name} 에게 보내는 중", $"Sending to {name}"), files.Count == 1 ? Path.GetFileName(files[0]) : L($"{files.Count}개 파일", $"{files.Count} files"));
        await SendTo(baseUrl, id, name, files, names);
    }

    // 탐색기 '보내기' 메뉴의 기기별 항목: 짝지은 기기마다 "PassOver · 이름.lnk" (--send-to 아이디)
    static string SendToDir => Environment.GetFolderPath(Environment.SpecialFolder.SendTo);
    public void SyncSendToDevices()
    {
        if (MiniHttp.LocalOnly) return;   // 시험 중: 사용자의 '보내기' 메뉴를 건드리지 않음
        try
        {
            foreach (var f in Directory.EnumerateFiles(SendToDir, "PassOver · *.lnk")) File.Delete(f);
            if (!InSendTo) return;
            dynamic wsh = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
            foreach (var t in S.Trusted.Take(8))
            {
                string n = string.Concat((t.Name ?? t.Id).Split(Path.GetInvalidFileNameChars())).Trim();
                if (n.Length == 0) continue;
                dynamic l = wsh.CreateShortcut(Path.Combine(SendToDir, $"PassOver · {n}.lnk"));
                l.TargetPath = Application.ExecutablePath; l.Arguments = "--send-to " + t.Id; l.IconLocation = Application.ExecutablePath + ",0";
                l.Description = L($"PassOver 로 {t.Name} 에게 바로 보내기", $"Send straight to {t.Name} with PassOver");
                l.Save();
            }
        }
        catch { }
    }

    public void ClearStaged() { Staged.Clear(); StagedName.Clear(); Changed?.Invoke(); }

    /// <summary>알림 영역 메뉴 (언어를 바꾸면 다시 만듦)</summary>
    public void BuildTrayMenu()
    {
        var old = _tray.ContextMenuStrip; var menu = new ContextMenuStrip();
        menu.Items.Add(L("열기", "Open"), null, (_, _) => ShowMain());
        menu.Items.Add(L("파일 보내기…", "Send files…"), null, (_, _) => { ShowMain(); Form?.PickFiles(); });
        menu.Items.Add(L("클립보드 보내기…", "Send clipboard…"), null, (_, _) => { ShowMain("clip"); });
        menu.Items.Add(L("QR · 링크", "QR · Link"), null, (_, _) => ShowMain("links"));
        menu.Items.Add(L("받은 폴더 열기", "Open received folder"), null, (_, _) => OpenFolder(S.SaveDir));
        menu.Items.Add(new ToolStripMenuItem(L("파일 받기", "Receive files"), null, (_, _) => SetReceiving(!Node.Receiving)) { Checked = Node.Receiving });
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(L("끝내기", "Quit"), null, (_, _) => Shutdown());
        _tray.ContextMenuStrip = menu; old?.Dispose();
    }

    public void ShowMain(string page = null)
    {
        if (!S.SetupDone && !_shot && (Form == null || Form.IsDisposed)) SetupForm.Run(this);   // 처음 창을 열 때 한 번 (건너뛰어도 다시 묻지 않음)
        if (Form == null || Form.IsDisposed)
        {
            Form = new MainForm(this);
            Form.FormClosed += (_, _) => { Form = null; GC.Collect(); };
            if (page != null) Form.ShowPage(page);
            Form.Show();
        }
        else
        {
            if (page != null) Form.ShowPage(page);
            NoFlicker.ShowSmooth(Form, () => { if (Form.WindowState == FormWindowState.Minimized) Form.WindowState = FormWindowState.Normal; Form.Show(); });
        }
        Form.Activate();
    }

    /// <summary>테마를 바꾸면 창을 새로 만듦 (같은 페이지로)</summary>
    public void ReopenMain()
    {
        if (Form == null) return;
        string page = Form.Current; var loc = Form.Location; var size = Form.Size;
        var old = Form; Form = null; old.Close();
        Form = new MainForm(this) { StartPosition = FormStartPosition.Manual, Location = loc, Size = size };
        Form.FormClosed += (_, _) => { Form = null; GC.Collect(); };
        Form.ShowPage(page); Form.Show();
    }

    Action _balloonClick;
    public void Notify(string title, string text, Action click = null)
    {
        _balloonClick = click;
        try { _tray.ShowBalloonTip(5000, title, text.Length > 200 ? text[..200] + "…" : text, ToolTipIcon.None); } catch { }
    }

    readonly HashSet<string> _notified = new();
    readonly HashSet<string> _logged = new();
    void OnIncoming(Incoming inc)
    {
        if (inc.State is XferState.Done or XferState.Failed or XferState.Rejected && _logged.Add(inc.Token))
            History.Add(new HistItem { Out = false, Bundle = inc.Bundle, Note = inc.Note, Xid = inc.Xid, Peer = inc.FromName ?? "", PeerId = inc.FromId, Title = inc.Title, Ok = inc.State == XferState.Done, Bytes = inc.Total,
                State = inc.State switch { XferState.Done => inc.RuleMissed ? L("받음 · 규칙 폴더를 쓸 수 없어 원래 폴더에", "Received · rule folder unavailable, saved to the usual one") : L("받음", "Received"), XferState.Rejected => L("거절함", "Declined"), _ => L("실패 ", "Failed ") + inc.Error },
                Paths = inc.Files.Where(f => f.SavedPath != null).Select(f => f.SavedPath).ToList() });
        if (inc.State == XferState.Done && _notified.Add(inc.Token))
        {
            string dir = Path.GetDirectoryName(inc.Files[0].SavedPath);
            Notify(L($"{inc.FromName} 에서 받음", $"Received from {inc.FromName}"), inc.Bundle != null ? inc.Bundle + (inc.Note != null ? "\n" + inc.Note : "") : inc.Files.Count == 1 ? inc.Files[0].Name : L($"{inc.Files.Count}개 파일 · {Net.NiceSize(inc.Total)}", $"{inc.Files.Count} files · {Net.NiceSize(inc.Total)}"),
                () => { if (inc.Files.Count == 1) { Node.Ledger.Opened(new[] { inc.Files[0].SavedPath }); Process.Start("explorer.exe", $"/select,\"{inc.Files[0].SavedPath}\""); } else OpenFolder(dir); });
        }
        Changed?.Invoke();
    }

    /// <summary>실험실 '짝지은 기기의 링크 바로 열기': 글 전체가 http(s) 주소 하나일 때만</summary>
    static bool IsSingleUrl(string t) => t != null && t.Length < 4000 && !t.Trim().Contains(' ') && !t.Trim().Contains('\n')
        && Uri.TryCreate(t.Trim(), UriKind.Absolute, out var u) && (u.Scheme == Uri.UriSchemeHttp || u.Scheme == Uri.UriSchemeHttps);

    void OnText(TextMsg m)
    {
        History.Add(new HistItem { Out = false, Peer = m.FromName ?? "", PeerId = m.FromId, Title = "✉ " + Short(m.Text), Ok = true, State = m.Clip ? L("클립보드", "Clipboard") : L("받은 글", "Text"), Text = m.Text.Length <= 20000 ? m.Text : null });
        if (!m.Clip && m.Trusted && S.Lab("lab.autoOpenLinks") && IsSingleUrl(m.Text))
        {
            OpenUrl(m.Text.Trim());
            Notify(L("링크를 열었습니다 · ", "Opened a link · ") + m.FromName, m.Text);
            Changed?.Invoke(); return;
        }
        if (m.Clip)
        {
            _lastClipSet = m.Text;
            try { Clipboard.SetText(m.Text); } catch { }
            Notify(L("클립보드 · ", "Clipboard · ") + m.FromName, m.Text);
        }
        else Notify(m.FromName + L(" 가 보낸 글", " sent text"), m.Text + L("\n(누르면 복사)", "\n(click to copy)"), () => { try { Clipboard.SetText(m.Text); } catch { } });
        Changed?.Invoke();
    }

    // 클립보드 동기화: 바뀌면 짝지은 기기 중 지금 보이는 곳으로
    void OnClipboard()
    {
        if (!S.ClipSync) return;
        string t; try { if (!Clipboard.ContainsText()) return; t = Clipboard.GetText(); } catch { return; }
        if (string.IsNullOrEmpty(t) || t == _lastClipSet || t.Length > 200_000) return;
        _lastClipSet = t;
        var targets = Node.Disc.Peers.Where(p => S.Trusted.Any(x => x.Id == p.Id)).ToList();
        foreach (var p in targets) _ = Client.SendText(S, p.BaseUrl, p.Id, t, true).ContinueWith(_ => { });
    }

    /// <summary>파일 보내기 (진행은 Outgoing 에). names: 받는 쪽에 알릴 이름 (폴더 구조). 기록의 '취소'로 멈춤</summary>
    public async Task<OutXfer> SendTo(string baseUrl, string peerId, string name, List<string> files, List<string> names = null, SendInfo info = null, bool resume = false)
    {
        if (files.Count == 0) return null;
        info ??= new SendInfo();
        var origFiles = files.ToList(); var origNames = names?.ToList();
        var x = new OutXfer { Info = info, To = name, Title = info.Title ?? (files.Count == 1 ? Path.GetFileName(files[0]) : L($"{files.Count}개 파일", $"{files.Count} files")), Total = files.Sum(f => new FileInfo(f).Length), State = L("수락 기다리는 중", "Waiting for them to accept") };
        Outgoing.Insert(0, x); Changed?.Invoke();
        string zip = null;
        try
        {
            // 실험실 '여러 파일을 zip 하나로': 10개 이상이면 묶어서 한 번에
            if (S.Lab("lab.zipMany") && files.Count >= 10)
            {
                x.State = L("zip 으로 묶는 중", "Zipping");
                Changed?.Invoke();
                (zip, string zipName) = await Task.Run(() => MakeZip(files, names, x.Cts.Token));
                files = new List<string> { zip }; names = new List<string> { zipName };
                x.Title = zipName + L($" ({x.Title})", $" ({x.Title})"); x.Total = new FileInfo(zip).Length;
                x.State = L("수락 기다리는 중", "Waiting for them to accept"); Changed?.Invoke();
            }
            // 끊기면: 짝지은 1.11.0 이상 기기와는 길을 다시 찾아 받은 데부터 이어서, 그 밖에는 실험실 '끊기면 다시 보내기' 를 켰을 때만 (Client.Deliver)
            await Client.Deliver(S, baseUrl, peerId, files, names, info, (d, t, what) => Post(() => { if (!x.Active) return; if (d > 0 && x.SendStarted == default) { x.SendStarted = DateTime.Now; x.SentAtStart = d; } x.Sent = d; x.State = d > 0 || info.Token != null ? L("보내는 중", "Sending") : L("수락 기다리는 중", "Waiting for them to accept"); Changed?.Invoke(); }),
                m => Post(() => { if (x.Active) { x.State = m; Changed?.Invoke(); } }), x.Cts.Token, resume, () => Node.Disc.Peers.FirstOrDefault(p => p.Id == peerId)?.BaseUrl);
            x.Done = true; x.State = L("보냄", "Sent"); x.Sent = x.Total;
        }
        catch (Exception) when (x.Cts.IsCancellationRequested) { x.Failed = true; x.State = L("취소함", "Cancelled"); }
        catch (Exception ex) { x.Failed = true; x.NetLost = Client.IsNetError(ex); x.State = L("실패: ", "Failed: ") + ex.Message; }
        finally { if (zip != null) try { File.Delete(zip); } catch { } }
        History.Add(new HistItem { Out = true, Peer = name, PeerId = peerId, Title = x.Title, Ok = x.Done, State = x.State, Bytes = x.Total, Paths = origFiles, Names = origNames, Bundle = info.Title, Note = info.Note, Xid = info.Xid, Token = info.Token, Base = baseUrl,
            CanTake = info.Token != null && info.Can.Contains("recall"), CanGoOn = x.NetLost && zip == null && info.Can.Contains("part") && S.Trusted.Any(t => t.Id == peerId) });
        if (Form == null || !Form.Visible || Form.WindowState == FormWindowState.Minimized || !Form.ContainsFocus)
            Notify(x.Done ? L($"{name} 에게 보냈습니다", $"Sent to {name}") : L($"{name} 에게 보내지 못했습니다", $"Could not send to {name}"), x.Title + (x.Done ? "" : " · " + x.State), () => ShowMain("home"));
        Changed?.Invoke();
        return x;
    }

    public static string Short(string t) => (t.Length > 40 ? t[..40] + "…" : t).Replace("\r", "").Replace('\n', ' ');

    /// <summary>글 보내기 (기록 · 진행은 Outgoing 에)</summary>
    public async Task SendText(string baseUrl, string peerId, string name, string text)
    {
        var x = new OutXfer { To = name, Title = "✉ " + Short(text), State = L("보내는 중", "Sending") };
        Outgoing.Insert(0, x); Changed?.Invoke();
        try { await Client.SendText(S, baseUrl, peerId, text); x.Done = true; x.State = L("보냄", "Sent"); }
        catch (Exception ex) { x.Failed = true; x.State = L("실패: ", "Failed: ") + ex.Message; }
        History.Add(new HistItem { Out = true, Peer = name, PeerId = peerId, Title = x.Title, Ok = x.Done, State = x.State, Text = text.Length <= 20000 ? text : null });
        Changed?.Invoke();
    }

    /// <summary>여러 기기에 한 번에: 기기마다 따로 (하나가 실패해도 나머지는 계속)</summary>
    public Task SendMany(IEnumerable<Peer> peers, List<string> files, List<string> names, string text, string title = null, string note = null) =>
        Task.WhenAll(peers.Select(async p =>
        {
            if (!string.IsNullOrEmpty(text)) await SendText(p.BaseUrl, p.Id, p.Name, text);
            if (files.Count > 0) await SendTo(p.BaseUrl, p.Id, p.Name, files.ToList(), names?.ToList(), new SendInfo { Title = title, Note = note });
        }));

    /// <summary>파일들을 임시 zip 하나로 (같은 폴더 구조, 이미 압축된 사진 · 동영상은 저장만)</summary>
    static (string path, string name) MakeZip(List<string> files, List<string> names, CancellationToken ct)
    {
        var entries = files.Select((f, i) => names != null && i < names.Count && !string.IsNullOrEmpty(names[i]) ? names[i] : Path.GetFileName(f)).ToList();
        var tops = entries.Select(e => e.Contains('/') ? e[..e.IndexOf('/')] : null).Distinct().ToList();
        string zipName = (tops.Count == 1 && tops[0] != null ? tops[0] : $"PassOver-{files.Count}-{DateTime.Now:yyyyMMdd-HHmmss}") + ".zip";
        string dir = Path.Combine(Path.GetTempPath(), "PassOver-zip", Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(dir);
        string path = Path.Combine(dir, zipName);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var packed = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".jpg", ".jpeg", ".png", ".gif", ".webp", ".heic", ".mp4", ".mov", ".mkv", ".webm", ".mp3", ".m4a", ".aac", ".ogg", ".zip", ".7z", ".rar", ".gz", ".apk" };
        using (var z = System.IO.Compression.ZipFile.Open(path, System.IO.Compression.ZipArchiveMode.Create))
            for (int i = 0; i < files.Count; i++)
            {
                ct.ThrowIfCancellationRequested();
                string e = entries[i];
                for (int n = 2; !seen.Add(e); n++) e = Path.ChangeExtension(entries[i], null) + $" ({n})" + Path.GetExtension(entries[i]);
                System.IO.Compression.ZipFileExtensions.CreateEntryFromFile(z, files[i], e, packed.Contains(Path.GetExtension(files[i])) ? System.IO.Compression.CompressionLevel.NoCompression : System.IO.Compression.CompressionLevel.Fastest);
            }
        return (path, zipName);
    }

    public static void OpenFolder(string dir) { try { Directory.CreateDirectory(dir); Process.Start("explorer.exe", $"\"{dir}\""); } catch { } }
    public static void OpenUrl(string u) { try { Process.Start(new ProcessStartInfo(u) { UseShellExecute = true }); } catch { } }

    // ── Windows 시작 · 탐색기 '보내기' ──
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    public static bool StartWithWindows
    {
        get { using var k = Registry.CurrentUser.OpenSubKey(RunKey); return k?.GetValue("PassOver") != null; }
        set
        {
            using var k = Registry.CurrentUser.CreateSubKey(RunKey);
            if (value) k.SetValue("PassOver", $"\"{Application.ExecutablePath}\" --tray"); else k.DeleteValue("PassOver", false);
        }
    }
    static string SendToLink => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.SendTo), "PassOver.lnk");
    /// <summary>옛 이름으로 만든 '보내기' 항목을 새 이름으로</summary>
    public static void OldSendTo()
    {
        try { string old = Path.Combine(Path.GetDirectoryName(SendToLink), "ShareNow.lnk"); if (File.Exists(old)) { InSendTo = true; if (InSendTo) File.Delete(old); } } catch { }
    }
    public static bool InSendTo
    {
        get => File.Exists(SendToLink);
        set
        {
            try
            {
                if (!value) { File.Delete(SendToLink); return; }
                dynamic wsh = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
                dynamic l = wsh.CreateShortcut(SendToLink);
                l.TargetPath = Application.ExecutablePath; l.Arguments = "--send"; l.IconLocation = Application.ExecutablePath + ",0"; l.Description = L("PassOver 로 보내기", "Send with PassOver");
                l.Save();
            }
            catch { }
        }
    }

    public void Shutdown()
    {
        if (!_shot) Commands.Stop();
        _labTimer?.Dispose(); _waitTimer?.Dispose(); _pairTimer?.Dispose();
        try { Hotspot.Stop().Wait(3000); } catch { }
        SysLabs.RestoreAll();
        SystemEvents.UserPreferenceChanged -= OnSystemTheme;
        _tray.Visible = false; _tray.Dispose();
        _clip.Dispose();
        Node.Dispose();
        Form?.Close();
        ExitThread();
    }
}

/// <summary>클립보드가 바뀌면 알림 (AddClipboardFormatListener)</summary>
sealed class ClipWatcher : NativeWindow, IDisposable
{
    [DllImport("user32.dll")] static extern bool AddClipboardFormatListener(IntPtr h);
    [DllImport("user32.dll")] static extern bool RemoveClipboardFormatListener(IntPtr h);
    readonly Action _changed; DateTime _last;
    public ClipWatcher(Action changed)
    {
        _changed = changed;
        CreateHandle(new CreateParams { Parent = new IntPtr(-3) });   // HWND_MESSAGE
        AddClipboardFormatListener(Handle);
    }
    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x031D && (DateTime.Now - _last).TotalMilliseconds > 300) { _last = DateTime.Now; try { _changed(); } catch { } }
        base.WndProc(ref m);
    }
    public void Dispose() { try { RemoveClipboardFormatListener(Handle); DestroyHandle(); } catch { } }
}
