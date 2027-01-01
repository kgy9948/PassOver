// 창: 보내기 · 받기와 기기 · 링크 · 글 · 설정. 하는 일은 모두 Hub 에
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using NowKit;
using NowKit.UI;
using ShareNow.App;

namespace ShareNow.Linux;

sealed class MainWindow : KitWindow
{
    static string W(string ko, string en) => I18n.Keep(Net.T(ko, en));
    readonly Hub H; Settings S => H.S; Node N => H.Node; ClipWatch _clip;
    // 올려 둔 것 · 쓰던 글 (페이지를 새로 그려도 남음)
    readonly FolderList _staged = new(); readonly HashSet<string> _have = new(); long _bytes; int _reading; string _text = "", _title = "", _note = "", _pairAt = "", _pairPin = "", _addr = "", _share = "", _find = ""; bool _all; bool _bundle, _inFolder = true;
    /// <summary>지금 페이지에서 글만 바꿔 끼울 것 (진행률) · 페이지의 짜임이 바뀌었는지</summary>
    readonly List<Action> _live = new(); string _sig; bool _queued;
    (string name, string cmd)? _fw; bool _tray;

    public MainWindow()
    {
        Net.En = I18n.En; H = Shot.On ? Demo.Hub() : new Hub(); _tray = Shot.On || Tray.Available;
        AddPage("home", "보내기", "send", Home); AddPage("devices", "받기 · 기기", "download", Devices); AddPage("links", "QR · 링크", "link", Links); AddPage("texts", "글 · 클립보드", "text", Texts); ExtraSettings = More; Labs = LabCard; AddSettingsPage();
        H.Changed += Soon; H.Toast += Toast; H.Ask = AskUser; H.PutClip = PutClip; H.Watching = () => IsVisible && IsActive && WindowState != WindowState.Minimized;
        DragDrop.SetAllowDrop(this, true); AddHandler(DragDrop.DragOverEvent, (s, e) => { e.DragEffects = e.DataTransfer.Contains(DataFormat.File) && Body.IsEnabled ? DragDropEffects.Copy : DragDropEffects.None; e.Handled = true; });
        AddHandler(DragDrop.DropEvent, (s, e) => { var f = e.DataTransfer.TryGetFiles()?.Select(x => x.Path is { IsAbsoluteUri: true, IsFile: true } u ? u.LocalPath : null).Where(x => x != null).ToList(); if (f?.Count > 0) { ShowPage("home"); _ = Stage(f); } });
        Closing += (s, e) => { if (!Shot.On && !e.Cancel && !(HideOnClose && e.CloseReason is WindowCloseReason.WindowClosing)) Down(); };   // 열어 둔 공유기 포트도 여기서 닫음
        PropertyChanged += (s, e) => { if (e.Property == IsVisibleProperty && IsVisible) Soon(); };   // 숨어 있던 동안 바뀐 것
        Shot.Scenes["ask"] = w => { _ = AskUser(Demo.Ask(N)); return Task.CompletedTask; };
    }
    bool _down; void Down() { if (_down) return; _down = true; _clip?.Dispose(); H.Stop(); }
    public override bool HideOnClose => _tray && Kit.GetBool("tray.stay", true);
    protected override bool MustAsk => H.Busy;
    protected override Task<bool> AskLeave() { NowApp.ShowMain(); return AskLeave_(); }
    Task<bool> AskLeave_() => Dialogs.Confirm(this, W("파일을 주고받는 중입니다.\n\n지금 끝내면 멈춥니다. 짝지은 기기와 주고받던 큰 파일은 나중에 이어서 할 수 있습니다.", "A transfer is running.\n\nQuitting now stops it. Big files to or from a paired device can continue later."), W("끝내기", "Quit"), W("계속하기", "Keep going"));
    public override string UpdateBlock => H.Busy ? W("파일을 주고받는 중입니다. 전송이 끝난 뒤 업데이트하세요.", "A transfer is running. Update after it finishes.") : null;
    protected override void OnRebuild() { Net.En = I18n.En; S.Lang = Kit.Get("lang", "auto"); Save(); MakeTray(); FileMenuAgain(); }

    protected override async Task OnReady()
    {
        await H.Start(); MakeTray(); FileMenuAgain(); Take(NowApp.Args); ClipOn(); _fw = await Task.Run(H.Firewall); Soon();
        if (H.Daemon) Banner(W("이 컴퓨터에서 명령줄 데몬(passover daemon)이 이미 받고 있습니다. 이 창에서는 보내기만 합니다.", "The command line daemon (passover daemon) is already receiving on this computer. This window only sends."), (W("이 앱이 받기", "Receive in this app"), () => _ = TakeOverDaemon(), true));
        if (S.Trusted.Count > 0 && !S.PairsLooked && !IsActive) Notify.Send(W("짝지은 기기를 확인해 주세요", "Please check your paired devices"), W("PassOver 창에 목록이 있습니다", "The list is in the PassOver window"));
    }
    async Task TakeOverDaemon()
    {
        if (!await Dialogs.Confirm(this, W("로그인할 때 켜지는 데몬(systemd 사용자 서비스 passover)을 끄고, 이 앱이 켜져 있는 동안 받습니다.\n\n다시 데몬으로 받으려면 터미널에서 'passover service install' 을 쓰세요.", "The daemon that starts at login (systemd user service passover) is switched off, and this app receives while it is open.\n\nTo go back to the daemon, run 'passover service install' in a terminal."), W("이 앱이 받기", "Receive in this app"))) return;
        await Task.Run(() => { foreach (var u in new[] { "passover", "sharenow" }) Kit.Run("systemctl", new[] { "--user", "disable", "--now", u + ".service" }, out _, 15000); }); await Task.Delay(500); N.Disc.Dispose(); NowApp.Restart();
    }
    void MakeTray() { if (_tray && HideOnClose && !Shot.On) Tray.Show("PassOver", NowApp.ShowMain, ("열기", NowApp.ShowMain), ("받은 폴더 열기", () => OpenDir(S.SaveDir)), (N.Receiving ? "받기 멈추기" : "다시 받기", () => { N.Receiving = !N.Receiving; MakeTray(); Soon(); }), (null, null), ("끝내기", Quit)); else if (!Shot.On) Tray.Hide(); }

    // ── 다른 프로그램 · 파일 관리자에서 ──
    public override void OnSecondInstance(string cwd, string[] args) => Take(args, cwd);
    void Take(string[] args, string cwd = null)
    {
        int i = Array.IndexOf(args, "--send"); var l = (i >= 0 ? args.Skip(i + 1) : args.Where(a => !a.StartsWith("--"))).Select(a => { try { return a.StartsWith("file://") ? new Uri(a).LocalPath : Path.GetFullPath(a, cwd ?? Environment.CurrentDirectory); } catch (Exception e) when (e is UriFormatException or ArgumentException) { return null; } }).Where(p => p != null && (File.Exists(p) || Directory.Exists(p))).ToList();
        if (l.Count > 0) { ShowPage("home"); _ = Stage(l); }
    }
    static readonly FmItem[] MenuItems = { new() { Id = "send", Text = "PassOver 로 보내기", Args = new[] { "--send" } } };
    static void FileMenuSet(bool on) { Kit.Set("shell.menu", on); FileMenu.Set(on, MenuItems, Array.Empty<string>(), Array.Empty<string>()); Kit.Set("shell.at", At); }
    static string At => Kit.LaunchPath + "|" + I18n.En + "|" + Kit.Version + "|" + string.Join(",", FileMenu.Found);
    /// <summary>켜 둔 메뉴만: 앱을 옮겼거나 언어 · 버전이 바뀌었으면 다시 씀</summary>
    static void FileMenuAgain() { if (Shot.On || !Kit.GetBool("shell.menu", false) || Kit.Get("shell.at") == At) return; try { FileMenuSet(true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Kit.Log("파일 관리자 메뉴: " + e.Message); } }

    // ── 화면 갱신: 짜임이 그대로면 글만, 바뀌면 페이지를 새로 ──
    long _typed;
    async void Soon()
    {
        if (_queued) return; _queued = true; await Task.Delay(180); if (IsVisible && Sig(Page) != _sig) while (Environment.TickCount64 - _typed < 1500) await Task.Delay(300);   // 한글을 짜 맞추는 중에 페이지를 바꾸지 않게
        _queued = false; if (!IsVisible) return; string s = Sig(Page); if (s != _sig) Again_(); else foreach (var a in _live.ToArray()) a(); Badge("home", H.Out.Count(x => x.Active) is > 0 and var n ? n.ToString() : null);
    }
    /// <summary>페이지를 새로 그려도 쓰던 칸에 커서가 남게</summary>
    void Again_()
    {
        List<TInput> All() => Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(Body).OfType<TInput>().ToList(); var was = All(); int i = was.FindIndex(x => x.IsFocused), at = i < 0 ? 0 : was[i].CaretIndex; string hint = i < 0 ? null : was[i].PlaceholderText; RefreshPage(); if (i < 0) return;
        Dispatcher.UIThread.Post(() => { var now = All(); var t = now.Count > i && now[i].PlaceholderText == hint ? now[i] : now.FirstOrDefault(x => x.PlaceholderText == hint); if (t == null || !Body.IsEnabled) return; t.Focus(); t.CaretIndex = Math.Min(at, t.Text?.Length ?? 0); }, DispatcherPriority.Loaded);
    }
    string Sig(string page) => page switch
    {
        "home" => string.Join("|", N.Disc.Peers.Select(p => p.Id + p.Name + p.BaseUrl + Paired(p.Id))) + "·" + string.Join("|", S.Trusted.Select(t => t.Id)) + "·" + _staged.Files.Count + "," + _reading + "·" + string.Join("|", H.Out.Where(x => x.Active).Select(x => x.GetHashCode())) + "·" + string.Join("|", Coming.Select(x => x.Token + x.State)) + "·" + string.Join("|", H.Wait.Items.Select(w => w.Id + w.Hold + w.HoldText + H.WaitSending.Contains(w.Id))) + "·" + string.Join("|", History.Items.Take(_all ? 200 : 15).Select(h => h.GetHashCode() + h.State + h.CanTake + h.CanGoOn + h.Keeper)) + S.PairsLooked + _find + _all,
        "devices" => H.Broken + H.Daemon + N.MainUrl() + N.CurrentPin() + string.Join("|", S.Trusted.Select(t => t.Id + t.Locks + t.Fresh + On(t.Id))) + S.Keep + S.Hidden + string.Join("|", N.Keeper.Items.Select(x => x.Xid + x.Hold)) + "·" + string.Join("|", S.ManualPeers) + N.Upnp.Status + S.Upnp + N.Receiving + _fw + string.Join("|", N.Pairs.List.Select(p => p.Id + p.State + p.Dir + p.Last.Ticks + p.LastNote)),
        "links" => string.Join("|", N.Shares.Select(s => s.Token + s.Downloads)), "texts" => N.Inbox.Count + "·" + string.Join("|", N.Disc.Peers.Select(p => p.Id + p.Name)) + S.ClipSync, _ => page,
    };
    List<Incoming> Coming => N.Transfers.Where(x => x.State is XferState.Receiving).ToList();
    bool Paired(string id) => S.Trusted.Any(t => t.Id == id); bool On(string id) => N.Disc.Peers.Any(p => p.Id == id);
    void Begin(string page) { _live.Clear(); _sig = Sig(page); }
    static void OpenDir(string d) { try { Directory.CreateDirectory(d); Kit.Open(d); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Kit.Log("폴더 열기: " + e.Message); } }
    /// <summary>설정을 적고, 데몬이 받고 있으면 데몬도 다시 읽게</summary>
    void Save() { S.Save(); if (H.Daemon) _ = H.Reload(); }
    static TCheck Sw(string text, bool on, Action<bool> set) { var c = new TCheck(text) { Checked = on }; c.CheckedChanged += (s, e) => set(c.Checked); return c; }
    TInput In(double w, string hint, string value, Action<string> set, int lines = 1) { var i = new TInput(w, hint, value, lines); i.TextChanged += (s, e) => { if (i.IsFocused) _typed = Environment.TickCount64; set(i.Text ?? ""); }; return i; }
    static string Pct(long a, long b) => b <= 0 ? "" : a * 100 / b + "%";

    // ───────────── 보내기 ─────────────
    void Home(StackPanel f)
    {
        Begin("home"); var peers = N.Disc.Peers;
        Header(f, "보내기", peers.Count > 0 ? W($"주변 기기 {peers.Count}대", peers.Count == 1 ? "1 device nearby" : $"{peers.Count} devices nearby") : W("파일을 끌어다 놓고, 보낼 곳을 누르세요. 받는 쪽에 앱이 없어도 됩니다.", "Drop files, then choose where to send them. The other side doesn't need the app."));
        if (!S.PairsLooked && S.Trusted.Count > 0) f.Children.Add(LookCard());
        // 올려 둔 것
        var c = new TCard("보낼 것"); int n = _staged.Files.Count;
        c.Full(Raw.Text(_reading > 0 ? W("폴더를 읽는 중…", "Reading the folder…") : n == 0 ? W("여기에 파일 · 폴더를 끌어다 놓거나 고르세요.", "Drop files or folders here, or choose them.") : W($"{n}개", $"{n} file(s)") + " · " + Net.NiceSize(_bytes) + " — " + string.Join(", ", _staged.Files.Take(4).Select(Path.GetFileName)) + (n > 4 ? " …" : ""), n == 0));
        if (_staged.Skipped.Count > 0) c.Full(L.Note(W($"열 수 없어 빠지는 것 {_staged.Skipped.Count}개: ", $"{_staged.Skipped.Count} can't be opened and will be missing: ") + FolderList.Some(_staged.Skipped), true));
        if (_staged.Links.Count > 0) c.Full(Raw.Text(W($"폴더 바로가기는 따라가지 않습니다 ({_staged.Links.Count}개): ", $"Links to folders are not followed ({_staged.Links.Count}): ") + FolderList.Some(_staged.Links), true));
        c.Full(L.Row(new TButton("파일 고르기", BtnKind.Normal, "file", () => _ = PickFiles()), new TButton("폴더 고르기", BtnKind.Normal, "folder", () => _ = PickFolder()), n > 0 ? new TButton("비우기", BtnKind.Ghost, "close", () => { Clear(); RefreshPage(); }) : null, _bundle ? null : new TButton("묶음 이름 · 메모 붙이기", BtnKind.Ghost, "edit", () => { _bundle = true; RefreshPage(); })));
        c.Full(In(620, W("보낼 글 · 링크 (선택)", "Text or link to send (optional)"), _text, t => _text = t, 3));
        if (_bundle) c.Full(L.Row(In(220, W("묶음 이름 (예: 여름 여행)", "Bundle name (e.g. Summer trip)"), _title, t => _title = t), In(320, W("메모 (받는 쪽에 함께 보임)", "Note (shown to the receiver)"), _note, t => _note = t)), L.Row(Sw("이 이름의 폴더에 담기", _inFolder, v => _inFolder = v), new TButton("빼기", BtnKind.Ghost, null, () => { _bundle = false; _title = _note = ""; RefreshPage(); })));
        c.Full(Sw("상대에게 이미 똑같이 있는 파일은 빼고 보내기 (짝지은 기기)", S.SkipSame, v => { S.SkipSame = v; Save(); })); f.Children.Add(c);
        // 보낼 곳
        var to = new TCard("보낼 곳", "누르면 올려 둔 것을 보냅니다."); var g = new TGrid(230); foreach (var p in peers) g.Children.Add(Tile(p.Name, (Paired(p.Id) ? W("짝지음 · ", "Paired · ") : "") + p.Addr + (p.Via.Length > 0 ? " · " + (p.Via == "인터넷" ? W("인터넷", "internet") : p.Via) : ""), p.Os == "android" ? "phone" : "monitor", true, () => _ = SendTo(p)));
        foreach (var t in S.Trusted.Where(t => peers.All(p => p.Id != t.Id)).Take(12)) g.Children.Add(Tile(t.Name, W("켜지면 보내기", "Send when it's on"), "clock", false, () => _ = Later(t))); g.Children.Add(Tile("QR · 링크", W("앱 없이 브라우저로", "In a browser, no app"), "link", true, () => _ = MakeLink()));
        if (peers.Count > 1) g.Children.Add(Tile("여러 기기로…", W("골라서 한 번에", "Pick, send at once"), "users", true, () => _ = SendMany())); to.Full(g);
        if (peers.Count == 0 && S.Trusted.Count == 0) to.Full(Raw.Text(W("주변에 PassOver 기기가 아직 없습니다. 상대 기기에서 PassOver 를 켜세요. 안 보이면 '받기 · 기기' 에서 방화벽과 주소를 살펴보세요.", "No PassOver devices nearby yet. Open PassOver on the other device. If it doesn't show up, look at the firewall and addresses under 'Receive · Devices'."), true)); f.Children.Add(to);
        Running_(f); Waiting_(f); History_(f);
    }
    static Control Tile(string name, string sub, string icon, bool on, Action act)
    {
        var t = new StackPanel { Spacing = 1, Children = { new TextBlock { Text = I18n.Exactly(name), FontSize = T.FontSize, FontWeight = FontWeight.SemiBold, Foreground = on ? T.Text : T.SubText, TextTrimming = TextTrimming.CharacterEllipsis }, new TextBlock { Text = sub, FontSize = T.Small, Foreground = T.SubText, TextTrimming = TextTrimming.CharacterEllipsis } } };
        var d = new DockPanel(); var i = new TIcon(icon, 22, on ? T.Accent : T.SubText) { Margin = new Thickness(0, 0, 12, 0) }; DockPanel.SetDock(i, Dock.Left); d.Children.Add(i); d.Children.Add(t);
        var b = new TButton("", BtnKind.Normal, null, act) { Content = d, Height = 62, HorizontalAlignment = HorizontalAlignment.Stretch, Padding = new Thickness(14, 0) }; b.TemplateApplied += (s, e) => { if (e.NameScope.Find("PART_ContentPresenter") is Avalonia.Controls.Presenters.ContentPresenter c) c.HorizontalContentAlignment = HorizontalAlignment.Stretch; }; Avalonia.Automation.AutomationProperties.SetName(b, I18n.Exactly(name) + ", " + sub); return b;
    }
    TCard LookCard()
    {
        var c = new TCard("짝지은 기기를 확인해 주세요", "아래 기기는 묻지 않고 이 컴퓨터로 보낼 수 있습니다. 모르는 기기가 있으면 짝을 끊으세요.");
        foreach (var t in S.Trusted.OrderByDescending(Settings.PairedFromHere)) { bool here = Settings.PairedFromHere(t); c.Full(L.Split(L.Stack(Raw.Color_(t.Name, here ? T.Danger : T.Text, true), Raw.Text(here ? W("이 컴퓨터 안에서 짝지은 것입니다. 직접 하지 않았다면 끊으세요.", "Paired from inside this computer. Unpair it unless you did that yourself.") : t.Addr ?? "", true)), new TButton("짝 끊기", BtnKind.Normal, "trash", () => Unpair(t)))); }
        return c.Full(new TButton("확인했습니다", BtnKind.Primary, "check", () => { S.PairsLooked = true; Save(); RefreshPage(); }));
    }
    void Unpair(TrustedPeer t) { S.Trust(l => l.Where(x => x.Id != t.Id)); if (S.Trusted.Count == 0) { S.PairsLooked = true; Save(); } RefreshPage(); }

    void Running_(StackPanel f)
    {
        var o = H.Out.Where(x => x.Active).ToList(); var i = Coming; if (o.Count + i.Count == 0) return; var c = new TCard("지금 주고받는 것");
        foreach (var x in o) { var t = L.Text("", true); var b = new TProgress(); void Up() { t.Text = x.State + (x.Began != default ? $" · {Pct(x.Sent, x.Total)} · {Net.NiceSize(x.Sent)} / {Net.NiceSize(x.Total)}" + Rate(x.Speed, x.Total - x.Sent) : ""); b.Value = x.Began == default ? -1 : x.Total == 0 ? 1 : (double)x.Sent / x.Total; } Up(); _live.Add(Up); c.Full(L.Split(L.Stack(Raw.Bold("↑ " + x.Title + " → " + x.To), t), new TButton("취소", BtnKind.Normal, "close", () => { x.State = W("취소하는 중", "Cancelling"); x.Cts.Cancel(); Up(); })), b); }
        foreach (var x in i) { var t = L.Text("", true); var b = new TProgress(); void Up() { t.Text = W("받는 중", "Receiving") + $" · {Pct(x.Received, x.Total)} · {Net.NiceSize(x.Received)} / {Net.NiceSize(x.Total)}" + Rate(x.Speed, x.Total - x.Received); b.Value = x.Total == 0 ? 1 : (double)x.Received / x.Total; } Up(); _live.Add(Up); c.Full(L.Stack(Raw.Bold((x.For != null ? "⇪ " + x.Title + " · " + x.FromName + " → " + x.For.Name : "↓ " + x.Title + " ← " + x.FromName)), t), b); }
        f.Children.Add(c);
    }
    static string Rate(double s, long left) => s <= 0 ? "" : $" · {Net.NiceSize((long)s)}/s · " + W("남은 시간 ", "") + Net.NiceEta(left / s, Net.En) + W("", " left");

    void Waiting_(StackPanel f)
    {
        var l = H.Wait.Items; if (l.Count == 0) return; var c = new TCard("켜지면 보낼 것", "상대 기기가 켜지면 알아서 보냅니다. 파일은 복사해 두지 않으니 있던 자리에 그대로 두세요.");
        foreach (var w in l)
        {
            bool busy = H.WaitSending.Contains(w.Id), stop = w.Hold.Length > 0; var b = new List<Control>(); void Go() { if (!w.TakeAsIs()) H.Wait.Remove(w); else { H.Wait.Save(); _ = H.Waiting(true); } }
            if (!busy) { string t = w.Hold switch { "changed" => W("바뀐 대로 보내기", "Send the new version"), "gone" => W("남은 것만 보내기", "Send what is left"), "no" or "fail" => W("다시 해 보기", "Try again"), _ => null }; if (t != null) b.Add(new TButton(t, BtnKind.Primary, null, Go)); if (w.Hold == "old") b.Add(new TButton("지금 보내기", BtnKind.Primary, null, () => { if (N.Disc.Peers.FirstOrDefault(p => p.Id == w.PeerId) is { } p && w.TakeAsIs()) _ = H.SendWaiting(w, p.BaseUrl); else Toast(W("그 기기가 지금 보이지 않습니다", "That device isn't visible now")); })); b.Add(new TButton("빼기", BtnKind.Ghost, "trash", () => { H.Wait.Remove(w); if (w.Started) _ = Task.Run(async () => { if (await Client.FindRoute(S, w.PeerId) is { } r) await Client.Drop(S, r.url, w.PeerId, w.Xid); }); })); }
            c.Full(L.Split(L.Stack(Raw.Bold(w.Label + " → " + w.PeerName), Raw.Color_(busy ? W("보내는 중", "Sending") : Hub.WaitText(w), stop ? T.Danger : T.SubText)), b.ToArray()));
        }
        f.Children.Add(c);
    }
    void History_(StackPanel f)
    {
        var c = new TCard("주고받은 기록"); var found = History.Items.Where(h => _find.Trim().Length == 0 || h.Has(_find)).ToList(); var l = found.Take(_all ? 200 : 15).ToList();
        if (History.Items.Count > 3) c.Full(In(300, W("기록에서 찾기 (이름 · 기기 · 글)", "Find in the history (name, device, text)"), _find, t => { _find = t; _all = false; Soon(); }));
        if (l.Count == 0 && _find.Length > 0) c.Full(Raw.Text(W("찾는 기록이 없습니다", "Nothing found in the history"), true)); else if (l.Count == 0) c.Full(Raw.Text(W("아직 주고받은 것이 없습니다", "Nothing sent or received yet"), true));
        foreach (var h in l)
        {
            var b = new List<Control>(); bool there = h.Paths.Count > 0 && h.Paths.Take(50).All(File.Exists);
            if (h.Out && h.CanGoOn && h.Paths.Count > 0) b.Add(new TButton(h.Token != null ? "켜지면 이어 보내기" : "켜지면 보내기", BtnKind.Normal, "refresh", () => H.GoOnLater(h))); if (h.Out && h.CanTake && h.Ok && DateTime.Now - h.T < Node.RecallFor) b.Add(new TButton("거두기…", BtnKind.Ghost, "back", () => _ = TakeBack(h)));
            if (h is { Out: true, Keeper: not null }) b.Add(new TButton("도로 물리기", BtnKind.Ghost, "back", () => _ = TakeKept(h))); if (h.Out && there) b.Add(new TButton("다시", BtnKind.Ghost, "plus", () => Again(h))); if (h.Out && h.Text != null) b.Add(new TButton("다시 쓰기", BtnKind.Ghost, "edit", () => { _text = h.Text; RefreshPage(); }));
            if (!h.Out && h.Ok && h.Paths.Any(File.Exists)) b.Add(new TButton("열기", BtnKind.Ghost, "folder", () => { N.Ledger.Opened(h.Paths); Kit.Reveal(h.Paths.First(File.Exists)); })); if (!h.Out && h.Text != null) b.Add(new TButton("복사", BtnKind.Ghost, "copy", () => { _ = NowApp.Copy(h.Text); Toast(W("복사했습니다", "Copied")); }));
            string when = h.T.Date == DateTime.Today ? h.T.ToString("HH:mm") : h.T.ToString("M/d HH:mm"); c.Full(L.Split(L.Stack(Raw.Color_((h.Out ? "↑ " : "↓ ") + h.Title + (h.Out ? " → " : " ← ") + h.Peer, h.Ok ? T.Text : T.Danger), Raw.Text(when + " · " + h.State + (h.Ok && h.Bytes > 0 ? " · " + Net.NiceSize(h.Bytes) : "") + (h.Note != null ? "\n“" + Hub.Short(h.Note) + "”" : ""), true)), b.ToArray()));
        }
        c.Full(L.Row(new TButton("받은 폴더 열기", BtnKind.Normal, "folder", () => OpenDir(S.SaveDir)), found.Count > l.Count ? new TButton("더 보기", BtnKind.Normal, null, () => { _all = true; RefreshPage(); }) : null, l.Count > 0 ? new TButton("기록 지우기", BtnKind.Ghost, "trash", () => { History.Clear(); RefreshPage(); }) : null)); f.Children.Add(c);
    }
    async Task TakeBack(HistItem h)
    {
        try
        {
            var r = await H.Recall(h, false); string t = r.Off ? W("상대 기기에서 거두기를 꺼 두었습니다.", "Taking back is switched off on the other device.") : r.Late ? W("보낸 지 하루가 지나 거둘 수 없습니다.", "More than a day has passed, so nothing can be taken back.") : W($"아직 열지 않은 {r.Taken}개를 상대 기기에서 지울 수 있습니다.", $"{r.Taken} not opened yet can be deleted on the other device.") + (r.Opened + r.Changed + r.Gone > 0 ? "\n" + W($"이미 엶 {r.Opened} · 고침 {r.Changed} · 그 자리에 없음 {r.Gone}", $"opened {r.Opened} · edited {r.Changed} · not there {r.Gone}") : "") + "\n\n" + W("PassOver 로 열었는지만 알 수 있습니다. 다른 프로그램에서 보았거나 복사해 둔 것은 거둘 수 없습니다.", "Only opening through PassOver is known. What was viewed in another program or copied elsewhere can't be taken back.");
            if (r.Off || r.Late || r.Taken == 0) { await Dialogs.Info(this, t); return; } if (!await Dialogs.Confirm(this, h.Title + " → " + h.Peer + "\n\n" + t, W($"{r.Taken}개 거두기", $"Take back {r.Taken}"), danger: true)) return; r = await H.Recall(h, true); Toast(W($"{r.Taken}개를 거두었습니다", $"Took back {r.Taken}"));
        }
        catch (Exception e) { await Dialogs.Error(this, Client.Why(e)); }
    }
    void Again(HistItem h) { if (h.Paths.FirstOrDefault(p => !File.Exists(p)) is { } lost) { _ = Dialogs.Info(this, W("원본이 그 자리에 없습니다: ", "The original is no longer there: ") + Path.GetFileName(lost)); return; } for (int i = 0; i < h.Paths.Count; i++) Add(h.Paths[i], h.Names != null && i < h.Names.Count ? h.Names[i] : null); RefreshPage(); }

    void Add(string path, string name) { if (!_have.Add(path)) return; _staged.Files.Add(path); _staged.Names.Add(name); try { _bytes += new FileInfo(path).Length; } catch (IOException) { } }
    void Clear() { foreach (var l in new[] { _staged.Files, _staged.Names, _staged.Empty, _staged.Skipped, _staged.Links }) l.Clear(); _have.Clear(); _bytes = 0; }
    async Task Stage(List<string> paths)
    {
        _reading++; Soon();
        try { var r = await Task.Run(() => { var l = new FolderList(); foreach (var p in paths) if (Directory.Exists(p)) l.Add(p); else { l.Files.Add(p); l.Names.Add(null); } return l; }); for (int i = 0; i < r.Files.Count; i++) Add(r.Files[i], r.Names[i]); _staged.Empty.AddRange(r.Empty.Except(_staged.Empty)); _staged.Skipped.AddRange(r.Skipped.Except(_staged.Skipped)); _staged.Links.AddRange(r.Links.Except(_staged.Links)); }
        catch (Exception e) { await Dialogs.Error(this, e.Message); }
        finally { _reading--; RefreshHome(); }
    }
    void RefreshHome() { if (Page == "home") RefreshPage(); }
    async Task PickFiles() { var l = await Files.Open(this, W("보낼 파일", "Files to send"), true); if (l?.Length > 0) await Stage(l.ToList()); }
    async Task PickFolder() { var d = await Files.Folder(this, W("보낼 폴더", "Folder to send")); if (d != null) await Stage(new() { d }); }
    /// <summary>올려 둔 것을 꺼냄 (아무것도 없으면 고르게 함)</summary>
    async Task<(List<string> files, List<string> names, SendInfo info, string text)?> TakeStaged()
    {
        if (_staged.Files.Count == 0 && _text.Trim().Length == 0) await PickFiles(); while (_reading > 0) await Task.Delay(100); string text = _text.Trim(); if (_staged.Files.Count == 0 && text.Length == 0) return null;
        var files = _staged.Files.ToList(); var names = _staged.Names.ToList(); string t = Net.OneLine(_title, 80), d = _bundle && t != null && _inFolder ? Net.SafeName(t) + "/" : ""; if (d.Length > 0) for (int i = 0; i < names.Count; i++) names[i] = d + (names[i] ?? Path.GetFileName(files[i]));
        var info = new SendInfo { Title = _bundle ? t : null, Note = _bundle ? Net.Clip(_note, 1000) : null, Dirs = _staged.Empty.Select(x => d + x).ToList(), Missing = _staged.Skipped.ToList() }; Clear(); _text = _title = _note = ""; _bundle = false; RefreshHome(); return (files, names, info, text);
    }
    async Task SendTo(Peer p) { if (await TakeStaged() is not { } x) return; await One(p, x.files, x.names, x.info, x.text); }
    async Task One(Peer p, List<string> files, List<string> names, SendInfo info, string text)
    {
        if (text.Length > 0 && !await H.SendText(p, text)) { if (_text.Length == 0) { _text = text; RefreshHome(); } if (files.Count == 0) Toast(W("보내지 못했습니다. 글은 그대로 두었습니다.", "Could not be sent. Your text is still there.")); }   // 못 보낸 글은 도로 넣어 둠
        if (files.Count > 0) await H.Send(p.BaseUrl, p.Id, p.Name, files, names, info);
    }
    async Task Later(TrustedPeer t)
    {
        if (await TakeStaged() is not { } x) return; var keep = x.files.Count > 0 && x.text.Length == 0 ? await Client.Keepers(S, t.Id, N.Disc.Peers) : new();
        if (keep.Count > 0)
        {
            // 지금 켜져 있고 그 기기와도 짝지은 다른 내 기기가 있으면 맡길지 물음
            int i = await Dialogs.Pick(this, W($"{t.Name} 이(가) 지금 보이지 않습니다. 맡기면 지금 보내 두고 그 기기가 켜질 때 전해 주므로, 이 컴퓨터는 꺼도 됩니다. 맡은 기기에는 파일이 그대로 놓입니다.", $"{t.Name} isn't visible right now. If you leave it with another device, it is sent there now and handed over later, so this computer can be switched off. The files lie on that device as they are."), keep.Select(k => W($"{k.peer.Name} 에 맡기기", $"Leave it with {k.peer.Name}")).Append(W("이 컴퓨터가 기다렸다 보내기", "Wait here and send")).ToList());
            if (i < 0) { for (int k = 0; k < x.files.Count; k++) Add(x.files[k], x.names[k]); _staged.Empty.AddRange(x.info.Dirs); RefreshHome(); return; }
            if (i < keep.Count) { x.info.For = t; await H.Send(keep[i].url, keep[i].peer.Id, keep[i].peer.Name, x.files, x.names, x.info); return; }
        }
        H.Wait.Add(t.Id, t.Name, x.files, x.names, x.info.Title, x.info.Note, x.text.Length > 0 ? x.text : null, x.info.Dirs); _ = H.Waiting(true);
    }
    async Task TakeKept(HistItem h)
    {
        try { string st = await H.TakeKept(h); await Dialogs.Info(this, st == "back" ? W("맡은 기기에서 지웠습니다. 전해지지 않습니다.", "Deleted on the keeping device. It will not be handed over.") : st == "sent" ? W("이미 전해 주어 물릴 수 없습니다.", "It was already handed over.") : W("맡아 둔 것이 없습니다. 이미 전해 주었거나 지웠습니다.", "Nothing is kept there. It was already handed over or deleted.")); } catch (Exception e) { await Dialogs.Error(this, Client.Why(e)); }
    }
    async Task SendMany()
    {
        var peers = N.Disc.Peers; var on = peers.Select(p => new TCheck(p.Name + "  ·  " + p.Addr) { Checked = true, Tag = p }).ToList(); if (await Dialogs.Custom(this, W("여러 기기로 보내기", "Send to several devices"), W("기기마다 따로 보내서, 하나가 실패해도 나머지는 계속 갑니다.", "Each device gets its own transfer, so one failure doesn't stop the rest."), new[] { W("보내기", "Send"), W("취소", "Cancel") }, b => { foreach (var c in on) b.Body.Children.Add(c); }) != 0) return;
        var pick = on.Where(c => c.Checked).Select(c => (Peer)c.Tag).ToList(); if (pick.Count == 0 || await TakeStaged() is not { } x) return; await Task.WhenAll(pick.Select(p => One(p, x.files.ToList(), x.names.ToList(), new SendInfo { Title = x.info.Title, Note = x.info.Note, Dirs = x.info.Dirs, Missing = x.info.Missing }, x.text)));
    }
    /// <summary>링크는 이 앱이 받는 중일 때만 열림</summary>
    bool CanHost() { if (!H.Daemon && H.Broken == null) return true; _ = Dialogs.Info(this, H.Daemon ? W("명령줄 데몬이 받고 있어 이 창에서는 링크를 열 수 없습니다. '이 앱이 받기' 를 누르거나, 터미널에서 'passover link 파일' 을 쓰세요.", "The command line daemon is receiving, so this window can't open links. Press 'Receive in this app', or run 'passover link file' in a terminal.") : W("받기 서버를 열지 못해 링크도 만들 수 없습니다: ", "Links need the receiver, which could not start: ") + H.Broken); return false; }
    async Task MakeLink() { if (!CanHost()) return; if (await TakeStaged() is not { } x) return; if (x.files.Count == 0 && x.text.Length == 0) return; N.CreateShare(x.files, x.text.Length > 0 ? x.text : null, TimeSpan.FromHours(1)); ShowPage("links"); }

    // ───────────── 받을지 묻기 ─────────────
    async Task<bool> AskUser(Incoming inc)
    {
        NowApp.ShowMain(); string dir = inc.BaseDir; var where = Raw.Text(W("저장: ", "Save to: ") + Tilde(dir), true);
        int r = await Dialogs.Custom(this, W("파일을 받을까요?", "Receive files?"), null, new[] { W("받기", "Accept"), W("거절", "Decline") }, b =>
        {
            b.Body.Children.Add(Raw.Bold(W($"{inc.FromName} 가 보내려 합니다", $"{inc.FromName} wants to send"))); b.Body.Children.Add(Raw.Text(W($"{inc.Files.Count}개", $"{inc.Files.Count} file(s)") + " · " + Net.NiceSize(inc.Total) + (inc.Browser ? W(" · 브라우저에서", " · from a browser") : "") + (inc.FromIp != null ? " · " + inc.FromIp : ""), true));
            if (!inc.Trusted) b.Body.Children.Add(inc.Lookalike ? Raw.Color_(W("짝지은 기기와 이름이 같지만 다른 기기입니다. 아는 사람이 보낸 것인지 확인하세요.", "Same name as a paired device, but it is a different one. Check who is sending."), T.Danger, true) : Raw.Text(W("짝짓지 않은 기기", "Not a paired device"), true));
            if (inc.Bundle != null) b.Body.Children.Add(Raw.Bold(inc.Bundle)); if (inc.Note != null) b.Body.Children.Add(Raw.Text("“" + inc.Note + "”")); b.Body.Children.Add(Raw.Text(string.Join("\n", inc.Files.Take(6).Select(x => "• " + x.Name + "  (" + Net.NiceSize(x.Size) + ")")) + (inc.Files.Count > 6 ? W($"\n… 외 {inc.Files.Count - 6}개", $"\n… and {inc.Files.Count - 6} more") : ""), true)); b.Body.Children.Add(where);
            b.Body.Children.Add(new TButton("저장 위치 바꾸기…", BtnKind.Normal, "folder", async () => { if (await Files.Folder(this, W("이번에 받을 폴더", "Folder for this transfer"), dir) is { } d) { inc.BaseDir = dir = N.SaveDirFor(d, inc.FromName); inc.DirChosen = true; where.Text = W("저장: ", "Save to: ") + Tilde(dir); } }));
            long shown = Environment.TickCount64; b.CanClose = _ => Environment.TickCount64 - shown > 1200;   // 글을 쓰던 중에 뜬 창을 Enter 로 받아 버리지 않게
            // 보내는 쪽이 그만두었거나 90초가 지나면 스스로 닫힘
            var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) }; int left = 88; t.Tick += (s, e) => { if (inc.State != XferState.Asking || --left <= 0 || b.Done.Task.IsCompleted) { t.Stop(); if (!b.Done.Task.IsCompleted) b.Close(1); } }; if (!Shot.On) t.Start();
        });
        return r == 0;
    }

    // ───────────── 받기 · 기기 ─────────────
    void Devices(StackPanel f)
    {
        Begin("devices"); string url = N.MainUrl(); Header(f, "받기 · 기기", H.Broken != null ? W("받을 수 없습니다: ", "Can't receive: ") + H.Broken : H.Daemon ? W("명령줄 데몬이 받고 있습니다", "The command line daemon is receiving") : N.Receiving ? W($"{S.Name} 이름으로 받는 중", $"Receiving as {S.Name}") : W("받기를 멈췄습니다", "Receiving is paused"));
        if (_fw is { } fw && Kit.Get("fw.ok") != fw.name + N.Port) f.Children.Add(new TCard("방화벽", W($"이 컴퓨터는 {fw.name} 방화벽을 씁니다. 다른 기기가 이 컴퓨터를 찾지 못하면 아래 명령을 터미널에서 직접 실행해 포트를 여세요. PassOver 는 방화벽을 바꾸지 않습니다.", $"This computer uses the {fw.name} firewall. If other devices can't find it, open the ports by running this in a terminal yourself. PassOver does not change the firewall.")).Full(L.Mono(fw.cmd), L.Row(new TButton("명령 복사", BtnKind.Normal, "copy", () => { _ = NowApp.Copy(fw.cmd); Toast(W("복사했습니다", "Copied")); }), new TButton("이미 열었습니다", BtnKind.Ghost, "check", () => { Kit.Set("fw.ok", fw.name + N.Port); RefreshPage(); }))));
        var r = new TCard("이 컴퓨터로 받기", "같은 Wi-Fi 의 폰 · 태블릿 · 다른 컴퓨터는 이 QR 을 찍으면 앱 없이 브라우저로 보낼 수 있습니다."); r.Full(new QrView(url, 168), L.Row(L.Mono(url), new TButton("복사", BtnKind.Ghost, "copy", () => { _ = NowApp.Copy(url); Toast(W("복사했습니다", "Copied")); })));
        var name = In(240, null, S.Name, _ => { }); void Rename() { string v = (name.Text ?? "").Trim(); if (v.Length == 0 || v == S.Name) return; S.Name = v; Save(); N.Disc.Refresh(); Toast(W("이름을 바꿨습니다", "Name changed")); } name.Enter += Rename; r.Row("이 기기 이름", L.Row(name, new TButton("바꾸기", BtnKind.Normal, null, Rename)));
        r.Row("받은 파일 저장 폴더", L.Row(Raw.Text(Tilde(S.SaveDir), true), new TButton("바꾸기…", BtnKind.Normal, "folder", async () => { if (await Files.Folder(this, W("받은 파일 저장 폴더", "Folder for received files"), S.SaveDir) is { } d) { if (!Nix.CanWrite(d)) { await Dialogs.Error(this, W("그 폴더에 쓸 수 없습니다.", "That folder can't be written to.")); return; } S.SaveDir = d; Save(); RefreshPage(); } }), new TButton("열기", BtnKind.Ghost, null, () => OpenDir(S.SaveDir))));
        r.Full(Sw("보낸 기기별 폴더에 나눠 받기", S.SenderFolders, v => { S.SenderFolders = v; Save(); }), Sw("받을 때마다 저장 위치 묻기", S.AskSaveDir, v => { S.AskSaveDir = v; Save(); }), Sw("보낸 기기가 하루 안에, 아직 열지 않은 파일을 거둘 수 있게 하기", S.AllowRecall, v => { S.AllowRecall = v; Save(); }), Sw("짝지은 기기에만 보이기 (공공 Wi-Fi 에서 권장)", S.Hidden, v => { S.Hidden = v; Save(); N.Disc.Refresh(); }), Raw.Text(W("모르는 기기의 목록에 나오지 않고, 그쪽에서 오는 것은 묻지도 않고 거절합니다. PIN 이 떠 있는 동안과 직접 만든 링크는 열립니다.", "Unknown devices don't see this computer and are refused without asking. It stays open while a PIN is shown and for links you make."), true), Sw("모든 기기에서 묻지 않고 받기 (권장하지 않음)", S.AutoAccept, v => { S.AutoAccept = v; Save(); })); f.Children.Add(r);

        var p = new TCard("짝짓기", "짝지은 기기끼리는 묻지 않고 받습니다. 상대 기기에서 아래 PIN 을 넣거나, 상대 PIN 을 여기에 넣으세요."); if (!H.Daemon) p.Full(L.Row(new SelectableTextBlock { Text = N.CurrentPin(), FontSize = 30, FontWeight = FontWeight.Bold, Foreground = T.Accent, LetterSpacing = 3 }, new TButton("새 PIN", BtnKind.Ghost, "refresh", () => { N.CurrentPin(true); RefreshPage(); }))); else p.Full(Raw.Text(W("PIN 은 터미널에서 'passover pin' 으로 볼 수 있습니다.", "See the PIN with 'passover pin' in a terminal."), true));
        var at = In(240, W("기기 이름 또는 주소", "Device name or address"), _pairAt, t => _pairAt = t); var pin = In(120, W("PIN 6자리", "6-digit PIN"), _pairPin, t => _pairPin = t); pin.Enter += () => _ = Pair(); p.Full(L.Row(at, pin, new TButton("짝짓기", BtnKind.Primary, "lock", () => _ = Pair())));
        foreach (var t in S.Trusted) p.Full(L.Split(L.Row(new TIcon("dot", 14, On(t.Id) ? T.Good : T.SubText), Raw.Text(t.Name), Raw.Color_(t.Fresh ? W("암호화", "encrypted") : t.Locks ? W("암호화 · 다시 짝지으면 새 열쇠를 씁니다", "encrypted · pair again for a fresh key") : W("암호화 안 함 (옛 버전)", "not encrypted (older version)"), t.Locks ? T.SubText : T.Danger)), new TButton("짝 끊기", BtnKind.Ghost, "trash", () => Unpair(t)))); f.Children.Add(p);
        KeptCard(f); PairsCard(f);
        var m = new TCard("다른 망의 기기 (Tailscale · VPN)", "저절로 보이지 않는 기기는 주소를 넣으세요. 예: 100.101.102.103 · my-pc.tailnet.ts.net"); var a = In(300, W("IP 또는 이름[:포트]", "IP or name[:port]"), _addr, t => _addr = t); void AddAt() { string v = _addr.Trim(); if (v.Length == 0) return; if (!S.ManualPeers.Contains(v)) S.ManualPeers.Add(v); Save(); _addr = ""; N.Disc.Refresh(); RefreshPage(); } a.Enter += AddAt; m.Full(L.Row(a, new TButton("추가", BtnKind.Normal, "plus", AddAt)));
        foreach (var x in S.ManualPeers.ToList()) m.Full(L.Split(Raw.Text(x), new TButton("빼기", BtnKind.Ghost, "trash", () => { S.ManualPeers.Remove(x); Save(); RefreshPage(); })));
        var up = new TCheck("인터넷에서도 받기 (공유기에 UPnP 로 포트 열기)") { Checked = S.Upnp }; up.CheckedChanged += async (s, e) => { if (up.Checked == S.Upnp) return; if (up.Checked && !await Dialogs.Confirm(this, W("공유기에 바깥에서 이 컴퓨터로 들어오는 포트를 엽니다.\n\n• 인터넷의 누구나 받기 창구에 닿을 수 있습니다. 모르는 기기는 여전히 묻습니다.\n• 짝지은 1.12.0 이상 기기와는 암호화하지만, 브라우저 · 짝짓지 않은 기기 · 옛 버전과는 암호화하지 않습니다.\n• 끄거나 앱을 끝내면 닫습니다.", "This opens a port on the router that leads from outside to this computer.\n\n• Anyone on the internet can reach the receiver. Unknown devices are still asked first.\n• Traffic is encrypted with paired devices on 1.12.0 or newer, but not with browsers, unpaired devices or older versions.\n• It is closed when you turn this off or quit."), W("켜기", "Turn on"), danger: true)) { up.Checked = false; return; } await Task.Run(() => N.SetUpnp(up.Checked)); Soon(); }; m.Full(up); if (S.Upnp) m.Full(Raw.Text(N.Upnp.Status is { Length: > 0 } us ? us : W("공유기를 찾는 중…", "Looking for the router…"), true)); f.Children.Add(m);
    }
    async Task Pair()
    {
        string who = _pairAt.Trim(), pin = _pairPin.Trim(); if (who.Length == 0 || pin.Length < 6) { Toast(W("기기와 PIN 6자리를 넣으세요", "Enter a device and its 6-digit PIN")); return; } var p = N.Disc.Peers.FirstOrDefault(x => x.Name.Equals(who, StringComparison.OrdinalIgnoreCase)) ?? N.Disc.Peers.FirstOrDefault(x => x.Name.Contains(who, StringComparison.OrdinalIgnoreCase));
        try { using var c = new CancellationTokenSource(20_000); var t = await Client.Pair(S, p?.BaseUrl ?? Net.ToBaseUrl(who), pin, c.Token); _pairPin = _pairAt = ""; if (H.Daemon) await H.Reload(); Toast(W($"{t.Name} 와 짝지었습니다", $"Paired with {t.Name}") + (t.Fresh ? W(" · 주고받는 것을 모두 암호화합니다", " · everything between you is encrypted") : W(" · 상대가 옛 버전이라 암호화하지 않습니다", " · not encrypted, older version there"))); N.Disc.Refresh(); RefreshPage(); } catch (Exception e) { await Dialogs.Error(this, Client.Why(e)); }
    }

    // ── 맡아 주기 ──
    void KeptCard(StackPanel f)
    {
        var c = new TCard("맡아 주기", "받을 기기가 꺼져 있을 때, 늘 켜 두는 이 컴퓨터가 대신 받아 두었다가 그 기기가 켜지면 전해 줍니다. 셋이 서로 짝지은 사이일 때만 됩니다.").Full(Sw("짝지은 기기끼리 보내는 것을 맡아 주기", S.Keep, v => { S.Keep = v; Save(); Soon(); }), Raw.Text(W($"저장 폴더의 숨은 폴더에 {Keeper.Days}일까지, 모두 {Net.NiceSize(Keeper.MaxBytes)}까지 그대로 두었다가 전해 주면 지웁니다", $"Kept as they are in a hidden folder inside the save folder, for up to {Keeper.Days} days and {Net.NiceSize(Keeper.MaxBytes)} in all, and deleted once handed over"), true));
        if (H.Daemon) c.Full(Raw.Text(W("맡은 것은 터미널에서 'passover kept' 로 볼 수 있습니다.", "See what is kept with 'passover kept' in a terminal."), true));
        else foreach (var x in N.Keeper.Items) c.Full(L.Split(L.Stack(Raw.Bold(x.Label + " · " + Net.NiceSize(x.Total)), Raw.Color_(x.FromName + " → " + x.ToName + " · " + (x.Hold ?? W("켜지기를 기다리는 중", "waiting for it to come on")), x.Hold != null ? T.Danger : T.SubText)), new TButton("버리기", BtnKind.Ghost, "trash", async () => { if (await Dialogs.Confirm(this, x.Label + " · " + x.FromName + " → " + x.ToName + "\n\n" + W("전해 주지 않고 이 컴퓨터에서 지웁니다. 맡긴 기기에 알립니다.", "It is deleted from this computer without handing it over. The device it came from is told."), W("버리기", "Throw away"), danger: true)) N.Keeper.Throw(x); })));
        f.Children.Add(c);
    }

    // ── 폴더 짝 ──
    void PairsCard(StackPanel f)
    {
        var c = new TCard("폴더 짝", "짝지은 컴퓨터와 폴더 하나를 똑같이 맞춥니다. 무엇이 바뀌는지 먼저 보여 주고 고른 것만 합니다. 바꾸거나 지운 옛 파일은 그 폴더의 .passover-bin 에 남습니다.");
        foreach (var p in N.Pairs.List)
        {
            string s = p.State == "asked" ? W($"{p.PeerName} 가 함께 맞추자고 합니다", $"{p.PeerName} wants to keep it the same") : p.State == "wait" ? W($"{p.PeerName} 에서 폴더를 고르기를 기다리는 중", $"Waiting for {p.PeerName} to choose a folder") : p.PeerName + " · " + Tilde(p.Dir) + (p.Last != default ? " · " + p.Last.ToLocalTime().ToString("M/d HH:mm") : "") + (p.LastNote != null ? " · " + p.LastNote : "");
            c.Full(L.Split(L.Stack(Raw.Bold(p.Name), Raw.Text(s, true)), p.State == "asked" ? new TButton("폴더 고르고 시작…", BtnKind.Primary, "folder", async () => { if (await Files.Folder(this, W($"'{p.Name}' 과 맞출 폴더", $"Folder for '{p.Name}'")) is { } d) try { N.Pairs.Accept(p.Id, d); RefreshPage(); await Match(p.Id); } catch (Exception e) { await Dialogs.Error(this, e.Message); } }) : new TButton("맞춰 보기", BtnKind.Normal, "refresh", () => _ = Match(p.Id)), new TButton(p.State == "asked" ? "거절" : "짝 끊기", BtnKind.Ghost, "trash", async () => { if (p.State == "asked" || await Dialogs.Confirm(this, p.Name + "\n\n" + W("더 이상 맞추지 않습니다. 두 기기의 파일은 그대로 둡니다.", "The folders are no longer matched. Files stay on both devices."), W("짝 끊기", "Unpair"))) { N.Pairs.Remove(p.Id); RefreshPage(); } })));
        }
        f.Children.Add(c.Full(new TButton("폴더 짝짓기…", BtnKind.Normal, "plus", () => _ = NewPair())));
    }
    async Task<string> PairUrl(string id) => await Client.FindRoute(S, id, N.Disc.Peers.Where(p => p.Id == id).Select(p => p.BaseUrl)) is not { } w ? throw new IOException(W("상대 기기에 닿지 않습니다. 켜져 있는지 확인하세요.", "The other device can't be reached. Check that it is on.")) : Client.CanDo(w.info, "pair") ? w.url : throw new InvalidOperationException(W("상대 기기는 폴더 짝을 할 수 없습니다 (Windows · 리눅스 1.11.0 이상).", "The other device can't pair folders (needs Windows or Linux, 1.11.0 or newer)."));
    async Task NewPair()
    {
        if (S.Trusted.Count == 0) { await Dialogs.Info(this, W("먼저 위에서 다른 컴퓨터와 짝지으세요.", "Pair with another computer first, above.")); return; }
        int i = S.Trusted.Count == 1 ? 0 : await Dialogs.Pick(this, W("어느 기기와 맞출까요?", "Which device?"), S.Trusted.Select(t => t.Name).ToList()); if (i < 0 || await Files.Folder(this, W("맞출 폴더", "Folder to pair")) is not { } d) return; var t = S.Trusted[i];
        try { await N.Pairs.Invite(d, null, t.Id, t.Name, await PairUrl(t.Id)); RefreshPage(); Toast(W($"{t.Name} 에 청했습니다. 그쪽에서 폴더를 고르면 맞출 수 있습니다.", $"Asked {t.Name}. Once a folder is chosen there, you can match them.")); } catch (Exception e) { await Dialogs.Error(this, Client.Why(e)); }
    }
    async Task Match(string id)
    {
        if (N.Pairs.List.FirstOrDefault(x => x.Id == id) is not { } p) return; PairPlan plan = null; string err = null;
        await Dialogs.Progress(this, W("두 폴더를 견주는 중", "Comparing the folders"), async (say, ct) => { say(-1, p.Name); try { plan = await Task.Run(async () => await N.Pairs.Preview(p, await PairUrl(p.PeerId), ct), ct); } catch (OperationCanceledException) { } catch (Exception e) { err = Client.Why(e); } });
        if (err != null) { await Dialogs.Error(this, err); return; } if (plan == null) return; if (plan.Items.Count == 0) { await Dialogs.Info(this, W($"두 폴더가 같습니다 ({plan.Same}개).", $"The folders are the same ({plan.Same} files).") + Skips(plan)); return; }
        var l = new TList { Checks = true, Height = 300 }; l.Col("할 일", 150).Col("파일", 340).Col("크기", 90, 1); l.SetRows(plan.Items.Select(i => new TRow(i, i.Act switch { PairAct.Send => W("→ 보내기", "→ send"), PairAct.Get => W("← 받기", "← get"), PairAct.Both => W("⇄ 둘 다 남김", "⇄ keep both"), PairAct.DelHere => W("✕ 여기서 지움", "✕ delete here"), _ => W("✕ 저쪽에서 지움", "✕ delete there") }, i.Path, Net.NiceSize(i.Size)) { Checked = i.On }));
        if (await Dialogs.Custom(this, p.Name, W($"같은 것 {plan.Same}개 · 다른 것 {plan.Items.Count}개. 지우기는 고른 것만 합니다.", $"{plan.Same} the same · {plan.Items.Count} different. Deletes happen only if ticked.") + Skips(plan), new[] { W("고른 것 맞추기", "Match the ticked ones"), W("취소", "Cancel") }, b => b.Body.Children.Add(l), 660) != 0) return;
        foreach (var r in l.Rows) ((PairItem)r.Tag).On = r.Checked; (int done, int failed) res = default; await Dialogs.Progress(this, W("맞추는 중", "Matching"), async (say, ct) => { try { res = await Task.Run(() => N.Pairs.Apply(p, plan, (k, n, x) => say((double)k / n, x), ct), ct); } catch (OperationCanceledException) { } catch (Exception e) { err = Client.Why(e); } });
        RefreshPage(); if (err != null) await Dialogs.Error(this, err); else if (res.failed > 0) await Dialogs.Error(this, W($"{res.done}개를 맞췄고 {res.failed}개는 못 했습니다:", $"{res.done} matched, {res.failed} not done:") + "\n" + string.Join("\n", plan.Items.Where(i => i.Error != null).Take(8).Select(i => i.Path + ": " + i.Error))); else Toast(W($"{res.done}개를 맞췄습니다", $"{res.done} matched"));
    }
    static string Skips(PairPlan p) => p.Skipped.Count == 0 ? "" : "\n" + W($"건너뛴 것 {p.Skipped.Count}개: ", $"{p.Skipped.Count} skipped: ") + string.Join(", ", p.Skipped.Take(3).Select(x => x.path + " (" + x.why + ")"));

    // ───────────── QR · 링크 ─────────────
    void Links(StackPanel f)
    {
        Begin("links"); Header(f, "QR · 링크", W("같은 Wi-Fi 의 어떤 기기든 QR 을 찍거나 주소를 열면 브라우저로 받습니다", "Any device on the same Wi-Fi can scan the QR or open the address to download in a browser"));
        f.Children.Add(new TCard("새 링크", "이 앱이 켜져 있는 한 시간 동안 열립니다.").Full(In(560, W("공유할 글 · 링크", "Text or link to share"), _share, t => _share = t, 3), L.Row(new TButton("글 링크 만들기", BtnKind.Primary, "link", () => { if (_share.Trim().Length == 0 || !CanHost()) return; N.CreateShare(null, _share, TimeSpan.FromHours(1)); _share = ""; RefreshPage(); }), new TButton("파일 링크 만들기…", BtnKind.Normal, "file", async () => { if (!CanHost()) return; var l = await Files.Open(this, W("공유할 파일", "Files to share"), true); if (l?.Length > 0) { N.CreateShare(l, null, TimeSpan.FromHours(1)); RefreshPage(); } }))));
        foreach (var s in N.Shares.OrderByDescending(s => s.Expires))
        {
            string url = N.MainUrl("/s/" + s.Token); string t = s.Files.Count == 0 ? W("글", "Text") : s.Files.Count == 1 ? Path.GetFileName(s.Files[0]) : W($"{s.Files.Count}개 파일", $"{s.Files.Count} files"); var left = L.Text("", true); void Up() => left.Text = W($"{Math.Max(0, (int)(s.Expires - DateTime.Now).TotalMinutes)}분 남음 · 내려받기 {s.Downloads}회", $"{Math.Max(0, (int)(s.Expires - DateTime.Now).TotalMinutes)} min left · {s.Downloads} downloads"); Up(); _live.Add(Up);
            f.Children.Add(new TCard(t, null, true).Full(L.Row(new QrView(url, 150) { Margin = new Thickness(0, 0, 10, 0) }, L.Stack(left, L.Mono(url), L.Row(new TButton("주소 복사", BtnKind.Normal, "copy", () => { _ = NowApp.Copy(url); Toast(W("복사했습니다", "Copied")); }), new TButton("링크 끝내기", BtnKind.Danger, "close", () => { N.StopShare(s.Token); RefreshPage(); }))))));
        }
    }

    // ───────────── 글 · 클립보드 ─────────────
    void Texts(StackPanel f)
    {
        Begin("texts"); Header(f, "글 · 클립보드", W("짝지은 기기와 복사 · 붙여넣기를 함께 쓰고, 받은 글을 봅니다", "Copy and paste together with paired devices, and see received text"));
        var c = new TCard("클립보드 함께 쓰기"); c.Full(Sw("짝지은 기기와 클립보드 함께 쓰기 (글만)", S.ClipSync, v => { S.ClipSync = v; Save(); ClipOn(); Soon(); }), Raw.Text(Environment.GetEnvironmentVariable("WAYLAND_DISPLAY") is { Length: > 0 } ? W("받은 글은 언제나 클립보드에 들어갑니다. Wayland 에서는 데스크톱에 따라 이 창이 앞에 있을 때만 복사한 것을 알 수 있습니다.", "Received text always goes to the clipboard. On Wayland, some desktops only show copied text to this window while it is in front.") : W("비밀번호 관리 프로그램이 감춰 달라고 표시한 글은 보내지 않습니다.", "Text that a password manager marks as private is not sent."), true)); if (N.Disc.Peers.Count > 0) c.Full(Raw.Text(W("지금 클립보드를 한 번만 보내기", "Send the clipboard once"), true), L.Row(N.Disc.Peers.Select(p => (Control)new TButton(p.Name, BtnKind.Normal, "send", async () => { string t = await ReadClip(); if (string.IsNullOrEmpty(t)) { Toast(W("클립보드에 글이 없습니다", "The clipboard has no text")); return; } try { await Client.SendText(S, p.BaseUrl, p.Id, t, Paired(p.Id)); Toast(W("보냈습니다", "Sent")); } catch (Exception e) { await Dialogs.Error(this, Client.Why(e)); } })).ToArray())); f.Children.Add(c);
        var r = new TCard("받은 글"); var l = N.Inbox.Take(30).ToList(); if (l.Count == 0) r.Full(Raw.Text(W("받은 글이 없습니다. 다른 기기 · 브라우저에서 보낸 글이 여기에 쌓입니다.", "No text received yet. Text from other devices and browsers piles up here."), true));
        foreach (var m in l) r.Full(L.Split(L.Stack(Raw.Text(m.Clip || m.Quiet ? W($"클립보드 글 {m.Text.Length}자", $"Clipboard text, {m.Text.Length} characters") : Hub.Short(m.Text)), Raw.Text(m.Time.ToString("HH:mm") + " · " + m.FromName, true)), Uri.TryCreate(m.Text.Trim(), UriKind.Absolute, out var u) && u.Scheme is "http" or "https" ? new TButton("열기", BtnKind.Ghost, "external", async () => { if (await Dialogs.Confirm(this, W("이 주소를 브라우저로 열까요?", "Open this address in the browser?") + "\n\n" + m.Text.Trim(), W("열기", "Open"))) Kit.Open(m.Text.Trim()); }) : null, new TButton("복사", BtnKind.Ghost, "copy", () => { _ = NowApp.Copy(m.Text); Toast(W("복사했습니다", "Copied")); }))); f.Children.Add(r);
    }
    async Task<string> ReadClip() { try { return Clipboard == null ? null : await Clipboard.TryGetTextAsync(); } catch (Exception e) { Kit.Log("클립보드 읽기: " + e.Message); return null; } }
    async Task<bool> PutClip(string t) { try { if (Clipboard == null) return false; await Clipboard.SetTextAsync(t); return true; } catch (Exception e) { Kit.Log("클립보드 쓰기: " + e.Message); return false; } }
    void ClipOn()
    {
        if (Shot.On || !S.ClipSync) { _clip?.Dispose(); _clip = null; return; }
        _clip ??= new ClipWatch(() => Dispatcher.UIThread.Post(async () => { try { await Task.Delay(120); if (Clipboard == null || (await Clipboard.GetDataFormatsAsync()).Any(x => x.ToString().Contains("passwordManagerHint", StringComparison.OrdinalIgnoreCase))) return; H.ClipChanged(await ReadClip()); } catch (Exception e) { Kit.Log("클립보드: " + e.Message); } }));
    }

    // ───────────── 처음 설정 · 설정 ─────────────
    public override IEnumerable<WizardStep> WizardSteps() => new[]
    {
        Wizard.Look(),
        new WizardStep("받기", "다른 기기에 보이는 이름과 받은 파일을 둘 곳입니다.", p => { var d = Raw.Text(Tilde(S.SaveDir), true); p.Children.Add(new TCard().Row("이 기기 이름", In(260, null, S.Name, t => { if (t.Trim().Length > 0) S.Name = t.Trim(); })).Row("저장 폴더", L.Row(d, new TButton("바꾸기…", BtnKind.Normal, "folder", async () => { if (await Files.Folder(this, W("받은 파일 저장 폴더", "Folder for received files"), S.SaveDir) is { } x && Nix.CanWrite(x)) { S.SaveDir = x; d.Text = Tilde(x); } })))); }, () => { Save(); return Task.FromResult<string>(null); }),
        new WizardStep("파일 관리자와 함께 쓰기", "파일을 오른쪽 클릭해서 바로 PassOver 에 올립니다. 내 계정에만 등록하고 관리자 권한은 쓰지 않습니다.", p => p.Children.Add(new TCard().Full(MenuCheck(), Raw.Text(Managers(), true)))),
        Wizard.System_(),
    };
    TCheck MenuCheck() => Sw("파일 관리자 메뉴에 'PassOver 로 보내기' 넣기", !Shot.On && FileMenu.On, async v => { try { FileMenuSet(v); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { await Dialogs.Error(this, Kit.Why(e)); } });
    static string Managers() { var l = FileMenu.Found; return l.Count > 0 ? W("이 컴퓨터의 파일 관리자: ", "File managers on this computer: ") + string.Join(", ", l) : W("아는 파일 관리자를 찾지 못했습니다. Nautilus · Nemo · Caja · Dolphin · Thunar · PCManFM 을 쓰면 메뉴가 생깁니다.", "No known file manager found. The menu appears in Nautilus, Nemo, Caja, Dolphin, Thunar and PCManFM."); }
    void More(StackPanel f)
    {
        var c = new TCard("이 컴퓨터에서"); if (_tray) c.Full(Sw("창을 닫아도 알림 영역에서 계속 받기", Kit.GetBool("tray.stay", true), v => { Kit.Set("tray.stay", v); MakeTray(); })); else c.Full(Raw.Text(W("이 데스크톱에는 알림 영역이 없습니다. 받으려면 창을 켜 두거나 최소화해 두세요. 창 없이 늘 받으려면 터미널에서 'passover service install'.", "This desktop has no notification area. Keep the window open or minimised to receive. To always receive without a window, run 'passover service install' in a terminal."), true));
        f.Children.Add(c.Full(MenuCheck(), Raw.Text(Managers(), true)));
        f.Children.Add(new TCard("리눅스 판에 없는 것").Full(Raw.Text(W("핫스팟 열기와 블루투스 보내기는 데스크톱의 설정을 쓰세요. 받을 자리 규칙과 클라우드 메모는 명령줄에 있습니다: passover rule · passover memo. 실행 권한은 짝지은 리눅스 · macOS 기기끼리만 함께 갑니다.", "For a hotspot or Bluetooth, use your desktop's settings. Save rules and cloud memos are on the command line: passover rule, passover memo. The executable bit travels only between paired Linux and macOS devices."), true)));
    }
    void LabCard(TCard c)
    {
        void Lab(string k, string t, string d) => c.Full(Sw(t, S.Lab(k), v => { S.SetLab(k, v); Soon(); }), Raw.Text(d, true));
        Lab("lab.speedLimit", "보내기 속도 제한 (초당 5 MB)", "큰 파일을 보내는 동안에도 같은 Wi-Fi 의 다른 기기가 느려지지 않게 합니다."); Lab("lab.delta", "달라진 곳만 보내기", "저장 폴더에 같은 이름의 옛 파일이 있으면 달라진 곳만 옵니다. 두 컴퓨터에서 모두 켜야 합니다.");
        Lab("lab.autoRetry", "끊기면 다시 보내기 (3번까지)", "짝짓지 않은 기기에 보낼 때. 짝지은 기기와는 이 스위치 없이도 이어 보냅니다."); if (Shot.On || Kit.Which("systemd-inhibit") != null) Lab("lab.keepAwake", "주고받는 동안 잠들지 않게", "systemd-inhibit 로 전송이 끝날 때까지만 막습니다. 배터리로 쓸 때는 더 빨리 닳습니다.");
    }
}
