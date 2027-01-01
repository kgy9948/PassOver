// 창: 왼쪽 내비게이션 · 카드 페이지 (Now 앱과 같은 모양)
//   보내기(끌어다 놓기 · 보낼 곳 · 기록) · 받기 · 기기 · QR · 링크 · 클립보드 · 메모 · 인터넷 · 테마 · 정보
using System.Diagnostics;
using System.Drawing;

namespace ShareNow.App;

public sealed partial class MainForm : Form
{
    readonly App _app;
    Settings S => _app.S;
    static Pal P => Pal.Cur;
    readonly Panel _side = new() { Dock = DockStyle.Left, Width = 214 };
    readonly Panel _content = new() { Dock = DockStyle.Fill };
    readonly FlowLayoutPanel _nav = new() { FlowDirection = FlowDirection.TopDown, WrapContents = false, Dock = DockStyle.Fill, Padding = new Padding(12, 16, 12, 0) };
    readonly Label _sideStatus = new() { AutoSize = false, Dock = DockStyle.Bottom, Height = 86, Padding = new Padding(16, 0, 8, 14), TextAlign = ContentAlignment.BottomLeft, Font = Pal.Small };
    readonly List<(string key, NavItem nav, FlowLayoutPanel page)> _pages = new();
    readonly Dictionary<string, Action<FlowLayoutPanel>> _later = new();
    public string Current { get; private set; } = "home";
    bool _dirty = true;
    const string WebUrl = "https://kgy9948.github.io/PassOver/app/";

    public MainForm(App app)
    {
        _app = app;
        NoFlicker.CloakUntilPainted(this);
        Text = "PassOver"; Font = Pal.Body;
        ClientSize = new Size(1020, 720); MinimumSize = new Size(880, 600);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = P.Window; ForeColor = P.Text;
        try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
        AllowDrop = true;
        DragEnter += (_, e) => { if (e.Data.GetDataPresent(DataFormats.FileDrop)) e.Effect = DragDropEffects.Copy; };
        DragDrop += (_, e) => { if (e.Data.GetData(DataFormats.FileDrop) is string[] f) { _ = _app.Stage(f); ShowPage("home"); } };

        Controls.Add(_content); Controls.Add(_side);
        _side.BackColor = P.Sidebar; _nav.BackColor = P.Sidebar; _sideStatus.BackColor = P.Sidebar; _sideStatus.ForeColor = P.SubText;
        _side.Paint += (_, e) => { using var pen = new Pen(P.Border); e.Graphics.DrawLine(pen, _side.Width - 1, 0, _side.Width - 1, _side.Height); };
        _side.Controls.Add(_nav); _side.Controls.Add(_sideStatus);

        AddPage("home", Ui.GShare, L("보내기", "Send"), BuildHome);
        AddPage("devices", Ui.GDevices, L("받기 · 기기", "Receive · Devices"), BuildDevices);
        AddPage("links", Ui.GQr, L("QR · 링크", "QR · Link"), BuildLinks);
        AddPage("clip", Ui.GPaste, L("클립보드", "Clipboard"), BuildClip);
        AddPage("memo", Ui.GNote, L("클라우드 메모", "Cloud memos"), BuildMemo);
        AddPage("web", Ui.GGlobe, L("인터넷 · 다른 기기", "Web & devices"), BuildWeb);
        _nav.Controls.Add(new Panel { Height = 1, Width = 178, BackColor = P.Border, Margin = new Padding(6, 6, 6, 10) });
        AddPage("theme", Ui.GTheme, L("테마", "Theme"), BuildTheme);
        AddPage("labs", Ui.GLab, L("실험실", "Labs"), BuildLabs);
        AddPage("about", Ui.GInfo, L("정보", "About"), BuildAbout);
        ShowPage("home");
        NowBoot.Load = () => !S.NoBootAnim; NowBoot.Save = v => { S.NoBootAnim = !v; S.Save(); }; NowBoot.Quiet = () => !ShowInTaskbar;
        Shown += (_, _) => NowBoot.Play(this);

        _app.Changed += MarkDirty;
        FormClosing += (_, _) => { _app.DraftText = _sendText.Text; KeepMemo(); };
        FormClosed += (_, _) => _app.Changed -= MarkDirty;
        var t = new System.Windows.Forms.Timer { Interval = 600 };
        t.Tick += (_, _) => { if (_dirty) { _dirty = false; RefreshAll(); } };
        t.Start();
        FormClosed += (_, _) => t.Dispose();
    }

    void MarkDirty() => _dirty = true;
    /// <summary>테마 · 언어를 바꿔 창을 새로 만들 때 쓰던 글을 옮겨 담음 (Windows 가 저녁에 스스로 어두워질 때도)</summary>
    internal void CarryFrom(MainForm o)
    {
        void T(string page, Func<MainForm, TextBox> f) { var a = f(o); if (a == null || a.Text.Length == 0) return; if (_later.Remove(page, out var build)) build(_pages.First(p => p.key == page).page); f(this).Text = a.Text; }
        if (o._bundle.Visible || o._bTitle.TextLength + o._bNote.TextLength > 0) { ShowBundle(true); _bFolder.Checked = o._bFolder.Checked; }
        T("home", x => x._sendText); T("home", x => x._bTitle); T("home", x => x._bNote); T("devices", x => x._pairAddr); T("devices", x => x._pairPin); T("devices", x => x._addr); T("devices", x => x._name); T("links", x => x._shareText); T("memo", x => x._memo);
        if (_memo != null) { _memoName = o._memoName; _memoWas = o._memoWas; }
        if (o._sendText.TextLength == 0) _sendText.Text = ""; o._sendText.Text = _sendText.Text;
    }
    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Pal.DarkTitle(Handle, P.Dark); }

    void AddPage(string key, string glyph, string title, Action<FlowLayoutPanel> build)
    {
        var nav = new NavItem(glyph, title) { Width = 188 };
        nav.Click += (_, _) => ShowPage(key);
        _nav.Controls.Add(nav);
        var page = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true, Padding = new Padding(28, 22, 28, 12), BackColor = P.Window, Visible = false };
        page.Controls.Add(Ui.Text(key == "home" ? "PassOver" : title, Pal.Huge, P.Text, new Padding(0, 0, 0, 2)));
        page.Controls.Add(Ui.Sub(PageSub(key), new Padding(2, 0, 0, 14)));
        if (key == "home") build(page); else _later[key] = build;   // 나머지 쪽은 처음 열 때 만듦 (창이 빨리 뜨게)
        page.Resize += (_, _) => FitPage(page);
        Ui.DarkScroll(page); _content.Controls.Add(page);
        _pages.Add((key, nav, page));
    }

    static string PageSub(string key) => key switch
    {
        "home" => L("끌어다 놓고, 보낼 곳을 누르세요. 받는 쪽에 앱이 없어도 됩니다 (QR · 링크 · 웹).", "Drop files, then click where to send them. The other side doesn't need the app (QR · link · web)."),
        "devices" => L("이 PC 로 받기 · 짝지은 기기 · 다른 망(Tailscale) 기기", "Receive on this PC · paired devices · devices on other networks (Tailscale)"),
        "links" => L("같은 Wi-Fi 의 어떤 기기든 QR 을 찍거나 주소를 열면 브라우저로 받습니다", "Any device on the same Wi-Fi can scan the QR or open the address to download in a browser"),
        "clip" => L("짝지은 기기와 복사 · 붙여넣기를 함께 쓰기", "Copy and paste together with paired devices"),
        "memo" => L("내 GitHub 의 비밀 Gist 에 메모를 보관하고 어디서나 열기", "Keep memos in a private Gist on your GitHub and open them anywhere"),
        "web" => L("인터넷 너머 · 폰 · Linux · 명령줄", "Across the internet · phones · Linux · command line"),
        "theme" => L("심플 라이트 · 심플 다크 · Windows 따라가기", "Simple light · simple dark · follow Windows"),
        "labs" => L("시험 중인 기능 · 모두 기본은 꺼져 있습니다", "Features being tried out · all off by default"),
        "about" => L("버전 · 업데이트 · 문의", "Version · updates · contact"),
        _ => "",
    };

    void FitPage(FlowLayoutPanel page)
    {
        int w = page.Width - page.Padding.Horizontal - SystemInformation.VerticalScrollBarWidth - 4;
        if (w < 200) return;
        page.SuspendLayout();
        foreach (Control c in page.Controls)
            if (c is Card card)
            {
                card.FitWidth(w);
                int inner = Math.Max(100, w - card.Padding.Horizontal);
                foreach (Control x in card.Body.Controls)
                    if (x.Tag as string == "fill") { x.Width = inner - x.Margin.Horizontal; if (x is FlowLayoutPanel f) { f.MaximumSize = new Size(inner - x.Margin.Horizontal, 0); foreach (Control y in f.Controls) if (y is Entry) y.Width = inner - x.Margin.Horizontal - y.Margin.Horizontal; } }
            }
            else if (c is Label l) l.MaximumSize = new Size(w, 0);
        page.ResumeLayout();
    }

    public void ShowPage(string key) => NoFlicker.Freeze(this, () =>
    {
        if (!_pages.Any(p => p.key == key)) key = "home";
        Current = key;
        if (_later.Remove(key, out var build)) build(_pages.First(p => p.key == key).page);
        foreach (var (k, nav, page) in _pages)
        {
            nav.Selected = k == key; page.Visible = k == key;
            if (k == key) page.BringToFront();
        }
        RefreshAll();
    });

    static Card Card(FlowLayoutPanel page, string title = null, string sub = null) { var c = new Card(title, sub); page.Controls.Add(c); return c; }
    static FlatButton Btn(string text, EventHandler click, FlatButton.Kind kind = FlatButton.Kind.Normal, string glyph = null) { var b = new FlatButton(text, kind, glyph); if (click != null) b.Click += click; return b; }
    static FlowLayoutPanel List() => new() { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Margin = new Padding(0, 2, 0, 2), BackColor = Pal.Cur.Surface, Tag = "fill" };
    static TextBox Box(int w = 320, bool pass = false) => Ui.Input(new TextBox { Width = w, BorderStyle = BorderStyle.FixedSingle, UseSystemPasswordChar = pass, Margin = new Padding(0, 6, 8, 4) });
    static Row FillRow() => new() { Tag = "fill" };

    static void Clear(Control box)
    {
        foreach (Control x in box.Controls.Cast<Control>().ToList()) x.Dispose();
        box.Controls.Clear();
    }

    // ───────────── 보내기 ─────────────
    DropZone _drop; Label _staged; Row _targets; FlowLayoutPanel _history; FlatButton _clear, _more; TextBox _sendText, _find; CheckBox _skip; bool _all;

    void BuildHome(FlowLayoutPanel page)
    {
        BuildLook(page);
        var c = Card(page, L("보낼 것", "What to send"));
        _drop = c.Add(new DropZone { Tag = "fill" });
        _drop.Click += (_, _) => PickFiles();
        _drop.Dropped += f => _ = _app.Stage(f);
        _staged = c.Add(Ui.Sub(""));
        _clear = Btn(L("비우기", "Clear"), (_, _) => { _app.ClearStaged(); MarkDirty(); }, glyph: Ui.GDelete);
        c.Add(new Row(Btn(L("파일 고르기", "Choose files"), (_, _) => PickFiles(), glyph: Ui.GAdd), Btn(L("폴더 고르기", "Choose a folder"), (_, _) => PickFolder(), glyph: Ui.GFolder), _clear));
        c.Add(Ui.Sub(L("보낼 글 · 링크 (선택) — 기기를 누르면 파일과 함께 보냅니다", "Text or link to send (optional) — sent along when you click a device"), new Padding(0, 8, 0, 0)));
        _sendText = c.Add(Ui.Input(new TextBox { Text = _app.DraftText, Multiline = true, Height = 54, BorderStyle = BorderStyle.FixedSingle, Tag = "fill", ScrollBars = ScrollBars.Vertical, Margin = new Padding(0, 2, 0, 2) }));
        BuildBundle(c);
        _skip = new CheckBox { Text = L("상대에게 이미 똑같이 있는 파일은 빼고 보내기 (짝지은 기기)", "Leave out files the other side already has (paired devices)"), AutoSize = true, Checked = S.SkipSame, ForeColor = P.Text, Margin = new Padding(0, 9, 8, 4), UseMnemonic = false }; _skip.CheckedChanged += (_, _) => { S.SkipSame = _skip.Checked; S.Save(); };
        c.Add(new Row(_skip));

        var t = Card(page, L("보낼 곳", "Send to"), L("누르면 올려 둔 파일을 보냅니다 (없으면 고르기). 타일에 파일을 바로 끌어다 놓아도 됩니다.", "Click to send the staged files (or choose some first). You can also drop files right onto a tile."));
        _targets = t.Add(FillRow());
        BuildWait(page);

        var h = Card(page, L("주고받은 기록", "History"));
        _find = Box(260); _find.PlaceholderText = L("기록에서 찾기 (이름 · 기기 · 글)", "Find in the history (name, device, text)"); _find.AccessibleName = _find.PlaceholderText; _find.TextChanged += (_, _) => { _all = false; MarkDirty(); }; h.Add(new Row(_find));
        _history = h.Add(List());
        _more = Btn(L("더 보기", "Show more"), (_, _) => { _all = true; MarkDirty(); }); _more.Visible = false;
        h.Add(new Row(_more, Btn(L("받은 폴더 열기", "Open received folder"), (_, _) => App.OpenFolder(S.SaveDir), glyph: Ui.GOpen),
            Btn(L("기록 지우기", "Clear history"), (_, _) => { History.Clear(); MarkDirty(); }, glyph: Ui.GDelete)));
    }

    public void PickFiles() => _ = Pick();
    async Task Pick()
    {
        using var d = new OpenFileDialog { Multiselect = true, Title = L("보낼 파일", "Files to send") };
        if (d.ShowDialog(this) == DialogResult.OK) await _app.Stage(d.FileNames);
    }
    void PickFolder()
    {
        using var d = new FolderBrowserDialog { Description = L("보낼 폴더 (안의 파일을 모두 보냅니다)", "Folder to send (every file inside is sent)") };
        if (d.ShowDialog(this) == DialogResult.OK) _ = _app.Stage(new[] { d.SelectedPath });
    }
    async Task<List<string>> TakeOrPick()
    {
        if (_app.Staged.Count == 0 && _sendText.Text.Trim().Length == 0) await Pick();
        while (_app.Staging > 0 && !IsDisposed) await Task.Delay(100);   // 폴더를 아직 읽는 중: 다 읽은 뒤에 보냄
        return _app.Staged.ToList();
    }

    void RefreshHome()
    {
        long size = _app.StagedBytes;
        _staged.Text = _app.Staging > 0 ? L("폴더를 읽는 중…", "Reading the folder…") : _app.Staged.Count == 0 ? L("올려 둔 파일이 없습니다", "Nothing staged yet") : L($"{_app.Staged.Count}개", $"{_app.Staged.Count} files") + $" · {Net.NiceSize(size)} — " + string.Join(", ", _app.Staged.Take(4).Select(Path.GetFileName)) + (_app.Staged.Count > 4 ? " …" : "") + (_app.StagedMissing.Count > 0 ? L($"\n⚠ 열 수 없어 빠지는 폴더 {_app.StagedMissing.Count}개: ", $"\n⚠ {_app.StagedMissing.Count} folder(s) can't be opened and will be missing: ") + FolderList.Some(_app.StagedMissing) : "");
        _clear.Visible = _app.Staged.Count > 0;
        _drop.Title = _app.Staged.Count == 0 ? L("여기에 파일 · 폴더를 끌어다 놓으세요", "Drop files or folders here") : L($"{_app.Staged.Count}개 올려 둠 · 더 놓아도 됩니다", $"{_app.Staged.Count} staged · drop more anytime");
        _drop.Sub = _app.Staged.Count == 0 ? L("또는 눌러서 고르기", "or click to choose") : L("아래 '보낼 곳'을 누르세요", "Then click a place under 'Send to'");
        _drop.Invalidate();

        // 바뀐 것이 있을 때만 새로 만듦 (주고받는 동안 0.6초마다 다시 만들면 누른 것이 사라지고 깜빡임)
        var peers = _app.Node.Disc.Peers; string tsig = string.Join("|", peers.Select(p => p.Id + p.Name + p.BaseUrl + p.Via + S.Trusted.Any(x => x.Id == p.Id))) + "·" + string.Join("|", S.Trusted.Select(t => t.Id + t.Name));
        if (tsig != _targetSig) { _targetSig = tsig; BuildTargets(peers); }
        RefreshWait(); RefreshHistory();
    }
    string _targetSig, _histSig; readonly Dictionary<HistItem, (DateTime at, bool all, bool any)> _there = new();
    void BuildTargets(List<Peer> peers)
    {
        _targets.SuspendLayout();
        Clear(_targets);
        foreach (var peer in peers)
        {
            bool paired = S.Trusted.Any(x => x.Id == peer.Id);
            string via = peer.Via switch { "" => "", "인터넷" => L(" · 인터넷 (UPnP)", " · internet (UPnP)"), var v => " · " + v };
            var tile = new TargetTile(peer.Os switch { "android" => Ui.GPhone, "linux" => Ui.GCode, _ => Ui.GPc }, peer.Name, (paired ? L("짝지음 · ", "Paired · ") : "") + peer.Addr + via, paired);
            var p = peer;
            tile.Click += async (_, _) => Send(p, await TakeOrPick());
            tile.Dropped += async f => { await _app.Stage(f); Send(p, await TakeOrPick()); };
            _targets.Controls.Add(tile);
        }
        AddAsleep(peers);
        var qr = new TargetTile(Ui.GQr, L("QR · 링크", "QR · Link"), L("앱 없이 브라우저로", "In a browser, no app"));
        qr.Click += async (_, _) => { var f = await TakeOrPick(); if (f.Count > 0) MakeShare(f, null); else if (_sendText.Text.Trim().Length > 0) { MakeShare(null, _sendText.Text.Trim()); _sendText.Text = ""; } };
        qr.Dropped += async f => { await _app.Stage(f); if (_app.Staged.Count > 0) MakeShare(_app.Staged.ToList(), null); };
        var web = new TargetTile(Ui.GGlobe, L("인터넷 (웹)", "Internet (web)"), L("다른 망 · 어디서나", "Other networks · anywhere"));
        web.Click += (_, _) => App.OpenUrl(WebUrl);
        web.Dropped += _ => App.OpenUrl(WebUrl);
        var bt = new TargetTile(Ui.GBluetooth, L("블루투스", "Bluetooth"), L("Windows 파일 전송", "Windows file transfer"));
        bt.Click += (_, _) => Bluetooth();
        bt.Dropped += _ => Bluetooth();
        if (peers.Count >= 2)
        {
            var many = new TargetTile(Ui.GPc, L("여러 기기로…", "Several devices…"), L("골라서 한 번에", "Pick, send at once"));
            many.Click += async (_, _) => SendMany(await TakeOrPick());
            many.Dropped += async f => { await _app.Stage(f); SendMany(_app.Staged.ToList()); };
            _targets.Controls.Add(many);
        }
        var hs = new TargetTile(Ui.GShare, L("Wi-Fi 없이 (핫스팟)", "No Wi-Fi (hotspot)"), L("이 PC 가 Wi-Fi 를 엶", "This PC opens a Wi-Fi"));
        hs.Click += (_, _) => HotspotSend(_app.Staged.ToList());
        hs.Dropped += async f => { await _app.Stage(f); HotspotSend(_app.Staged.ToList()); };
        _targets.Controls.AddRange(new Control[] { qr, hs, web, bt });
        if (peers.Count == 0 && S.Trusted.Count == 0)
            _targets.Controls.Add(new Label { AutoSize = true, MaximumSize = new Size(600, 0), ForeColor = P.SubText, Margin = new Padding(0, 10, 0, 4), Text = L("주변에 PassOver 기기가 아직 없습니다. 상대 기기에서 PassOver 를 켜거나(폰 · PC · Linux), 앱이 없으면 'QR · 링크'를 쓰세요. 다른 망(Tailscale)이면 '받기 · 기기'에서 주소를 추가합니다.", "No PassOver devices nearby yet. Open PassOver on the other device (phone, PC or Linux), or use 'QR · Link' if it has no app. For other networks (Tailscale), add the address under 'Receive · Devices'.") });
        _targets.ResumeLayout();
    }

    /// <summary>기록에 적힌 파일이 지금도 있는지 (5초 동안 기억: 화면을 새로 그릴 때마다 디스크를 뒤지지 않게)</summary>
    (bool all, bool any) There(HistItem h)
    {
        if (_there.TryGetValue(h, out var x) && (DateTime.Now - x.at).TotalSeconds < 5) return (x.all, x.any);
        var some = h.Paths.Take(100).Select(File.Exists).ToList(); if (_there.Count > 400) _there.Clear(); _there[h] = (DateTime.Now, some.All(z => z), some.Any(z => z)); return (some.All(z => z), some.Any(z => z));
    }
    void RefreshHistory()
    {
        string q = _find.Text.Trim(); var found = History.Items.Where(h => q.Length == 0 || h.Has(q)).ToList(); int show = _all ? 200 : 15;
        // 지금 주고받는 것 (진행 · 취소) 위에, 끝난 것은 저장된 기록에서 (다시 보내기 · 열기)
        var rows = new List<(DateTime t, string text, Color c, OutXfer cancel, HistItem h)>();
        foreach (var o in _app.Outgoing.Where(o => o.Active).Take(10))
            rows.Add((o.Time, $"↑ {o.Title} → {o.To} · {o.State} {Pct(o.Sent, o.Total)}{Rate(o.Speed, o.EtaSec)}", P.Accent, o, null));
        foreach (var i in _app.Node.Transfers.Where(i => i.State is XferState.Asking or XferState.Receiving).Take(10))
            rows.Add((i.Started, (i.For != null ? $"⇪ {i.Title} · {i.FromName} → {i.For.Name} · " : $"↓ {i.Title} ← {i.FromName} · ") + (i.State == XferState.Asking ? L("묻는 중", "Asking") : L("받는 중 ", "Receiving ") + Pct(i.Received, i.Total) + Rate(i.Speed, i.EtaSec)), P.Accent, null, null));
        foreach (var hi in found.Take(show))
            rows.Add((hi.T, (hi.Out ? $"↑ {hi.Title} → {hi.Peer}" : $"↓ {hi.Title} ← {hi.Peer}") + $" · {hi.State}" + (hi.Ok && hi.Bytes > 0 ? " · " + Net.NiceSize(hi.Bytes) : "") + (hi.Note != null ? "\n      “" + App.Short(hi.Note) + "”" : ""), hi.Ok ? P.Text : P.Danger, null, hi));
        rows = rows.Take(show + 20).ToList(); bool more = found.Count > show; if (_more.Visible != more) _more.Visible = more; string When(DateTime t) => t.Date == DateTime.Today ? t.ToString("HH:mm") : t.ToString("M/d HH:mm");
        string sig = string.Join("|", rows.Select(r => r.cancel != null ? "c" + r.cancel.GetHashCode() : r.h == null ? "i" + r.t.Ticks : $"h{r.h.GetHashCode()}{r.h.CanTake && DateTime.Now - r.h.T < Node.RecallFor}{r.h.CanGoOn}{r.h.Keeper}{There(r.h)}")) + "·" + rows.Count + (q.Length > 0);
        if (sig == _histSig)
        {
            // 줄은 그대로이고 글(진행률)만 바뀜
            for (int k = 0; k < rows.Count && k < _history.Controls.Count; k++) if (_history.Controls[k].Controls.OfType<Label>().FirstOrDefault() is { } l) { string t = $"{When(rows[k].t)}  {rows[k].text}"; if (l.Text != t) l.Text = t; if (l.ForeColor != rows[k].c) l.ForeColor = rows[k].c; }
            return;
        }
        _histSig = sig; _history.SuspendLayout(); Clear(_history);
        foreach (var r in rows)
        {
            var lbl = new Label { AutoSize = true, Text = $"{When(r.t)}  {r.text}", ForeColor = r.c, Margin = new Padding(0, 3, 0, 3), MaximumSize = new Size(560, 0), UseMnemonic = false };
            if (r.cancel != null)
            {
                var x = r.cancel;
                _history.Controls.Add(new Entry(lbl, new[] { Btn(L("취소", "Cancel"), (_, _) => { x.Cts.Cancel(); x.State = L("취소하는 중", "Cancelling"); MarkDirty(); }, FlatButton.Kind.Danger, Ui.GCancel) }));
                continue;
            }
            var h = r.h; var acts = new List<Control> { lbl };
            if (h != null && h.Out && h.CanTake && DateTime.Now - h.T < Node.RecallFor)
                acts.Add(Btn(L("거두기…", "Take back…"), (_, _) => TakeBack(h), glyph: Ui.GSwap));
            if (h is { Out: true, Keeper: not null })
                acts.Add(Btn(L("도로 물리기", "Take back"), (_, _) => TakeKept(h), glyph: Ui.GSwap));
            if (h != null && h.Out && h.CanGoOn && h.Paths.Count > 0)
                acts.Add(Btn(L("켜지면 이어 보내기", "Continue when it's back"), (_, _) => { _app.GoOnLater(h); MarkDirty(); }, glyph: Ui.GSync));
            if (h != null && h.Out && h.Paths.Count > 0 && There(h).all)
                acts.Add(Btn(L("다시 보내기", "Send again"), async (_, _) => { if (h.Paths.FirstOrDefault(x => !File.Exists(x)) is { } lost) { Dlg.Say(this, L("다시 보내기", "Send again"), L("원본이 그 자리에 없습니다: ", "The original is no longer there: ") + Path.GetFileName(lost)); return; } await _app.Stage(h.Paths); if (h.Names != null) for (int k = 0; k < h.Paths.Count && k < h.Names.Count; k++) if (h.Names[k] != null) _app.StagedName[h.Paths[k]] = h.Names[k]; MarkDirty(); }, glyph: Ui.GAdd));
            if (h != null && h.Out && h.Text != null)
                acts.Add(Btn(L("다시 쓰기", "Reuse"), (_, _) => { _sendText.Text = h.Text.Replace("\r\n", "\n").Replace("\n", "\r\n"); }, glyph: Ui.GCopy));
            if (h != null && !h.Out && h.Ok && h.Paths.Count > 0 && There(h).any)
                acts.Add(Btn(L("열기", "Open"), (_, _) => { var f = h.Paths.First(File.Exists); _app.Node.Ledger.Opened(h.Paths); if (h.Paths.Count == 1) Process.Start("explorer.exe", $"/select,\"{f}\""); else App.OpenFolder(Path.GetDirectoryName(f)); }, glyph: Ui.GOpen));
            if (h != null && !h.Out && h.Text != null)
                acts.Add(Btn(L("복사", "Copy"), (_, _) => { try { Clipboard.SetText(h.Text); } catch { } }, glyph: Ui.GCopy));
            _history.Controls.Add(new Entry(lbl, acts.Skip(1)));
        }
        if (rows.Count == 0) _history.Controls.Add(Ui.Sub(q.Length > 0 ? L("찾는 기록이 없습니다", "Nothing found in the history") : L("아직 주고받은 것이 없습니다", "Nothing sent or received yet")));
        _history.ResumeLayout();
    }
    static string Pct(long a, long b) => b <= 0 ? "" : $"{a * 100 / b}%";
    /// <summary>" · 12.3 MB/s · 남은 시간 40초"</summary>
    static string Rate(double speed, double eta) => speed <= 0 ? "" : $" · {Net.NiceSize((long)speed)}/s" + (eta >= 0 ? L(" · 남은 시간 ", " · ") + Net.NiceEta(eta, I18n.En) + L("", " left") : "");

    async void Send(Peer p, List<string> files)
    {
        string text = _sendText.Text.Trim();
        if (files.Count == 0 && text.Length == 0) return;
        var names = files.Select(f => _app.StagedName.TryGetValue(f, out var n) ? n : null).ToList();
        var info = TakeInfo(files, names);
        _app.ClearStaged(); _sendText.Text = ""; MarkDirty();
        if (text.Length > 0 && !await _app.SendText(p.BaseUrl, p.Id, p.Name, text) && !IsDisposed && _sendText.Text.Length == 0) _sendText.Text = text;   // 못 보낸 글은 도로 넣어 둠
        if (files.Count > 0) await _app.SendTo(p.BaseUrl, p.Id, p.Name, files, names, info);
    }

    /// <summary>여러 기기에 한 번에: 기기를 고르는 작은 창 → 기기마다 동시에 보냄</summary>
    async void SendMany(List<string> files)
    {
        string text = _sendText.Text.Trim();
        if (files.Count == 0 && text.Length == 0) return;
        var peers = _app.Node.Disc.Peers;
        var pick = PickPeers(peers);
        if (pick.Count == 0) return;
        var names = files.Select(f => _app.StagedName.TryGetValue(f, out var n) ? n : null).ToList();
        var info = TakeInfo(files, names);
        _app.ClearStaged(); _sendText.Text = ""; MarkDirty();
        await _app.SendMany(pick, files, names, text, info);
    }

    List<Peer> PickPeers(List<Peer> peers)
    {
        var p = Pal.Cur;
        using var f = new Form { Text = L("PassOver · 여러 기기로 보내기", "PassOver · Send to several devices"), FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false, StartPosition = FormStartPosition.CenterParent,
            BackColor = p.Surface, ForeColor = p.Text, Font = Pal.Body, Padding = new Padding(18), AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ShowInTaskbar = false };
        f.HandleCreated += (_, _) => Pal.DarkTitle(f.Handle, p.Dark);
        var body = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, BackColor = p.Surface, Dock = DockStyle.Fill };
        body.Controls.Add(Ui.Text(L("보낼 기기를 고르세요", "Choose the devices"), Pal.CardTitle));
        body.Controls.Add(Ui.Sub(L("기기마다 따로 보내서, 하나가 실패해도 나머지는 계속 갑니다.", "Each device gets its own transfer, so one failure doesn't stop the rest.")));
        var checks = peers.Select(x => new CheckBox { Text = $"{x.Name}  ·  {x.Addr}" + (S.Trusted.Any(t => t.Id == x.Id) ? L("  · 짝지음", "  · paired") : ""), Tag = x, AutoSize = true, Checked = true, ForeColor = p.Text, Margin = new Padding(0, 6, 0, 0) }).ToList();
        foreach (var c in checks) body.Controls.Add(c);
        var ok = new FlatButton(L("보내기", "Send"), FlatButton.Kind.Primary, Ui.GSend);
        var cancel = new FlatButton(L("취소", "Cancel"), FlatButton.Kind.Normal, Ui.GCancel);
        ok.Click += (_, _) => { f.DialogResult = DialogResult.OK; f.Close(); };
        cancel.Click += (_, _) => { f.DialogResult = DialogResult.Cancel; f.Close(); };
        foreach (var c in checks) c.CheckedChanged += (_, _) => { int n = checks.Count(k => k.Checked); ok.Enabled = n > 0; ok.Text = L($"{n}대에 보내기", $"Send to {n}"); ok.Invalidate(); };
        ok.Text = L($"{checks.Count}대에 보내기", $"Send to {checks.Count}");
        var row = new Row(ok, cancel) { Margin = new Padding(0, 14, 0, 0) };
        body.Controls.Add(row);
        f.Controls.Add(body);
        return f.ShowDialog(this) == DialogResult.OK ? checks.Where(c => c.Checked).Select(c => (Peer)c.Tag).ToList() : new List<Peer>();
    }

    static void Bluetooth()
    {
        try { Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "fsquirt.exe"), "-send") { UseShellExecute = true }); }
        catch { App.OpenUrl("ms-settings:bluetooth"); }
    }

    // ───────────── 받기 · 기기 ─────────────
    TextBox _name, _addr, _pairAddr, _pairPin; Label _dir, _pin, _nodeUrl, _pairMsg, _upnp; PictureBox _nodeQr; FlowLayoutPanel _paired, _manual;

    void BuildDevices(FlowLayoutPanel page)
    {
        var c = Card(page, L("이 PC 로 받기", "Receive on this PC"), L("같은 Wi-Fi 의 폰 · 태블릿 · 다른 PC 는 이 QR 을 찍으면 앱 없이 브라우저로 이 PC 에 보낼 수 있습니다.", "Phones, tablets and other PCs on the same Wi-Fi can scan this QR to send to this PC from a browser, no app needed."));
        _nodeQr = c.Add(new PictureBox { Size = new Size(170, 170), SizeMode = PictureBoxSizeMode.Zoom, BackColor = Color.White, Margin = new Padding(0, 4, 0, 6) });
        _nodeUrl = c.Add(Ui.Text("", Pal.Bold));
        c.Add(new Row(Btn(L("주소 복사", "Copy address"), (_, _) => { try { Clipboard.SetText(_app.Node.MainUrl()); } catch { } }, glyph: Ui.GCopy)));
        c.Add(Ui.Text(L("이 기기 이름", "Device name"), Pal.Bold, null, new Padding(0, 10, 0, 0)));
        _name = Box(260); _name.Text = S.Name;
        c.Add(new Row(_name, Btn(L("바꾸기", "Change"), (_, _) => { if (_name.Text.Trim().Length > 0) { S.Name = _name.Text.Trim(); S.Save(); MarkDirty(); } }, glyph: Ui.GCheck)));
        c.Add(Ui.Text(L("받은 파일 저장 폴더", "Folder for received files"), Pal.Bold, null, new Padding(0, 10, 0, 0)));
        _dir = c.Add(Ui.Sub(S.SaveDir));
        c.Add(new Row(Btn(L("바꾸기…", "Change…"), (_, _) => { using var d = new FolderBrowserDialog { SelectedPath = S.SaveDir }; if (d.ShowDialog(this) == DialogResult.OK) { S.SaveDir = d.SelectedPath; S.Save(); _dir.Text = S.SaveDir; } }, glyph: Ui.GFolder),
            Btn(L("열기", "Open"), (_, _) => App.OpenFolder(S.SaveDir), glyph: Ui.GOpen)));
        var per = c.Add(new Switch(L("보낸 기기별 폴더에 나눠 받기", "A folder per sending device"), L("저장 폴더 안에 '보낸 기기 이름' 폴더를 만들어 담습니다", "Files go into a folder named after the sending device, inside the save folder")));
        per.Checked = S.SenderFolders; per.CheckedChanged += (_, _) => S.SenderFolders = per.Checked;
        var ask = c.Add(new Switch(L("받을 때마다 저장 위치 묻기", "Ask where to save every time"), L("짝지은 기기에서 와도 받기 창을 띄워 이번에 저장할 폴더를 고릅니다", "Shows the incoming window even for paired devices, so you can pick the folder for this transfer")));
        ask.Checked = S.AskSaveDir; ask.CheckedChanged += (_, _) => { S.AskSaveDir = ask.Checked; S.Save(); };
        var back = c.Add(new Switch(L("보낸 기기가 거둘 수 있게 하기", "Let the sender take files back"), L("받은 지 하루 안에, 아직 열지 않은 파일만 · 거두면 알려 드립니다", "Within a day, only files you haven't opened · you are told when it happens")));
        back.Checked = S.AllowRecall; back.CheckedChanged += (_, _) => { S.AllowRecall = back.Checked; S.Save(); };
        var auto = c.Add(new Switch(L("모든 기기에서 묻지 않고 받기", "Accept from every device without asking"), L("끄면 짝지은 기기만 바로 받고, 나머지는 받을지 묻습니다 (권장)", "When off, paired devices are accepted right away and others are asked first (recommended)")));
        var hid = new Switch(L("짝지은 기기에만 보이기", "Visible to paired devices only"), L("모르는 기기의 목록에 나오지 않고, 그쪽에서 오는 파일 · 글은 묻지도 않고 거절합니다. PIN 이 떠 있는 동안과 직접 만든 QR · 링크는 열립니다 (카페 · 학교 Wi-Fi 에서 권장)", "Unknown devices don't see this PC, and files or text from them are refused without asking. It stays open while a PIN is shown and for links you make (recommended on public Wi-Fi)"));
        hid.Checked = S.Hidden; hid.CheckedChanged += (_, _) => { S.Hidden = hid.Checked; S.Save(); _app.Node.Disc.Refresh(); MarkDirty(); }; c.Body.Controls.Add(hid); c.Body.Controls.SetChildIndex(hid, c.Body.Controls.GetChildIndex(auto));
        auto.Checked = S.AutoAccept;
        auto.CheckedChanged += (_, _) => { S.AutoAccept = auto.Checked; S.Save(); };
        var startup = c.Add(new Switch(L("Windows 시작할 때 트레이로 켜기", "Start in the tray when Windows starts"), L("켜 두어야 다른 기기에서 언제든 보낼 수 있습니다", "Keep it running so other devices can send anytime")));
        startup.Checked = App.StartWithWindows;
        startup.CheckedChanged += (_, _) => App.StartWithWindows = startup.Checked;
        var sendto = c.Add(new Switch(L("탐색기 오른쪽 클릭 › 보내기 › PassOver", "Explorer right-click › Send to › PassOver"), L("파일을 고르고 바로 PassOver 로 넘깁니다", "Pick files and hand them straight to PassOver")));
        sendto.Checked = App.InSendTo;
        sendto.CheckedChanged += (_, _) => { App.InSendTo = sendto.Checked; _app.SyncSendToDevices(); };

        BuildRules(page);

        var p = Card(page, L("짝짓기 (믿는 기기)", "Pairing (trusted devices)"), L("짝지은 기기끼리는 묻지 않고 받고, 클립보드를 함께 씁니다. 상대 기기에서 아래 PIN 을 넣거나, 상대 PIN 을 여기에 넣으세요.", "Paired devices send without asking and share the clipboard. Enter the PIN below on the other device, or enter its PIN here."));
        _pin = p.Add(Ui.Text("", Pal.Huge, P.Accent));
        p.Add(new Row(Btn(L("새 PIN", "New PIN"), (_, _) => { _app.Node.CurrentPin(true); MarkDirty(); }, glyph: Ui.GSync)));
        p.Add(Ui.Text(L("상대 기기의 PIN 으로 짝짓기", "Pair using the other device's PIN"), Pal.Bold, null, new Padding(0, 10, 0, 0)));
        _pairAddr = Box(220); _pairAddr.PlaceholderText = L("기기 이름 또는 주소", "Device name or address");
        _pairPin = Box(110); _pairPin.PlaceholderText = L("PIN 6자리", "6-digit PIN");
        p.Add(new Row(_pairAddr, _pairPin, Btn(L("짝짓기", "Pair"), async (_, _) => await PairWith(), FlatButton.Kind.Primary, Ui.GLock)));
        _pairMsg = p.Add(Ui.Sub(""));
        _paired = p.Add(List());

        BuildKept(page);
        BuildPairs(page);

        var m = Card(page, L("다른 망의 기기 (Tailscale · VPN)", "Devices on other networks (Tailscale · VPN)"), L("멀티캐스트로 찾을 수 없는 기기는 주소를 넣으면 같은 방식으로 주고받습니다 (예: 100.101.102.103 · my-pc.tailnet.ts.net). Tailscale 의 Taildrop 처럼 쓸 수 있습니다.", "Devices that multicast can't find work the same way once you add their address (e.g. 100.101.102.103 · my-pc.tailnet.ts.net). Works like Tailscale's Taildrop."));
        _addr = Box(300); _addr.PlaceholderText = L("IP 또는 이름[:포트]", "IP or name[:port]");
        m.Add(new Row(_addr, Btn(L("추가", "Add"), (_, _) => { string a = _addr.Text.Trim(); if (a.Length == 0) return; S.ManualPeers.Add(a); S.Save(); _addr.Text = ""; _app.Node.Disc.Refresh(); MarkDirty(); }, glyph: Ui.GAdd)));
        _manual = m.Add(List());

        var u = Card(page, L("인터넷에서도 받기 (UPnP)", "Receive from the internet (UPnP)"), L("공유기에 받기 포트를 자동으로 열어, 짝지은 기기가 같은 Wi-Fi 가 아니어도 (LTE · 밖) 이 PC 로 보낼 수 있게 합니다. 짝지은 기기는 같은 Wi-Fi → Tailscale · VPN → 인터넷 순으로 알아서 길을 찾습니다. 공유기 설정에서 UPnP 가 켜져 있어야 합니다.", "Opens the receive port on your router automatically, so paired devices can send to this PC even when they're not on the same Wi-Fi (mobile data, away). Paired devices find the way themselves: same Wi-Fi → Tailscale · VPN → internet. UPnP has to be on in the router's settings."));
        var up = u.Add(new Switch(L("UPnP 로 포트 자동 열기", "Open the port with UPnP"), L("기본 꺼짐 · 끄거나 PassOver 를 끝내거나 제거하면 닫습니다", "Off by default · closed when turned off, when PassOver quits and on uninstall")));
        up.Checked = S.Upnp;
        up.CheckedChanged += (_, _) =>
        {
            if (up.Checked == S.Upnp) return;
            if (up.Checked && !LabWarnForm.Ask(this, L("UPnP 로 포트 자동 열기", "Open the port with UPnP"),
                L($"• 공유기에 'PassOver' 포트 넘기기를 만듭니다: 바깥 TCP {S.Port} → 이 PC 의 {S.Port} (UPnP IGD · AddPortMapping, 1시간마다 갱신).\n• 이 PC 의 바깥 주소를 짝지은 기기에 알려 줍니다.", $"• Adds a 'PassOver' port forward on the router: outside TCP {S.Port} → this PC's {S.Port} (UPnP IGD · AddPortMapping, renewed hourly).\n• Tells paired devices this PC's outside address."),
                L("• 인터넷의 누구나 이 PC 의 받기 창구에 닿을 수 있습니다. 모르는 기기 · 브라우저가 보내면 여전히 받을지 묻지만, '모든 기기에서 묻지 않고 받기' 를 켰다면 꼭 끄세요.\n• 짝지은 1.12.0 이상 기기와는 암호화하지만, 브라우저 · 짝짓지 않은 기기 · 옛 버전과는 암호화하지 않습니다.\n• 통신사 공유 주소(CGNAT)인 집 · 회사 망에서는 열어도 닿지 않습니다.", "• Anyone on the internet can reach this PC's receiver. Unknown devices and browsers are still asked first, but turn off 'Accept from every device without asking' if it's on.\n• Traffic is encrypted with paired devices on 1.12.0 or newer, but not with browsers, unpaired devices or older versions.\n• Behind a carrier-shared address (CGNAT) it won't be reachable even when open."),
                L("이 스위치를 끄면 공유기에서 바로 닫습니다. PassOver 를 끝내거나 제거할 때도 닫습니다. 남아 있으면 공유기 관리 화면의 UPnP 목록에서 'PassOver' 를 지우세요.", "Turn this switch off and the router closes it right away; quitting or uninstalling PassOver closes it too. If one remains, delete 'PassOver' from the router's UPnP list.")))
            { up.Checked = false; return; }
            _app.Node.SetUpnp(up.Checked); MarkDirty();
        };
        _upnp = u.Add(Ui.Sub(""));
    }

    async Task PairWith()
    {
        string who = _pairAddr.Text.Trim(), pin = _pairPin.Text.Trim();
        if (who.Length == 0 || pin.Length < 4) { _pairMsg.Text = L("기기와 PIN 을 넣으세요", "Enter a device and its PIN"); return; }
        var peers = _app.Node.Disc.Peers;
        var peer = peers.FirstOrDefault(x => x.Name.Equals(who, StringComparison.OrdinalIgnoreCase)) ?? peers.FirstOrDefault(x => x.Name.Contains(who, StringComparison.OrdinalIgnoreCase));
        string url = peer?.BaseUrl ?? Net.ToBaseUrl(who);
        _pairMsg.Text = L("짝짓는 중…", "Pairing…");
        try { var t = await Client.Pair(S, url, pin); _pairMsg.Text = L($"✓ {t.Name} 와 짝지었습니다", $"✓ Paired with {t.Name}") + (t.Fresh ? L(" · 주고받는 것을 모두 암호화합니다", " · everything between you is encrypted") : L(" · 상대가 옛 버전이라 암호화하지 않습니다. 업데이트한 뒤 다시 짝지으세요.", " · not encrypted, because the other side has an older version. Update it and pair again.")); _pairPin.Text = ""; MarkDirty(); }
        catch (Exception ex) { _pairMsg.Text = L("실패: ", "Failed: ") + ex.Message; }
    }

    string _qrFor, _devSig, _shareSig, _clipSig;
    void RefreshDevices()
    {
        string url = _app.Node.MainUrl();
        _nodeUrl.Text = url;
        if (_qrFor != url) { _qrFor = url; var old = _nodeQr.Image; _nodeQr.Image = Qr.Make(url); old?.Dispose(); }
        _pin.Text = _app.Node.CurrentPin();
        _upnp.Text = !S.Upnp ? "" : _app.Node.Upnp.Status is { Length: > 0 } us ? us : L("공유기를 찾는 중…", "Looking for the router…");
        var peers = _app.Node.Disc.Peers;
        string dsig = string.Join("|", S.Trusted.Select(t => t.Id + t.Name + t.Locks + t.Fresh + peers.Any(p => p.Id == t.Id))) + "·" + string.Join("|", S.ManualPeers.Select(x => x + peers.Any(p => p.Manual && Net.ToBaseUrl(x).Contains(p.Addr))));
        if (dsig == _devSig) { RefreshRules(); RefreshKept(); RefreshPairs(); return; } _devSig = dsig;
        _paired.SuspendLayout();
        Clear(_paired);
        foreach (var t in S.Trusted.ToList())
        {
            bool online = peers.Any(p => p.Id == t.Id);
            _paired.Controls.Add(new Row(Ui.Text((online ? "● " : "○ ") + t.Name, Pal.Body, online ? P.Good : P.SubText, new Padding(0, 10, 12, 0)), LockNote(t),
                Btn(L("짝 끊기", "Unpair"), (_, _) => { S.Trust(l => l.Where(x => x.Id != t.Id)); _app.SyncSendToDevices(); MarkDirty(); }, glyph: Ui.GDelete)));
        }
        if (S.Trusted.Count == 0) _paired.Controls.Add(Ui.Sub(L("짝지은 기기가 없습니다", "No paired devices")));
        _paired.ResumeLayout();
        _manual.SuspendLayout();
        Clear(_manual);
        foreach (var a in S.ManualPeers.ToList())
        {
            string host; try { host = new Uri(Net.ToBaseUrl(a)).Host; } catch { host = a; }
            bool online = peers.Any(p => p.Manual && p.Addr == host);
            _manual.Controls.Add(new Row(Ui.Text((online ? "● " : "○ ") + a, Pal.Body, online ? P.Good : P.SubText, new Padding(0, 10, 12, 0)),
                Btn(L("빼기", "Remove"), (_, _) => { S.ManualPeers.Remove(a); S.Save(); MarkDirty(); }, glyph: Ui.GDelete)));
        }
        _manual.ResumeLayout();
        RefreshRules(); RefreshKept(); RefreshPairs();
    }

    // ───────────── QR · 링크 ─────────────
    TextBox _shareText; ComboBox _life; FlowLayoutPanel _shares;
    void BuildLinks(FlowLayoutPanel page)
    {
        var c = Card(page, L("새 공유", "New share"), L("파일은 '보내기' 화면의 QR · 링크 타일로, 글은 여기서. 이 PC 가 켜져 있는 동안 같은 망에서 열립니다.", "Files go through the QR · Link tile on the Send page; text goes here. Opens on the same network while this PC is on."));
        _shareText = c.Add(Ui.Input(new TextBox { Multiline = true, Height = 80, BorderStyle = BorderStyle.FixedSingle, Tag = "fill", ScrollBars = ScrollBars.Vertical, PlaceholderText = L("공유할 글 · 링크", "Text or link to share") }));
        _life = Ui.Input(new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 110, Margin = new Padding(0, 8, 8, 4) });
        _life.Items.AddRange(new object[] { L("10분", "10 min"), L("1시간", "1 hour"), L("하루", "1 day") }); _life.SelectedIndex = 1;
        c.Add(new Row(_life,
            Btn(L("글 링크 만들기", "Make a text link"), (_, _) => { if (_shareText.Text.Trim().Length > 0) { MakeShare(null, _shareText.Text); _shareText.Text = ""; } }, FlatButton.Kind.Primary, Ui.GLink),
            Btn(L("파일 링크 만들기…", "Make a file link…"), async (_, _) => { var f = await TakeOrPick(); if (f.Count > 0) MakeShare(f, null); }, glyph: Ui.GAdd)));
        _shares = Card(page, L("지금 공유 중", "Shared now")).Add(List());
    }

    TimeSpan Life => _life?.SelectedIndex switch { 0 => TimeSpan.FromMinutes(10), 2 => TimeSpan.FromDays(1), _ => TimeSpan.FromHours(1) };
    /// <summary>Wi-Fi 없이: Windows 모바일 핫스팟을 켜고 Wi-Fi QR + 주소 QR. 올려 둔 파일이 있으면 그 파일 받기 링크, 없으면 이 PC 로 보내기 · 받기 페이지</summary>
    async void HotspotSend(List<string> files)
    {
        string why = Hotspot.WhyNot();
        if (why != null) { MessageBox.Show(this, why, L("Wi-Fi 없이 보내기", "Send without Wi-Fi")); return; }
        if (!Hotspot.Ours && !LabWarnForm.Ask(this, L("Wi-Fi 없이 보내기 (모바일 핫스팟)", "Send without Wi-Fi (Mobile Hotspot)"),
                L("• Windows '모바일 핫스팟' 을 켭니다 (설정 › 네트워크 › 모바일 핫스팟 과 같음). 이름 · 암호는 Windows 설정에 있는 그대로 씁니다.\n• 받는 기기가 Wi-Fi QR 로 붙으면 이 PC 의 192.168.137.1 로 주고받습니다.", "• Turns on Windows 'Mobile hotspot' (same as Settings › Network › Mobile hotspot), with the name and password already set in Windows.\n• Once the other device joins by the Wi-Fi QR, files go over this PC's 192.168.137.1."),
                L("• 이 PC 의 인터넷을 붙은 기기와 나눠 씁니다 (데이터 요금제 유선 · 테더링이면 요금이 들 수 있음).\n• 핫스팟을 켜는 동안 이 PC 의 Wi-Fi 가 잠깐 끊길 수 있습니다.", "• This PC's internet is shared with devices that join (watch out on metered connections).\n• This PC's Wi-Fi may drop for a moment while the hotspot starts."),
                L("이 창을 닫으면 PassOver 가 켠 핫스팟은 꺼집니다. 원래 켜져 있던 핫스팟은 그대로 둡니다.", "Closing the window turns off the hotspot PassOver started; a hotspot that was already on stays on.")))
            return;
        (string ssid, string pass) ap;
        try { ap = await Hotspot.Start(); }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, L("Wi-Fi 없이 보내기", "Send without Wi-Fi")); return; }
        string text = _sendText.Text.Trim(), path = "/";
        if (files.Count > 0 || text.Length > 0)
        {
            var sh = _app.Node.CreateShare(files, text.Length > 0 ? text : null, TimeSpan.FromHours(1));
            path = "/s/" + sh.Token; _app.ClearStaged(); _sendText.Text = ""; MarkDirty();
        }
        string url = $"http://{Hotspot.Ip}:{_app.Node.Port}{path}";
        static string Esc(string v) => (v ?? "").Replace("\\", "\\\\").Replace(";", "\\;").Replace(",", "\\,").Replace(":", "\\:").Replace("\"", "\\\"");
        var p = Pal.Cur;
        using var f = new Form { Text = L("PassOver · Wi-Fi 없이 보내기", "PassOver · Send without Wi-Fi"), FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false, StartPosition = FormStartPosition.CenterParent,
            BackColor = p.Surface, ForeColor = p.Text, Font = Pal.Body, Padding = new Padding(18), AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ShowInTaskbar = false };
        f.HandleCreated += (_, _) => Pal.DarkTitle(f.Handle, p.Dark);
        var body = new FlowLayoutPanel { FlowDirection = FlowDirection.LeftToRight, WrapContents = false, AutoSize = true, BackColor = p.Surface, Dock = DockStyle.Fill };
        Control Step(string title, string qr, string sub)
        {
            var col = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, BackColor = p.Surface, Margin = new Padding(0, 0, 24, 0) };
            col.Controls.Add(Ui.Text(title, Pal.CardTitle));
            col.Controls.Add(new PictureBox { Image = Qr.Make(qr, 6), Size = new Size(220, 220), SizeMode = PictureBoxSizeMode.Zoom, BackColor = Color.White, Margin = new Padding(0, 6, 0, 6) });
            col.Controls.Add(new Label { AutoSize = true, MaximumSize = new Size(240, 0), Text = sub, ForeColor = p.SubText });
            return col;
        }
        body.Controls.Add(Step(L("1. 이 Wi-Fi 에 붙기", "1. Join this Wi-Fi"), $"WIFI:T:WPA;S:{Esc(ap.ssid)};P:{Esc(ap.pass)};;", $"{ap.ssid}\n{L("암호", "Password")}: {ap.pass}"));
        body.Controls.Add(Step(path == "/" ? L("2. 열어서 주고받기", "2. Open to send or receive") : L("2. 열어서 받기", "2. Open to download"), url, url + "\n" + (path == "/" ? L("받는 쪽은 앱이 없어도 됩니다 (브라우저)", "No app needed on the other side (browser)") : L("1시간 동안 열립니다", "Open for 1 hour"))));
        var outer = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, BackColor = p.Surface, Dock = DockStyle.Fill };
        outer.Controls.Add(Ui.Sub(L("받는 기기에 Wi-Fi 가 없거나 다른 망이어도 됩니다. 1번 QR 을 카메라로 찍어 붙은 뒤 2번 QR 을 여세요.", "The other device can have no Wi-Fi or be on another network. Scan QR 1 with its camera to join, then open QR 2.")));
        outer.Controls.Add(body);
        var close = new FlatButton(Hotspot.Ours ? L("끝내기 (핫스팟 끄기)", "Done (turn hotspot off)") : L("닫기", "Close"), FlatButton.Kind.Primary, Ui.GCancel);
        close.Click += (_, _) => f.Close();
        outer.Controls.Add(new Row(close) { Margin = new Padding(0, 12, 0, 0) });
        f.Controls.Add(outer);
        f.ShowDialog(this);
        await Hotspot.Stop();
    }

    void MakeShare(List<string> files, string text)
    {
        _app.Node.CreateShare(files, text, Life);
        if (files != null) _app.ClearStaged();
        ShowPage("links"); MarkDirty();
    }

    void RefreshLinks()
    {
        string ssig = _app.Node.MainUrl() + string.Join("|", _app.Node.Shares.Select(s => $"{s.Token}{(int)(s.Expires - DateTime.Now).TotalMinutes}{s.Downloads}")); if (ssig == _shareSig) return; _shareSig = ssig;
        _shares.SuspendLayout();
        Clear(_shares);
        foreach (var sh in _app.Node.Shares.OrderByDescending(s => s.Expires))
        {
            string url = _app.Node.MainUrl("/s/" + sh.Token);
            var box = new FlowLayoutPanel { FlowDirection = FlowDirection.LeftToRight, AutoSize = true, WrapContents = false, BackColor = P.Surface, Margin = new Padding(0, 6, 0, 10) };
            box.Controls.Add(new PictureBox { Image = Qr.Make(url, 5), Size = new Size(150, 150), SizeMode = PictureBoxSizeMode.Zoom, BackColor = Color.White, Margin = new Padding(0, 0, 16, 0) });
            var col = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false, BackColor = P.Surface };
            col.Controls.Add(Ui.Text(sh.Title, Pal.CardTitle));
            col.Controls.Add(Ui.Sub(L($"{(int)Math.Max(0, (sh.Expires - DateTime.Now).TotalMinutes)}분 남음 · 내려받기 {sh.Downloads}회", $"{(int)Math.Max(0, (sh.Expires - DateTime.Now).TotalMinutes)} min left · {sh.Downloads} downloads")));
            col.Controls.Add(Ui.Text(url, Pal.Body, P.Accent));
            var s = sh;
            col.Controls.Add(new Row(Btn(L("주소 복사", "Copy address"), (_, _) => { try { Clipboard.SetText(url); } catch { } }, glyph: Ui.GCopy),
                Btn(L("브라우저로 열기", "Open in browser"), (_, _) => App.OpenUrl(url), glyph: Ui.GOpen),
                Btn(L("끝내기", "Quit"), (_, _) => { _app.Node.StopShare(s.Token); MarkDirty(); }, FlatButton.Kind.Danger, Ui.GCancel)));
            box.Controls.Add(col);
            _shares.Controls.Add(box);
        }
        if (_shares.Controls.Count == 0) _shares.Controls.Add(Ui.Sub(L("공유 중인 것이 없습니다", "Nothing is being shared")));
        _shares.ResumeLayout();
    }

    // ───────────── 클립보드 ─────────────
    Row _clipTargets; FlowLayoutPanel _inbox;
    void BuildClip(FlowLayoutPanel page)
    {
        var c = Card(page, L("클립보드 동기화", "Clipboard sync"));
        var sync = c.Add(new Switch(L("짝지은 기기와 클립보드 함께 쓰기", "Share the clipboard with paired devices"), L("이 PC 에서 복사한 글이 짝지은 기기로 가고, 그쪽에서 복사한 글이 여기로 옵니다 (글만)", "Text you copy on this PC goes to paired devices, and text copied there comes here (text only)")));
        sync.Checked = S.ClipSync;
        sync.CheckedChanged += (_, _) => { S.ClipSync = sync.Checked; S.Save(); };
        var s = Card(page, L("지금 클립보드 보내기", "Send the clipboard now"), L("한 번만 보내기 (짝짓지 않은 기기도 됩니다)", "Send once (works for unpaired devices too)"));
        _clipTargets = s.Add(FillRow());
        _inbox = Card(page, L("받은 글", "Received text"), L("누르면 복사합니다", "Click to copy")).Add(List());
    }

    void RefreshClip()
    {
        string csig = string.Join("|", _app.Node.Disc.Peers.Select(p => p.Id + p.Name + p.BaseUrl)) + "·" + _app.Node.Inbox.Count + (_app.Node.Inbox.FirstOrDefault()?.Time.Ticks ?? 0); if (csig == _clipSig) return; _clipSig = csig;
        _clipTargets.SuspendLayout();
        Clear(_clipTargets);
        foreach (var peer in _app.Node.Disc.Peers)
        {
            var p = peer;
            _clipTargets.Controls.Add(Btn(p.Name, async (_, _) =>
            {
                string t = ""; try { t = Clipboard.GetText(); } catch { }
                if (t.Length == 0) { _app.Notify("PassOver", L("클립보드에 글이 없습니다", "The clipboard has no text")); return; }
                try { await Client.SendText(S, p.BaseUrl, p.Id, t, S.Trusted.Any(x => x.Id == p.Id)); _app.Notify(L("보냈습니다", "Sent"), p.Name); }
                catch (Exception ex) { _app.Notify(L("보내지 못했습니다", "Could not send"), ex.Message); }
            }, glyph: Ui.GSend));
        }
        _clipTargets.Controls.Add(Btn(L("QR · 링크로", "As QR · link"), (_, _) => { string t = ""; try { t = Clipboard.GetText(); } catch { } if (t.Length > 0) MakeShare(null, t); }, glyph: Ui.GQr));
        _clipTargets.ResumeLayout();
        _inbox.SuspendLayout();
        Clear(_inbox);
        foreach (var m in _app.Node.Inbox.Take(30).ToList())
        {
            string one = m.Text.Replace("\r", "").Replace('\n', ' ');
            var l = new Label { AutoSize = true, Cursor = Cursors.Hand, Margin = new Padding(0, 4, 0, 4), ForeColor = P.Text, Text = $"{m.Time:HH:mm}  {m.FromName}{(m.Clip ? L(" (클립보드)", " (clipboard)") : "")}:  {(one.Length > 120 ? one[..120] + "…" : one)}" };
            var mm = m; l.Click += (_, _) => { try { Clipboard.SetText(mm.Text); l.ForeColor = P.Good; } catch { } };
            _inbox.Controls.Add(l);
        }
        if (_inbox.Controls.Count == 0) _inbox.Controls.Add(Ui.Sub(L("받은 글이 없습니다. 다른 기기 · 브라우저에서 이 PC 로 글을 보내면 여기에 쌓입니다.", "No text received yet. Text sent to this PC from other devices or browsers piles up here.")));
        _inbox.ResumeLayout();
    }

    void RefreshAll()
    {
        int peers = _app.Node.Disc.Peers.Count;
        _sideStatus.Text = $"● {S.Name}\n" + (_app.Node.Receiving ? L($"받는 중 · 주변 기기 {peers}대", $"Receiving · {peers} nearby") : L($"받기 꺼짐 · 주변 기기 {peers}대", $"Not receiving · {peers} nearby")) + $"\n{_app.Node.MainUrl().Replace("http://", "")}";
        switch (Current)
        {
            case "home": RefreshHome(); break;
            case "devices": RefreshDevices(); break;
            case "links": RefreshLinks(); break;
            case "clip": RefreshClip(); break;
        }
        var page = _pages.FirstOrDefault(p => p.key == Current).page;
        if (page != null) FitPage(page);
    }
}
