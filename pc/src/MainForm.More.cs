// 창 나머지 페이지: 클라우드 메모 · 인터넷 · 테마 · 정보
using System.Drawing;

namespace ShareNow.App;

public sealed partial class MainForm
{
    // ───────────── 클라우드 메모 ─────────────
    TextBox _token, _memo; ListBox _memos; Label _memoMsg; List<Gist.Memo> _memoList = new(); string _memoName;

    void BuildMemo(FlowLayoutPanel page)
    {
        var k = Card(page, "GitHub 연결", "github.com 에서 'gist' 권한만 있는 토큰을 만들어 넣으세요. 토큰은 이 PC 에 Windows 암호화(DPAPI)로 보관합니다.");
        _token = Box(340, true); _token.Text = S.GistToken;
        k.Add(new Row(_token, Btn("저장", async (_, _) => { S.GistToken = _token.Text.Trim(); S.Save(); await LoadMemos(); }, FlatButton.Kind.Primary, Ui.GCheck),
            Btn("토큰 만들기 페이지", (_, _) => App.OpenUrl("https://github.com/settings/tokens/new?scopes=gist&description=ShareNow"), glyph: Ui.GKey)));
        var c = Card(page, "메모", "토큰 없이도 '웹 메모 링크'는 됩니다: 글을 링크 안에 담아 서버에 올리지 않습니다.");
        _memos = c.Add(Ui.Input(new ListBox { Height = 140, BorderStyle = BorderStyle.FixedSingle, IntegralHeight = false, Tag = "fill" }));
        _memos.SelectedIndexChanged += (_, _) =>
        {
            if (_memos.SelectedIndex < 0 || _memos.SelectedIndex >= _memoList.Count) return;
            _memoName = _memoList[_memos.SelectedIndex].Name;
            _memo.Text = _memoList[_memos.SelectedIndex].Text.Replace("\r\n", "\n").Replace("\n", "\r\n");
        };
        _memo = c.Add(Ui.Input(new TextBox { Multiline = true, Height = 180, BorderStyle = BorderStyle.FixedSingle, ScrollBars = ScrollBars.Vertical, AcceptsReturn = true, Tag = "fill", PlaceholderText = "메모" }));
        c.Add(new Row(
            Btn("새 메모", (_, _) => { _memoName = null; _memo.Text = ""; _memos.ClearSelected(); _memo.Focus(); }, glyph: Ui.GAdd),
            Btn("Gist 에 저장", async (_, _) => await SaveMemo(), FlatButton.Kind.Primary, Ui.GCloud),
            Btn("클립보드에서", (_, _) => { try { _memo.Text = Clipboard.GetText(); } catch { } }, glyph: Ui.GPaste),
            Btn("복사", (_, _) => { if (_memo.Text.Length > 0) Clipboard.SetText(_memo.Text); }, glyph: Ui.GCopy),
            Btn("지우기", async (_, _) => await DeleteMemo(), FlatButton.Kind.Danger, Ui.GDelete)));
        c.Add(new Row(Btn("웹 메모 링크로 공유", (_, _) => WebMemo(), glyph: Ui.GLink), Btn("새로 고침", async (_, _) => await LoadMemos(), glyph: Ui.GSync),
            Btn("Gist 열기", async (_, _) => { try { App.OpenUrl(await new Gist(S.GistToken).Url()); } catch (Exception ex) { _memoMsg.Text = ex.Message; } }, glyph: Ui.GGlobe)));
        _memoMsg = c.Add(Ui.Sub(""));
        Shown += async (_, _) => { if (S.GistToken.Length > 0) await LoadMemos(); else _memoMsg.Text = "GitHub 토큰을 넣으면 메모를 불러옵니다."; };
    }

    async Task LoadMemos()
    {
        if (S.GistToken.Length == 0) { _memoMsg.Text = "GitHub 토큰을 넣으면 메모를 불러옵니다."; return; }
        _memoMsg.Text = "불러오는 중…";
        try
        {
            _memoList = await new Gist(S.GistToken).List();
            _memos.Items.Clear();
            foreach (var m in _memoList) { string one = m.Text.Replace("\r", "").Replace('\n', ' ').Trim(); _memos.Items.Add(one.Length == 0 ? m.Name : one.Length > 80 ? one[..80] + "…" : one); }
            _memoMsg.Text = $"{_memoList.Count}개 · 내 GitHub 비밀 Gist 'ShareNow memos'";
        }
        catch (Exception ex) { _memoMsg.Text = "실패: " + ex.Message; }
    }
    async Task SaveMemo()
    {
        if (S.GistToken.Length == 0) { _memoMsg.Text = "먼저 GitHub 토큰을 넣으세요"; return; }
        try { _memoName = await new Gist(S.GistToken).Save(_memoName, _memo.Text.Replace("\r\n", "\n")); string n = _memoName; await LoadMemos(); _memoMsg.Text = "저장했습니다 ✓ " + n; }
        catch (Exception ex) { _memoMsg.Text = "실패: " + ex.Message; }
    }
    async Task DeleteMemo()
    {
        if (_memoName == null) return;
        if (MessageBox.Show(this, "이 메모를 지울까요? (Gist 에서도 지워집니다)", "ShareNow", MessageBoxButtons.OKCancel) != DialogResult.OK) return;
        try { await new Gist(S.GistToken).Delete(_memoName); _memoName = null; _memo.Text = ""; await LoadMemos(); }
        catch (Exception ex) { _memoMsg.Text = "실패: " + ex.Message; }
    }

    /// <summary>웹 메모 링크: 글을 압축해 링크의 # 뒤에 담음 (서버에 올리지 않음, 링크를 가진 사람만 읽음)</summary>
    void WebMemo()
    {
        string t = _memo.Text.Replace("\r\n", "\n");
        if (t.Length == 0) return;
        using var ms = new MemoryStream();
        using (var z = new System.IO.Compression.DeflateStream(ms, System.IO.Compression.CompressionLevel.SmallestSize, true)) z.Write(System.Text.Encoding.UTF8.GetBytes(t));
        string url = WebUrl + "#memo=" + Convert.ToBase64String(ms.ToArray()).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        if (url.Length > 30000) { _memoMsg.Text = "메모가 너무 깁니다 (링크로는 약 2만 자까지). Gist 에 저장하세요."; return; }
        try { Clipboard.SetText(url); } catch { }
        _memoMsg.Text = "웹 메모 링크를 복사했습니다. 이 링크를 연 사람만 볼 수 있습니다.";
        App.OpenUrl(url);
    }

    // ───────────── 인터넷 · 다른 기기 ─────────────
    void BuildWeb(FlowLayoutPanel page)
    {
        var w = Card(page, "ShareNow 웹 (설치 없이 · 인터넷 너머)", "브라우저 두 개가 직접 연결해(WebRTC) 주고받습니다. 파일은 어떤 서버에도 올라가지 않고, 연결 신호는 링크 안의 열쇠로 암호화됩니다.");
        w.Add(new Row(Btn("ShareNow 웹 열기", (_, _) => App.OpenUrl(WebUrl), FlatButton.Kind.Primary, Ui.GGlobe), Btn("주소 복사", (_, _) => Clipboard.SetText(WebUrl), glyph: Ui.GCopy)));
        var a = Card(page, "폰 · 태블릿", "Android 앱은 같은 Wi-Fi 의 ShareNow 와 바로 주고받고, 공유 메뉴 · QR 스캔 · Wi-Fi Direct 를 지원합니다. iPhone 은 앱 없이 QR · 링크 · 웹으로 됩니다.");
        a.Add(new Row(Btn("다운로드 페이지", (_, _) => App.OpenUrl("https://kgy9948.github.io/ShareNow/#download"), glyph: Ui.GDownload)));
        var l = Card(page, "Linux · macOS · 명령줄", "sharenow 명령 하나로 보내기 · 받기 · QR 링크 · 메모. Linux 에서는 'sharenow service install' 로 Taildrop 처럼 늘 받아 둡니다.");
        l.Add(Ui.Text("sharenow send 사진.jpg --to 내PC\nsharenow daemon\nsharenow link 문서.pdf", new Font("Consolas", 10f), P.Text, new Padding(0, 4, 0, 8)));
        l.Add(new Row(Btn("명령줄 받기", (_, _) => App.OpenUrl("https://github.com/kgy9948/ShareNow/releases/latest"), glyph: Ui.GDownload)));
    }

    // ───────────── 테마 · 정보 ─────────────
    void BuildTheme(FlowLayoutPanel page)
    {
        var c = Card(page, "창 테마", "누르면 바로 바뀝니다.");
        var auto = c.Add(new Switch("Windows 밝은/어두운 모드 따라가기 (자동)", "지금 Windows: " + (Pal.SystemDark() ? "어두움" : "밝음")));
        var light = new ThemeTile("심플 라이트", "깔끔한 평면 · 라이트", Pal.Light);
        var dark = new ThemeTile("심플 다크", "깔끔한 평면 · 다크", Pal.DarkPal);
        c.Add(new Row(light, dark));
        auto.Checked = S.Theme is not ("dark" or "light");
        light.Selected = !P.Dark; dark.Selected = P.Dark;
        void Set(string t) { S.Theme = t; S.Save(); var np = Pal.For(t); if (np != Pal.Cur) { Pal.Cur = np; BeginInvoke(_app.ReopenMain); } }
        auto.CheckedChanged += (_, _) => Set(auto.Checked ? "auto" : P.Dark ? "dark" : "light");
        light.Click += (_, _) => Set("light");
        dark.Click += (_, _) => Set("dark");
    }

    Label _upd;
    void BuildAbout(FlowLayoutPanel page)
    {
        var v = Card(page, "업데이트");
        v.Add(Ui.Text("지금 버전 " + Program.Version, Pal.Bold));
        _upd = v.Add(Ui.Sub("GitHub 의 최신 릴리스와 비교합니다."));
        v.Add(new Row(Btn("업데이트 확인", async (_, _) => await CheckUpdate(), glyph: Ui.GSync)));
        var a = Card(page, "ShareNow", "어디서나 · 어떤 기기에서나 보내고 받기. MIT 라이선스 · AI(Claude Code)로 만들었습니다.");
        a.Add(new Row(Btn("웹사이트", (_, _) => App.OpenUrl("https://kgy9948.github.io/ShareNow/"), glyph: Ui.GGlobe),
            Btn("GitHub", (_, _) => App.OpenUrl("https://github.com/kgy9948/ShareNow"), glyph: Ui.GLink),
            Btn("설정 폴더", (_, _) => App.OpenFolder(Settings.Dir), glyph: Ui.GFolder)));
        a.Add(new Row(
            Btn("버그 리포트", (_, _) => NamuLabs.SupportCore.ShowBugReport(this, new NamuLabs.SupportInfo
            {
                App = "ShareNow", Version = Program.Version, ReportDir = Path.Combine(Settings.Dir, "reports"),
                English = !System.Globalization.CultureInfo.CurrentUICulture.Name.StartsWith("ko"), Dark = P.Dark, Accent = P.Accent
            })),
            Btn("이메일", (_, _) => NamuLabs.SupportCore.OpenEmail()), Btn("X", (_, _) => NamuLabs.SupportCore.OpenX()), Btn("후원", (_, _) => NamuLabs.SupportCore.OpenDonate())));
    }

    async Task CheckUpdate()
    {
        _upd.Text = "확인하는 중…";
        try
        {
            using var h = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
            h.DefaultRequestHeaders.UserAgent.ParseAdd("ShareNow/" + Program.Version);
            var j = System.Text.Json.Nodes.JsonNode.Parse(await h.GetStringAsync("https://api.github.com/repos/kgy9948/ShareNow/releases/latest"));
            string tag = ((string)j["tag_name"] ?? "").TrimStart('v');
            if (Version.TryParse(tag, out var nv) && nv > Version.Parse(Program.Version))
            {
                _upd.Text = $"새 버전 {tag} 이 있습니다. 다운로드 페이지를 엽니다.";
                App.OpenUrl((string)j["html_url"]);
            }
            else _upd.Text = "최신 버전입니다 ✓";
        }
        catch (Exception ex) { _upd.Text = "확인하지 못했습니다: " + ex.Message; }
    }
}
