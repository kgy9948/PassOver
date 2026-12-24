// 처음 실행 설정: 이름 · 테마 · 언어 → 받기 → 보내기 · 연결 → 끝. 언제든 건너뛰고, 정보 › '처음 설정 다시 하기' 로 다시 엶
using System.Drawing;

namespace ShareNow.App;

sealed class SetupForm : Form
{
    /// <summary>처음 설정을 보여 주고 고른 값을 적용 (건너뛰어도 다시 묻지 않음)</summary>
    public static void Run(App app, IWin32Window owner = null)
    {
        using var f = new SetupForm(app);
        f.ShowDialog(owner);
        app.S.SetupDone = true; app.S.Save();
    }

    readonly App _app; Settings S => _app.S;
    readonly Panel _body = new() { Dock = DockStyle.Fill, Padding = new Padding(26, 22, 26, 8) };
    readonly FlatButton _back, _next, _skip;
    readonly Label _step;
    int _i;
    readonly List<Func<Control>> _pages;
    // 고르는 값 (끝에서 한 번에 적용)
    string _name, _theme, _lang, _dir; bool _auto, _startup, _sendto, _clip, _upnp, _per, _askDir;

    SetupForm(App app)
    {
        _app = app;
        _name = S.Name; _theme = S.Theme; _lang = S.Lang; _dir = S.SaveDir; _auto = S.AutoAccept;
        _startup = App.StartWithWindows || !S.SetupDone; _sendto = App.InSendTo || !S.SetupDone; _clip = S.ClipSync; _upnp = S.Upnp; _per = S.SenderFolders; _askDir = S.AskSaveDir;
        var p = Pal.Cur;
        Text = L("PassOver · 처음 설정", "PassOver · Setup"); FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen; ClientSize = new Size(620, 520); BackColor = p.Surface; ForeColor = p.Text; Font = Pal.Body; ShowInTaskbar = true;
        try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
        _pages = new() { PageStart, PageReceive, PageSend, PageDone };

        var bar = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 64, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(20, 12, 20, 12), BackColor = p.Surface };
        _next = new FlatButton(L("다음", "Next"), FlatButton.Kind.Primary, Ui.GSend);
        _back = new FlatButton(L("이전", "Back"), FlatButton.Kind.Normal);
        _skip = new FlatButton(L("건너뛰기", "Skip"), FlatButton.Kind.Normal, Ui.GCancel);
        _step = new Label { AutoSize = true, ForeColor = p.SubText, Margin = new Padding(0, 10, 16, 0) };
        bar.Controls.AddRange(new Control[] { _next, _back, _step, _skip });
        _next.Click += (_, _) => { if (_i == _pages.Count - 1) { Apply(); Close(); } else Show(_i + 1); };
        _back.Click += (_, _) => Show(_i - 1);
        _skip.Click += (_, _) => Close();
        Controls.Add(_body); Controls.Add(bar);
        Show(0);
    }

    /// <summary>화면 찍기 (shot &lt;png&gt; setup0~3)</summary>
    public static int Shot(App app, string png, int page)
    {
        using var f = new SetupForm(app) { StartPosition = FormStartPosition.Manual, Location = new Point(-4000, -4000), ShowInTaskbar = false };
        f.Show(); f.Show(Math.Clamp(page, 0, 3));
        for (int i = 0; i < 10; i++) { Application.DoEvents(); Thread.Sleep(80); }
        using var bmp = new Bitmap(f.Width, f.Height); f.DrawToBitmap(bmp, new Rectangle(0, 0, f.Width, f.Height)); bmp.Save(png, System.Drawing.Imaging.ImageFormat.Png);
        app.Shutdown(); return 0;
    }

    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Pal.DarkTitle(Handle, Pal.Cur.Dark); }

    void Show(int i)
    {
        _i = i; _body.Controls.Clear();
        _body.Controls.Add(_pages[i]());
        _back.Visible = i > 0; _skip.Visible = i < _pages.Count - 1;
        _next.Text = i == _pages.Count - 1 ? L("시작하기", "Get started") : L("다음", "Next");
        _step.Text = $"{i + 1} / {_pages.Count}";
        _next.Invalidate();
    }

    FlowLayoutPanel Col() => new() { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true, BackColor = Pal.Cur.Surface };
    static Label Head(string t) => Ui.Text(t, Pal.CardTitle);
    static Label Info(string t) => new() { AutoSize = true, MaximumSize = new Size(540, 0), ForeColor = Pal.Cur.SubText, Margin = new Padding(0, 2, 0, 8), Text = t };
    static Label Field(string t) => new() { AutoSize = true, Text = t, Margin = new Padding(0, 10, 0, 2), Font = Pal.Bold, ForeColor = Pal.Cur.Text };
    static ComboBox Combo(int sel, params string[] items) { var c = Ui.Input(new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 340 }); c.Items.AddRange(items); c.SelectedIndex = sel; return c; }

    Control PageStart()
    {
        var c = Col();
        c.Controls.Add(Head(L("PassOver 에 오신 걸 환영합니다", "Welcome to PassOver")));
        c.Controls.Add(Info(L("어떤 기기로든 보내고 받습니다. 받는 쪽에 앱이 없어도, Wi-Fi 가 없어도 됩니다. 몇 가지만 정하면 바로 쓸 수 있습니다 (나중에 언제든 바꿀 수 있음).", "Send to and receive from any device, even without the app or Wi-Fi on the other side. Pick a few things and you're ready (you can change them anytime).")));
        c.Controls.Add(Field(L("이 PC 이름 (다른 기기에 보이는 이름)", "This PC's name (what other devices see)")));
        var name = Ui.Input(new TextBox { Width = 340, Text = _name }); name.TextChanged += (_, _) => _name = name.Text.Trim(); c.Controls.Add(name);
        c.Controls.Add(Field(L("테마", "Theme")));
        var th = Combo(_theme switch { "light" => 1, "dark" => 2, _ => 0 }, L("자동 (Windows 따라가기)", "Auto (follow Windows)"), L("심플 라이트", "Simple light"), L("심플 다크", "Simple dark"));
        th.SelectedIndexChanged += (_, _) => _theme = th.SelectedIndex switch { 1 => "light", 2 => "dark", _ => "auto" }; c.Controls.Add(th);
        c.Controls.Add(Field(L("언어 · Language", "Language")));
        var lg = Combo(_lang switch { "ko" => 1, "en" => 2, _ => 0 }, L("자동 (Windows 언어)", "Auto (Windows language)"), "한국어", "English");
        lg.SelectedIndexChanged += (_, _) => _lang = lg.SelectedIndex switch { 1 => "ko", 2 => "en", _ => "auto" }; c.Controls.Add(lg);
        return c;
    }

    Control PageReceive()
    {
        var c = Col();
        c.Controls.Add(Head(L("받기", "Receiving")));
        c.Controls.Add(Field(L("받은 파일 저장 폴더", "Save received files to")));
        var dir = Ui.Sub(_dir);
        var pick = new FlatButton(L("바꾸기…", "Change…"), FlatButton.Kind.Normal, Ui.GFolder);
        pick.Click += (_, _) => { using var d = new FolderBrowserDialog { SelectedPath = _dir }; if (d.ShowDialog(this) == DialogResult.OK) { _dir = d.SelectedPath; dir.Text = _dir; } };
        c.Controls.Add(new Row(dir, pick));
        var per = new Switch(L("보낸 기기별 폴더에 나눠 받기", "A folder per sending device"), L("저장 폴더 안에 '보낸 기기 이름' 폴더를 만들어 담습니다", "Files go into a folder named after the sender")) { Checked = _per };
        per.CheckedChanged += (_, _) => _per = per.Checked; c.Controls.Add(per);
        var ask = new Switch(L("받을 때마다 저장 위치 묻기", "Ask where to save every time"), L("받기 창에서 이번에 저장할 폴더를 고릅니다", "Pick the folder for each transfer in the incoming window")) { Checked = _askDir };
        ask.CheckedChanged += (_, _) => _askDir = ask.Checked; c.Controls.Add(ask);
        c.Controls.Add(Field(L("받는 방식", "Who can send without asking")));
        var mode = Combo(_auto ? 1 : 0, L("짝지은 기기는 바로, 나머지는 묻기 (권장)", "Paired devices go straight in, others are asked (recommended)"), L("모든 기기에서 묻지 않고 받기 (주의)", "Accept from everyone without asking (careful)"));
        mode.SelectedIndexChanged += (_, _) => _auto = mode.SelectedIndex == 1; c.Controls.Add(mode);
        c.Controls.Add(Info(L("짝짓기: 받기 · 기기 › 짝짓기에서 상대 기기의 PIN 을 넣으면, 서로 묻지 않고 주고받고 클립보드를 함께 쓸 수 있습니다.", "Pairing: enter the other device's PIN under Receive · Devices › Pairing; then you send without asking and can share the clipboard.")));
        var st = new Switch(L("Windows 시작할 때 트레이로 켜기", "Start in the tray when Windows starts"), L("켜 두어야 다른 기기가 언제든 보낼 수 있습니다", "Keep it running so other devices can send anytime")) { Checked = _startup };
        st.CheckedChanged += (_, _) => _startup = st.Checked; c.Controls.Add(st);
        var so = new Switch(L("탐색기 오른쪽 클릭 › 보내기 › PassOver", "Explorer right-click › Send to › PassOver"), L("짝지은 기기마다 'PassOver · 이름' 도 생겨 바로 보냅니다", "Each paired device also gets a 'PassOver · name' entry that sends straight away")) { Checked = _sendto };
        so.CheckedChanged += (_, _) => _sendto = so.Checked; c.Controls.Add(so);
        return c;
    }

    Control PageSend()
    {
        var c = Col();
        c.Controls.Add(Head(L("보내기 · 연결", "Sending · connections")));
        c.Controls.Add(Info(L("• 끌어다 놓고 기기를 누르면 보냅니다. '여러 기기로…' 로 한 번에 여러 대에.\n• 창을 닫아도 트레이에서 끝까지 보내고, 주고받은 기록이 남습니다.\n• 짝지은 기기는 같은 Wi-Fi → Tailscale · VPN → 인터넷 순으로 알아서 길을 찾습니다.\n• 앱이 없는 기기: QR · 링크, 인터넷 (웹 P2P), 블루투스.",
            "• Drop files and click a device. 'Several devices…' sends to many at once.\n• Closing the window keeps sending from the tray, and history is kept.\n• Paired devices find the way: same Wi-Fi → Tailscale · VPN → internet.\n• Devices without the app: QR · link, internet (web P2P), Bluetooth.")));
        string why = Hotspot.WhyNot();
        c.Controls.Add(Info(why == null ? L("• Wi-Fi 없이 (핫스팟): 이 PC 에서 쓸 수 있습니다. 받는 쪽은 QR 두 개만 찍으면 됩니다.", "• No Wi-Fi (hotspot): available on this PC. The other side just scans two QR codes.")
                                        : L("• Wi-Fi 없이 (핫스팟): 이 PC 에서는 쓸 수 없습니다 — ", "• No Wi-Fi (hotspot): not available on this PC — ") + why));
        var clip = new Switch(L("짝지은 기기와 클립보드 함께 쓰기", "Share the clipboard with paired devices"), L("복사한 글이 짝지은 기기로 가고, 그쪽에서 복사한 글이 여기로 옵니다 (글만)", "Text you copy goes to paired devices and theirs comes here (text only)")) { Checked = _clip };
        clip.CheckedChanged += (_, _) => _clip = clip.Checked; c.Controls.Add(clip);
        var up = new Switch(L("인터넷에서도 받기 (UPnP 로 포트 열기)", "Receive from the internet (open the port with UPnP)"), L("기본 꺼짐 · 공유기에 포트를 열어 밖에서도 이 PC 로 보낼 수 있게", "Off by default · opens a router port so devices away can send here")) { Checked = _upnp };
        up.CheckedChanged += (_, _) =>
        {
            if (up.Checked && !_upnp && !LabWarnForm.Ask(this, L("UPnP 로 포트 자동 열기", "Open the port with UPnP"),
                    L($"• 공유기에 'PassOver' 포트 넘기기를 만듭니다 (바깥 TCP {S.Port} → 이 PC).\n• 이 PC 의 바깥 주소를 짝지은 기기에 알려 줍니다.", $"• Adds a 'PassOver' port forward on the router (outside TCP {S.Port} → this PC).\n• Tells paired devices this PC's outside address."),
                    L("• 인터넷의 누구나 이 PC 의 받기 창구에 닿습니다 (모르는 기기는 여전히 묻고 받음).\n• 인터넷 구간은 암호화되지 않습니다. 민감한 파일은 Tailscale 을 쓰세요.\n• 통신사 공유 주소(CGNAT)면 열어도 닿지 않습니다.", "• Anyone on the internet can reach this PC's receiver (unknown devices are still asked).\n• The internet leg is not encrypted. Use Tailscale for sensitive files.\n• Behind a carrier-shared address (CGNAT) it won't be reachable."),
                    L("받기 · 기기에서 끄면 바로 닫힙니다. 끝내거나 제거할 때도 닫습니다.", "Turn it off under Receive · Devices to close it right away; quitting or uninstalling closes it too.")))
            { up.Checked = false; return; }
            _upnp = up.Checked;
        };
        c.Controls.Add(up);
        return c;
    }

    Control PageDone()
    {
        var c = Col();
        c.Controls.Add(Head(L("다 됐습니다", "All set")));
        c.Controls.Add(Info(L("폰 · 태블릿에도 PassOver 를 깔면 같은 Wi-Fi 에서 바로 보이고, 공유 메뉴에 이 PC 가 뜹니다. 앱이 없으면 '받기 · 기기' 의 QR 을 찍어 브라우저로 보내면 됩니다.",
            "Install PassOver on your phone or tablet and it shows up right away on the same Wi-Fi, with this PC in its Share menu. Without the app, scan the QR under 'Receive · Devices' to send from a browser.")));
        c.Controls.Add(Info(L("이 설정은 언제든 정보 › '처음 설정 다시 하기' 에서 다시 열 수 있습니다.", "You can reopen this anytime from About › 'Run setup again'.")));
        c.Controls.Add(Ui.Sub(L($"이름 {_name} · 저장 {_dir}", $"Name {_name} · saving to {_dir}")));
        return c;
    }

    void Apply()
    {
        if (_name.Length > 0) S.Name = _name;
        S.SaveDir = _dir; S.AutoAccept = _auto; S.ClipSync = _clip; S.AskSaveDir = _askDir; S.SenderFolders = _per;
        bool themeChanged = S.Theme != _theme, langChanged = S.Lang != _lang;
        S.Theme = _theme; S.Lang = _lang; S.SetupDone = true; S.Save();
        try { App.StartWithWindows = _startup; } catch { }
        App.InSendTo = _sendto; _app.SyncSendToDevices();
        if (_upnp != S.Upnp) _app.Node.SetUpnp(_upnp);
        _app.Node.Disc.Refresh();
        if (langChanged) { I18n.Set(S.Lang); _app.BuildTrayMenu(); }
        if (themeChanged || langChanged) { Pal.Cur = Pal.For(S.Theme); _app.ReopenMain(); }
    }
}
