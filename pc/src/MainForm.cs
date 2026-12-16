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
    public string Current { get; private set; } = "home";
    bool _dirty = true;
    const string WebUrl = "https://kgy9948.github.io/ShareNow/app/";

    public MainForm(App app)
    {
        _app = app;
        NoFlicker.CloakUntilPainted(this);
        Text = "ShareNow"; Font = Pal.Body;
        ClientSize = new Size(1020, 720); MinimumSize = new Size(880, 600);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = P.Window; ForeColor = P.Text;
        try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
        AllowDrop = true;
        DragEnter += (_, e) => { if (e.Data.GetDataPresent(DataFormats.FileDrop)) e.Effect = DragDropEffects.Copy; };
        DragDrop += (_, e) => { if (e.Data.GetData(DataFormats.FileDrop) is string[] f) { _app.Stage(f); ShowPage("home"); } };

        Controls.Add(_content); Controls.Add(_side);
        _side.BackColor = P.Sidebar; _nav.BackColor = P.Sidebar; _sideStatus.BackColor = P.Sidebar; _sideStatus.ForeColor = P.SubText;
        _side.Paint += (_, e) => { using var pen = new Pen(P.Border); e.Graphics.DrawLine(pen, _side.Width - 1, 0, _side.Width - 1, _side.Height); };
        _side.Controls.Add(_nav); _side.Controls.Add(_sideStatus);

        AddPage("home", Ui.GShare, "보내기", BuildHome);
        AddPage("devices", Ui.GDevices, "받기 · 기기", BuildDevices);
        AddPage("links", Ui.GQr, "QR · 링크", BuildLinks);
        AddPage("clip", Ui.GPaste, "클립보드", BuildClip);
        AddPage("memo", Ui.GNote, "클라우드 메모", BuildMemo);
        AddPage("web", Ui.GGlobe, "인터넷 · 다른 기기", BuildWeb);
        _nav.Controls.Add(new Panel { Height = 1, Width = 178, BackColor = P.Border, Margin = new Padding(6, 6, 6, 10) });
        AddPage("theme", Ui.GTheme, "테마", BuildTheme);
        AddPage("about", Ui.GInfo, "정보", BuildAbout);
        ShowPage("home");

        _app.Changed += MarkDirty;
        FormClosed += (_, _) => _app.Changed -= MarkDirty;
        var t = new System.Windows.Forms.Timer { Interval = 600 };
        t.Tick += (_, _) => { if (_dirty) { _dirty = false; RefreshAll(); } };
        t.Start();
        FormClosed += (_, _) => t.Dispose();
    }

    void MarkDirty() => _dirty = true;
    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Pal.DarkTitle(Handle, P.Dark); }

    void AddPage(string key, string glyph, string title, Action<FlowLayoutPanel> build)
    {
        var nav = new NavItem(glyph, title) { Width = 188 };
        nav.Click += (_, _) => ShowPage(key);
        _nav.Controls.Add(nav);
        var page = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true, Padding = new Padding(28, 22, 28, 12), BackColor = P.Window, Visible = false };
        page.Controls.Add(Ui.Text(key == "home" ? "ShareNow" : title, Pal.Huge, P.Text, new Padding(0, 0, 0, 2)));
        page.Controls.Add(Ui.Sub(PageSub(key), new Padding(2, 0, 0, 14)));
        build(page);
        page.Resize += (_, _) => FitPage(page);
        _content.Controls.Add(page);
        _pages.Add((key, nav, page));
    }

    static string PageSub(string key) => key switch
    {
        "home" => "끌어다 놓고, 보낼 곳을 누르세요. 받는 쪽에 앱이 없어도 됩니다 (QR · 링크 · 웹).",
        "devices" => "이 PC 로 받기 · 짝지은 기기 · 다른 망(Tailscale) 기기",
        "links" => "같은 Wi-Fi 의 어떤 기기든 QR 을 찍거나 주소를 열면 브라우저로 받습니다",
        "clip" => "짝지은 기기와 복사 · 붙여넣기를 함께 쓰기",
        "memo" => "내 GitHub 의 비밀 Gist 에 메모를 보관하고 어디서나 열기",
        "web" => "인터넷 너머 · 폰 · Linux · 명령줄",
        "theme" => "심플 라이트 · 심플 다크 · Windows 따라가기",
        "about" => "버전 · 업데이트 · 문의",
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
                    if (x.Tag as string == "fill") { x.Width = inner - x.Margin.Horizontal; if (x is FlowLayoutPanel f) f.MaximumSize = new Size(x.Width, 0); }
            }
            else if (c is Label l) l.MaximumSize = new Size(w, 0);
        page.ResumeLayout();
    }

    public void ShowPage(string key) => NoFlicker.Freeze(this, () =>
    {
        if (!_pages.Any(p => p.key == key)) key = "home";
        Current = key;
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
    DropZone _drop; Label _staged; Row _targets; FlowLayoutPanel _history; FlatButton _clear;

    void BuildHome(FlowLayoutPanel page)
    {
        var c = Card(page, "보낼 것");
        _drop = c.Add(new DropZone { Tag = "fill" });
        _drop.Click += (_, _) => PickFiles();
        _drop.Dropped += f => _app.Stage(f);
        _staged = c.Add(Ui.Sub(""));
        _clear = Btn("비우기", (_, _) => { _app.Staged.Clear(); MarkDirty(); }, glyph: Ui.GDelete);
        c.Add(new Row(Btn("파일 고르기", (_, _) => PickFiles(), glyph: Ui.GAdd), Btn("폴더 고르기", (_, _) => PickFolder(), glyph: Ui.GFolder), _clear));

        var t = Card(page, "보낼 곳", "누르면 올려 둔 파일을 보냅니다 (없으면 고르기). 타일에 파일을 바로 끌어다 놓아도 됩니다.");
        _targets = t.Add(FillRow());

        var h = Card(page, "주고받은 기록");
        _history = h.Add(List());
        h.Add(new Row(Btn("받은 폴더 열기", (_, _) => App.OpenFolder(S.SaveDir), glyph: Ui.GOpen)));
    }

    public void PickFiles()
    {
        using var d = new OpenFileDialog { Multiselect = true, Title = "보낼 파일" };
        if (d.ShowDialog(this) == DialogResult.OK) _app.Stage(d.FileNames);
    }
    void PickFolder()
    {
        using var d = new FolderBrowserDialog { Description = "보낼 폴더 (안의 파일을 모두 보냅니다)" };
        if (d.ShowDialog(this) == DialogResult.OK) _app.Stage(new[] { d.SelectedPath });
    }
    List<string> TakeOrPick()
    {
        if (_app.Staged.Count == 0) PickFiles();
        return _app.Staged.ToList();
    }

    void RefreshHome()
    {
        long size = _app.Staged.Sum(f => { try { return new FileInfo(f).Length; } catch { return 0L; } });
        _staged.Text = _app.Staged.Count == 0 ? "올려 둔 파일이 없습니다" : $"{_app.Staged.Count}개 · {Net.NiceSize(size)} — " + string.Join(", ", _app.Staged.Take(4).Select(Path.GetFileName)) + (_app.Staged.Count > 4 ? " …" : "");
        _clear.Visible = _app.Staged.Count > 0;
        _drop.Title = _app.Staged.Count == 0 ? "여기에 파일 · 폴더를 끌어다 놓으세요" : $"{_app.Staged.Count}개 올려 둠 · 더 놓아도 됩니다";
        _drop.Sub = _app.Staged.Count == 0 ? "또는 눌러서 고르기" : "아래 '보낼 곳'을 누르세요";
        _drop.Invalidate();

        _targets.SuspendLayout();
        Clear(_targets);
        var peers = _app.Node.Disc.Peers;
        foreach (var peer in peers)
        {
            bool paired = S.Trusted.Any(x => x.Id == peer.Id);
            var tile = new TargetTile(peer.Os switch { "android" => Ui.GPhone, "linux" => Ui.GCode, _ => Ui.GPc }, peer.Name, (paired ? "짝지음 · " : "") + peer.Addr, paired);
            var p = peer;
            tile.Click += (_, _) => Send(p, TakeOrPick());
            tile.Dropped += f => { _app.Stage(f); Send(p, _app.Staged.ToList()); };
            _targets.Controls.Add(tile);
        }
        var qr = new TargetTile(Ui.GQr, "QR · 링크", "앱 없이 브라우저로");
        qr.Click += (_, _) => { var f = TakeOrPick(); if (f.Count > 0) MakeShare(f, null); };
        qr.Dropped += f => { _app.Stage(f); MakeShare(_app.Staged.ToList(), null); };
        var web = new TargetTile(Ui.GGlobe, "인터넷 (웹)", "다른 망 · 어디서나");
        web.Click += (_, _) => App.OpenUrl(WebUrl);
        web.Dropped += _ => App.OpenUrl(WebUrl);
        var bt = new TargetTile(Ui.GBluetooth, "블루투스", "Windows 파일 전송");
        bt.Click += (_, _) => Bluetooth();
        bt.Dropped += _ => Bluetooth();
        _targets.Controls.AddRange(new Control[] { qr, web, bt });
        if (peers.Count == 0)
            _targets.Controls.Add(new Label { AutoSize = true, MaximumSize = new Size(600, 0), ForeColor = P.SubText, Margin = new Padding(0, 10, 0, 4), Text = "주변에 ShareNow 기기가 아직 없습니다. 상대 기기에서 ShareNow 를 켜거나(폰 · PC · Linux), 앱이 없으면 'QR · 링크'를 쓰세요. 다른 망(Tailscale)이면 '받기 · 기기'에서 주소를 추가합니다." });
        _targets.ResumeLayout();

        _history.SuspendLayout();
        Clear(_history);
        var rows = new List<(DateTime t, string text, Color c)>();
        foreach (var o in _app.Outgoing.Take(10))
            rows.Add((o.Time, $"↑ {o.Title} → {o.To} · {(o.Done || o.Failed ? o.State : $"{o.State} {Pct(o.Sent, o.Total)}")}", o.Failed ? P.Danger : o.Done ? P.Text : P.Accent));
        foreach (var i in _app.Node.Transfers.Take(10))
            rows.Add((i.Started, $"↓ {i.Title} ← {i.FromName} · " + i.State switch
            {
                XferState.Asking => "묻는 중", XferState.Receiving => "받는 중 " + Pct(i.Received, i.Total), XferState.Done => "받음 · " + Net.NiceSize(i.Total),
                XferState.Rejected => "거절함", _ => "실패 " + i.Error
            }, i.State == XferState.Failed ? P.Danger : i.State == XferState.Receiving ? P.Accent : P.Text));
        foreach (var r in rows.OrderByDescending(r => r.t).Take(12))
            _history.Controls.Add(new Label { AutoSize = true, Text = $"{r.t:HH:mm}  {r.text}", ForeColor = r.c, Margin = new Padding(0, 3, 0, 3) });
        if (rows.Count == 0) _history.Controls.Add(Ui.Sub("아직 주고받은 것이 없습니다"));
        _history.ResumeLayout();
    }
    static string Pct(long a, long b) => b <= 0 ? "" : $"{a * 100 / b}%";

    async void Send(Peer p, List<string> files)
    {
        if (files.Count == 0) return;
        _app.Staged.Clear(); MarkDirty();
        await _app.SendTo(p.BaseUrl, p.Id, p.Name, files);
    }

    static void Bluetooth()
    {
        try { Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "fsquirt.exe"), "-send") { UseShellExecute = true }); }
        catch { App.OpenUrl("ms-settings:bluetooth"); }
    }

    // ───────────── 받기 · 기기 ─────────────
    TextBox _name, _addr, _pairAddr, _pairPin; Label _dir, _pin, _nodeUrl, _pairMsg; PictureBox _nodeQr; FlowLayoutPanel _paired, _manual;

    void BuildDevices(FlowLayoutPanel page)
    {
        var c = Card(page, "이 PC 로 받기", "같은 Wi-Fi 의 폰 · 태블릿 · 다른 PC 는 이 QR 을 찍으면 앱 없이 브라우저로 이 PC 에 보낼 수 있습니다.");
        _nodeQr = c.Add(new PictureBox { Size = new Size(170, 170), SizeMode = PictureBoxSizeMode.Zoom, BackColor = Color.White, Margin = new Padding(0, 4, 0, 6) });
        _nodeUrl = c.Add(Ui.Text("", Pal.Bold));
        c.Add(new Row(Btn("주소 복사", (_, _) => { try { Clipboard.SetText(_app.Node.MainUrl()); } catch { } }, glyph: Ui.GCopy)));
        c.Add(Ui.Text("이 기기 이름", Pal.Bold, null, new Padding(0, 10, 0, 0)));
        _name = Box(260); _name.Text = S.Name;
        c.Add(new Row(_name, Btn("바꾸기", (_, _) => { if (_name.Text.Trim().Length > 0) { S.Name = _name.Text.Trim(); S.Save(); MarkDirty(); } }, glyph: Ui.GCheck)));
        c.Add(Ui.Text("받은 파일 저장 폴더", Pal.Bold, null, new Padding(0, 10, 0, 0)));
        _dir = c.Add(Ui.Sub(S.SaveDir));
        c.Add(new Row(Btn("바꾸기…", (_, _) => { using var d = new FolderBrowserDialog { SelectedPath = S.SaveDir }; if (d.ShowDialog(this) == DialogResult.OK) { S.SaveDir = d.SelectedPath; S.Save(); _dir.Text = S.SaveDir; } }, glyph: Ui.GFolder),
            Btn("열기", (_, _) => App.OpenFolder(S.SaveDir), glyph: Ui.GOpen)));
        var auto = c.Add(new Switch("모든 기기에서 묻지 않고 받기", "끄면 짝지은 기기만 바로 받고, 나머지는 받을지 묻습니다 (권장)"));
        auto.Checked = S.AutoAccept;
        auto.CheckedChanged += (_, _) => { S.AutoAccept = auto.Checked; S.Save(); };
        var startup = c.Add(new Switch("Windows 시작할 때 트레이로 켜기", "켜 두어야 다른 기기에서 언제든 보낼 수 있습니다"));
        startup.Checked = App.StartWithWindows;
        startup.CheckedChanged += (_, _) => App.StartWithWindows = startup.Checked;
        var sendto = c.Add(new Switch("탐색기 오른쪽 클릭 › 보내기 › ShareNow", "파일을 고르고 바로 ShareNow 로 넘깁니다"));
        sendto.Checked = App.InSendTo;
        sendto.CheckedChanged += (_, _) => App.InSendTo = sendto.Checked;

        var p = Card(page, "짝짓기 (믿는 기기)", "짝지은 기기끼리는 묻지 않고 받고, 클립보드를 함께 씁니다. 상대 기기에서 아래 PIN 을 넣거나, 상대 PIN 을 여기에 넣으세요.");
        _pin = p.Add(Ui.Text("", Pal.Huge, P.Accent));
        p.Add(new Row(Btn("새 PIN", (_, _) => { _app.Node.CurrentPin(true); MarkDirty(); }, glyph: Ui.GSync)));
        p.Add(Ui.Text("상대 기기의 PIN 으로 짝짓기", Pal.Bold, null, new Padding(0, 10, 0, 0)));
        _pairAddr = Box(220); _pairAddr.PlaceholderText = "기기 이름 또는 주소";
        _pairPin = Box(110); _pairPin.PlaceholderText = "PIN 6자리";
        p.Add(new Row(_pairAddr, _pairPin, Btn("짝짓기", async (_, _) => await PairWith(), FlatButton.Kind.Primary, Ui.GLock)));
        _pairMsg = p.Add(Ui.Sub(""));
        _paired = p.Add(List());

        var m = Card(page, "다른 망의 기기 (Tailscale · VPN)", "멀티캐스트로 찾을 수 없는 기기는 주소를 넣으면 같은 방식으로 주고받습니다 (예: 100.101.102.103 · my-pc.tailnet.ts.net). Tailscale 의 Taildrop 처럼 쓸 수 있습니다.");
        _addr = Box(300); _addr.PlaceholderText = "IP 또는 이름[:포트]";
        m.Add(new Row(_addr, Btn("추가", (_, _) => { string a = _addr.Text.Trim(); if (a.Length == 0) return; S.ManualPeers.Add(a); S.Save(); _addr.Text = ""; _app.Node.Disc.Refresh(); MarkDirty(); }, glyph: Ui.GAdd)));
        _manual = m.Add(List());
    }

    async Task PairWith()
    {
        string who = _pairAddr.Text.Trim(), pin = _pairPin.Text.Trim();
        if (who.Length == 0 || pin.Length < 4) { _pairMsg.Text = "기기와 PIN 을 넣으세요"; return; }
        var peers = _app.Node.Disc.Peers;
        var peer = peers.FirstOrDefault(x => x.Name.Equals(who, StringComparison.OrdinalIgnoreCase)) ?? peers.FirstOrDefault(x => x.Name.Contains(who, StringComparison.OrdinalIgnoreCase));
        string url = peer?.BaseUrl ?? Net.ToBaseUrl(who);
        _pairMsg.Text = "짝짓는 중…";
        try { var t = await Client.Pair(S, url, pin); _pairMsg.Text = $"✓ {t.Name} 와 짝지었습니다"; _pairPin.Text = ""; MarkDirty(); }
        catch (Exception ex) { _pairMsg.Text = "실패: " + ex.Message; }
    }

    string _qrFor;
    void RefreshDevices()
    {
        string url = _app.Node.MainUrl();
        _nodeUrl.Text = url;
        if (_qrFor != url) { _qrFor = url; var old = _nodeQr.Image; _nodeQr.Image = Qr.Make(url); old?.Dispose(); }
        _pin.Text = _app.Node.CurrentPin();
        var peers = _app.Node.Disc.Peers;
        _paired.SuspendLayout();
        Clear(_paired);
        foreach (var t in S.Trusted.ToList())
        {
            bool online = peers.Any(p => p.Id == t.Id);
            _paired.Controls.Add(new Row(Ui.Text((online ? "● " : "○ ") + t.Name, Pal.Body, online ? P.Good : P.SubText, new Padding(0, 10, 12, 0)),
                Btn("짝 끊기", (_, _) => { S.Trusted.RemoveAll(x => x.Id == t.Id); S.Save(); MarkDirty(); }, glyph: Ui.GDelete)));
        }
        if (S.Trusted.Count == 0) _paired.Controls.Add(Ui.Sub("짝지은 기기가 없습니다"));
        _paired.ResumeLayout();
        _manual.SuspendLayout();
        Clear(_manual);
        foreach (var a in S.ManualPeers.ToList())
        {
            string host; try { host = new Uri(Net.ToBaseUrl(a)).Host; } catch { host = a; }
            bool online = peers.Any(p => p.Manual && p.Addr == host);
            _manual.Controls.Add(new Row(Ui.Text((online ? "● " : "○ ") + a, Pal.Body, online ? P.Good : P.SubText, new Padding(0, 10, 12, 0)),
                Btn("빼기", (_, _) => { S.ManualPeers.Remove(a); S.Save(); MarkDirty(); }, glyph: Ui.GDelete)));
        }
        _manual.ResumeLayout();
    }

    // ───────────── QR · 링크 ─────────────
    TextBox _shareText; ComboBox _life; FlowLayoutPanel _shares;
    void BuildLinks(FlowLayoutPanel page)
    {
        var c = Card(page, "새 공유", "파일은 '보내기' 화면의 QR · 링크 타일로, 글은 여기서. 이 PC 가 켜져 있는 동안 같은 망에서 열립니다.");
        _shareText = c.Add(Ui.Input(new TextBox { Multiline = true, Height = 80, BorderStyle = BorderStyle.FixedSingle, Tag = "fill", ScrollBars = ScrollBars.Vertical, PlaceholderText = "공유할 글 · 링크" }));
        _life = Ui.Input(new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 110, Margin = new Padding(0, 8, 8, 4) });
        _life.Items.AddRange(new object[] { "10분", "1시간", "하루" }); _life.SelectedIndex = 1;
        c.Add(new Row(_life,
            Btn("글 링크 만들기", (_, _) => { if (_shareText.Text.Trim().Length > 0) { MakeShare(null, _shareText.Text); _shareText.Text = ""; } }, FlatButton.Kind.Primary, Ui.GLink),
            Btn("파일 링크 만들기…", (_, _) => { var f = TakeOrPick(); if (f.Count > 0) MakeShare(f, null); }, glyph: Ui.GAdd)));
        _shares = Card(page, "지금 공유 중").Add(List());
    }

    TimeSpan Life => _life?.SelectedIndex switch { 0 => TimeSpan.FromMinutes(10), 2 => TimeSpan.FromDays(1), _ => TimeSpan.FromHours(1) };
    void MakeShare(List<string> files, string text)
    {
        _app.Node.CreateShare(files, text, Life);
        if (files != null) _app.Staged.Clear();
        ShowPage("links"); MarkDirty();
    }

    void RefreshLinks()
    {
        _shares.SuspendLayout();
        Clear(_shares);
        foreach (var sh in _app.Node.Shares.OrderByDescending(s => s.Expires))
        {
            string url = _app.Node.MainUrl("/s/" + sh.Token);
            var box = new FlowLayoutPanel { FlowDirection = FlowDirection.LeftToRight, AutoSize = true, WrapContents = false, BackColor = P.Surface, Margin = new Padding(0, 6, 0, 10) };
            box.Controls.Add(new PictureBox { Image = Qr.Make(url, 5), Size = new Size(150, 150), SizeMode = PictureBoxSizeMode.Zoom, BackColor = Color.White, Margin = new Padding(0, 0, 16, 0) });
            var col = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false, BackColor = P.Surface };
            col.Controls.Add(Ui.Text(sh.Title, Pal.CardTitle));
            col.Controls.Add(Ui.Sub($"{(int)Math.Max(0, (sh.Expires - DateTime.Now).TotalMinutes)}분 남음 · 내려받기 {sh.Downloads}회"));
            col.Controls.Add(Ui.Text(url, Pal.Body, P.Accent));
            var s = sh;
            col.Controls.Add(new Row(Btn("주소 복사", (_, _) => { try { Clipboard.SetText(url); } catch { } }, glyph: Ui.GCopy),
                Btn("브라우저로 열기", (_, _) => App.OpenUrl(url), glyph: Ui.GOpen),
                Btn("끝내기", (_, _) => { _app.Node.StopShare(s.Token); MarkDirty(); }, FlatButton.Kind.Danger, Ui.GCancel)));
            box.Controls.Add(col);
            _shares.Controls.Add(box);
        }
        if (_shares.Controls.Count == 0) _shares.Controls.Add(Ui.Sub("공유 중인 것이 없습니다"));
        _shares.ResumeLayout();
    }

    // ───────────── 클립보드 ─────────────
    Row _clipTargets; FlowLayoutPanel _inbox;
    void BuildClip(FlowLayoutPanel page)
    {
        var c = Card(page, "클립보드 동기화");
        var sync = c.Add(new Switch("짝지은 기기와 클립보드 함께 쓰기", "이 PC 에서 복사한 글이 짝지은 기기로 가고, 그쪽에서 복사한 글이 여기로 옵니다 (글만)"));
        sync.Checked = S.ClipSync;
        sync.CheckedChanged += (_, _) => { S.ClipSync = sync.Checked; S.Save(); };
        var s = Card(page, "지금 클립보드 보내기", "한 번만 보내기 (짝짓지 않은 기기도 됩니다)");
        _clipTargets = s.Add(FillRow());
        _inbox = Card(page, "받은 글", "누르면 복사합니다").Add(List());
    }

    void RefreshClip()
    {
        _clipTargets.SuspendLayout();
        Clear(_clipTargets);
        foreach (var peer in _app.Node.Disc.Peers)
        {
            var p = peer;
            _clipTargets.Controls.Add(Btn(p.Name, async (_, _) =>
            {
                string t = ""; try { t = Clipboard.GetText(); } catch { }
                if (t.Length == 0) { _app.Notify("ShareNow", "클립보드에 글이 없습니다"); return; }
                try { await Client.SendText(S, p.BaseUrl, p.Id, t, S.Trusted.Any(x => x.Id == p.Id)); _app.Notify("보냈습니다", p.Name); }
                catch (Exception ex) { _app.Notify("보내지 못했습니다", ex.Message); }
            }, glyph: Ui.GSend));
        }
        _clipTargets.Controls.Add(Btn("QR · 링크로", (_, _) => { string t = ""; try { t = Clipboard.GetText(); } catch { } if (t.Length > 0) MakeShare(null, t); }, glyph: Ui.GQr));
        _clipTargets.ResumeLayout();
        _inbox.SuspendLayout();
        Clear(_inbox);
        foreach (var m in _app.Node.Inbox.Take(30).ToList())
        {
            string one = m.Text.Replace("\r", "").Replace('\n', ' ');
            var l = new Label { AutoSize = true, Cursor = Cursors.Hand, Margin = new Padding(0, 4, 0, 4), ForeColor = P.Text, Text = $"{m.Time:HH:mm}  {m.FromName}{(m.Clip ? " (클립보드)" : "")}:  {(one.Length > 120 ? one[..120] + "…" : one)}" };
            var mm = m; l.Click += (_, _) => { try { Clipboard.SetText(mm.Text); l.ForeColor = P.Good; } catch { } };
            _inbox.Controls.Add(l);
        }
        if (_inbox.Controls.Count == 0) _inbox.Controls.Add(Ui.Sub("받은 글이 없습니다. 다른 기기 · 브라우저에서 이 PC 로 글을 보내면 여기에 쌓입니다."));
        _inbox.ResumeLayout();
    }

    void RefreshAll()
    {
        int peers = _app.Node.Disc.Peers.Count;
        _sideStatus.Text = $"● {S.Name}\n받는 중 · 주변 기기 {peers}대\n{_app.Node.MainUrl().Replace("http://", "")}";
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
