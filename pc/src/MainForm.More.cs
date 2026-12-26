// 창 나머지 페이지: 클라우드 메모 · 인터넷 · 테마 · 정보
using System.Drawing;

namespace ShareNow.App;

public sealed partial class MainForm
{
    // ───────────── 클라우드 메모 ─────────────
    TextBox _token, _memo; ListBox _memos; Label _memoMsg; List<Gist.Memo> _memoList = new(); string _memoName, _memoWas = "";
    string DraftFile => Path.Combine(Settings.Dir, "memo-draft.json");
    static string Lf(string t) => t.Replace("\r\n", "\n");
    bool MemoDirty => _memo != null && Lf(_memo.Text) != Lf(_memoWas) && _memo.Text.Trim().Length > 0;
    /// <summary>저장하지 않은 메모: 창을 닫거나 PC 가 꺼져도 다음에 그대로 보이게</summary>
    void KeepMemo() { if (_memo == null) return; if (MemoDirty) JsonFile.Write(DraftFile, new System.Text.Json.Nodes.JsonObject { ["name"] = _memoName, ["was"] = _memoWas, ["text"] = _memo.Text }); else foreach (var f in new[] { DraftFile, DraftFile + ".bak" }) try { File.Delete(f); } catch { } }
    bool LeaveMemo() => !MemoDirty || Dlg.Ask(this, L("클라우드 메모", "Cloud memos"), L("쓰던 메모를 저장하지 않았습니다", "This memo is not saved"), L("계속하면 쓰던 글이 사라집니다.", "What you wrote is lost if you go on."), L("버리고 계속", "Discard it")) == true;

    void BuildMemo(FlowLayoutPanel page)
    {
        var k = Card(page, L("GitHub 연결", "Connect GitHub"), L("github.com 에서 'gist' 권한만 있는 토큰을 만들어 넣으세요. 토큰은 이 PC 에 Windows 암호화(DPAPI)로 보관합니다.", "Create a token with only the 'gist' scope on github.com and paste it here. It is kept on this PC with Windows encryption (DPAPI)."));
        _token = Box(340, true); _token.Text = S.GistToken;
        k.Add(new Row(_token, Btn(L("저장", "Save"), async (_, _) => { S.GistToken = _token.Text.Trim(); S.Save(); await LoadMemos(); }, FlatButton.Kind.Primary, Ui.GCheck),
            Btn(L("토큰 만들기 페이지", "Token page"), (_, _) => App.OpenUrl("https://github.com/settings/tokens/new?scopes=gist&description=PassOver"), glyph: Ui.GKey)));
        var c = Card(page, L("메모", "Memo"), L("토큰 없이도 '웹 메모 링크'는 됩니다: 글을 링크 안에 담아 서버에 올리지 않습니다.", "'Web memo link' works without a token: the text goes inside the link and is never uploaded."));
        c.Add(Ui.Sub(L("저장된 메모 (누르면 열림)", "Saved memos (click to open)")));
        _memos = c.Add(Ui.Input(new ListBox { Height = 140, BorderStyle = BorderStyle.FixedSingle, IntegralHeight = false, Tag = "fill" }));
        _memos.SelectedIndexChanged += (_, _) =>
        {
            if (_memos.SelectedIndex < 0 || _memos.SelectedIndex >= _memoList.Count) return;
            var pick = _memoList[_memos.SelectedIndex]; if (pick.Name == _memoName) return;
            if (!LeaveMemo()) { _memos.SelectedIndex = _memoList.FindIndex(x => x.Name == _memoName); return; }
            _memoName = pick.Name; _memo.Text = _memoWas = Lf(pick.Text).Replace("\n", "\r\n");
        };
        c.Add(Ui.Sub(L("쓰기", "Write")));
        _memo = c.Add(Ui.Input(new TextBox { Multiline = true, Height = 180, BorderStyle = BorderStyle.FixedSingle, ScrollBars = ScrollBars.Vertical, AcceptsReturn = true, Tag = "fill", PlaceholderText = L("메모", "Memo") }));
        c.Add(new Row(
            Btn(L("새 메모", "New memo"), (_, _) => { if (!LeaveMemo()) return; _memoName = null; _memo.Text = _memoWas = ""; _memos.ClearSelected(); _memo.Focus(); }, glyph: Ui.GAdd),
            Btn(L("Gist 에 저장", "Save to Gist"), async (_, _) => await SaveMemo(), FlatButton.Kind.Primary, Ui.GCloud),
            Btn(L("클립보드에서", "From clipboard"), (_, _) => { try { string t = Clipboard.GetText(); if (t.Length > 0) _memo.SelectedText = Lf(t).Replace("\n", "\r\n"); } catch { } }, glyph: Ui.GPaste),
            Btn(L("복사", "Copy"), (_, _) => { try { if (_memo.Text.Length > 0) Clipboard.SetText(_memo.Text); } catch { } }, glyph: Ui.GCopy),
            Btn(L("지우기", "Delete"), async (_, _) => await DeleteMemo(), FlatButton.Kind.Danger, Ui.GDelete)));
        c.Add(new Row(Btn(L("웹 메모 링크로 공유", "Share as web memo link"), (_, _) => WebMemo(), glyph: Ui.GLink), Btn(L("새로 고침", "Refresh"), async (_, _) => await LoadMemos(), glyph: Ui.GSync),
            Btn(L("Gist 열기", "Open Gist"), async (_, _) => { try { App.OpenUrl(await new Gist(S.GistToken).Url()); } catch (Exception ex) { _memoMsg.Text = ex.Message; } }, glyph: Ui.GGlobe)));
        _memoMsg = c.Add(Ui.Sub(""));
        if (JsonFile.Read(DraftFile) is System.Text.Json.Nodes.JsonObject d) { _memoName = (string)d["name"]; _memoWas = (string)d["was"] ?? ""; _memo.Text = (string)d["text"] ?? ""; _memoMsg.Text = L("지난번에 저장하지 않은 메모입니다", "This memo was not saved last time"); }
        BeginInvoke(async () => { if (_memoMsg.Text.Length > 0 && S.GistToken.Length == 0) return; if (S.GistToken.Length > 0) await LoadMemos(); else _memoMsg.Text = L("GitHub 토큰을 넣으면 메모를 불러옵니다.", "Enter a GitHub token to load your memos."); });
    }

    async Task LoadMemos()
    {
        if (S.GistToken.Length == 0) { _memoMsg.Text = L("GitHub 토큰을 넣으면 메모를 불러옵니다.", "Enter a GitHub token to load your memos."); return; }
        _memoMsg.Text = L("불러오는 중…", "Loading…");
        try
        {
            _memoList = await new Gist(S.GistToken).List();
            _memos.Items.Clear();
            foreach (var m in _memoList) { string one = m.Text.Replace("\r", "").Replace('\n', ' ').Trim(); _memos.Items.Add(one.Length == 0 ? m.Name : one.Length > 80 ? one[..80] + "…" : one); }
            _memoMsg.Text = L($"{_memoList.Count}개 · 내 GitHub 비밀 Gist 'PassOver memos'", $"{_memoList.Count} memos · private Gist 'PassOver memos' on your GitHub");
        }
        catch (Exception ex) { _memoMsg.Text = L("실패: ", "Failed: ") + ex.Message; }
    }
    async Task SaveMemo()
    {
        if (S.GistToken.Length == 0) { _memoMsg.Text = L("먼저 GitHub 토큰을 넣으세요", "Enter a GitHub token first"); return; }
        string wrote = _memo.Text;
        try { _memoName = await new Gist(S.GistToken).Save(_memoName, Lf(wrote)); _memoWas = wrote; KeepMemo(); string n = _memoName; await LoadMemos(); _memoMsg.Text = L("저장했습니다 ✓ ", "Saved ✓ ") + n; }
        catch (Exception ex) { _memoMsg.Text = L("실패: ", "Failed: ") + ex.Message; }
    }
    async Task DeleteMemo()
    {
        if (_memoName == null) return;
        if (MessageBox.Show(this, L("이 메모를 지울까요? (Gist 에서도 지워집니다)", "Delete this memo? (It is removed from the Gist too)"), "PassOver", MessageBoxButtons.OKCancel) != DialogResult.OK) return;
        try { await new Gist(S.GistToken).Delete(_memoName); _memoName = null; _memo.Text = _memoWas = ""; KeepMemo(); await LoadMemos(); }
        catch (Exception ex) { _memoMsg.Text = L("실패: ", "Failed: ") + ex.Message; }
    }

    /// <summary>웹 메모 링크: 글을 압축해 링크의 # 뒤에 담음 (서버에 올리지 않음, 링크를 가진 사람만 읽음)</summary>
    void WebMemo()
    {
        string t = _memo.Text.Replace("\r\n", "\n");
        if (t.Length == 0) return;
        using var ms = new MemoryStream();
        using (var z = new System.IO.Compression.DeflateStream(ms, System.IO.Compression.CompressionLevel.SmallestSize, true)) z.Write(System.Text.Encoding.UTF8.GetBytes(t));
        string url = WebUrl + "#memo=" + Convert.ToBase64String(ms.ToArray()).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        if (url.Length > 30000) { _memoMsg.Text = L("메모가 너무 깁니다 (링크로는 약 2만 자까지). Gist 에 저장하세요.", "This memo is too long for a link (about 20,000 characters). Save it to the Gist instead."); return; }
        try { Clipboard.SetText(url); } catch { }
        _memoMsg.Text = L("웹 메모 링크를 복사했습니다. 이 링크를 연 사람만 볼 수 있습니다.", "Web memo link copied. Only people who open the link can read it.");
        App.OpenUrl(url);
    }

    // ───────────── 인터넷 · 다른 기기 ─────────────
    void BuildWeb(FlowLayoutPanel page)
    {
        var w = Card(page, L("PassOver 웹 (설치 없이 · 인터넷 너머)", "PassOver Web (no install · across the internet)"), L("브라우저 두 개가 직접 연결해(WebRTC) 주고받습니다. 파일은 어떤 서버에도 올라가지 않고, 연결 신호는 링크 안의 열쇠로 암호화됩니다.", "Two browsers connect directly (WebRTC). Files never go to any server, and the connection signal is encrypted with the key inside the link."));
        w.Add(new Row(Btn(L("PassOver 웹 열기", "Open PassOver Web"), (_, _) => App.OpenUrl(WebUrl), FlatButton.Kind.Primary, Ui.GGlobe), Btn(L("주소 복사", "Copy address"), (_, _) => Clipboard.SetText(WebUrl), glyph: Ui.GCopy)));
        var a = Card(page, L("폰 · 태블릿", "Phones · tablets"), L("Android 앱은 같은 Wi-Fi 의 PassOver 와 바로 주고받고, 공유 메뉴 · QR 스캔 · Wi-Fi Direct 를 지원합니다. iPhone 은 앱 없이 QR · 링크 · 웹으로 됩니다.", "The Android app sends and receives with PassOver on the same Wi-Fi and supports the share menu, QR scanning and Wi-Fi Direct. iPhones work without an app through QR, links and the web."));
        a.Add(new Row(Btn(L("다운로드 페이지", "Download page"), (_, _) => App.OpenUrl("https://kgy9948.github.io/PassOver/#download"), glyph: Ui.GDownload)));
        var l = Card(page, L("Linux · macOS · 명령줄", "Linux · macOS · command line"), L("passover 명령 하나로 보내기 · 받기 · QR 링크 · 메모. Linux 에서는 'passover service install' 로 Taildrop 처럼 늘 받아 둡니다.", "One passover command to send, receive, make QR links and memos. On Linux, 'passover service install' keeps it receiving, like Taildrop."));
        l.Add(Ui.Text(L("passover send 사진.jpg --to 내PC\npassover daemon\npassover link 문서.pdf", "passover send photo.jpg --to my-pc\npassover daemon\npassover link doc.pdf"), new Font("Consolas", 10f), P.Text, new Padding(0, 4, 0, 8)));
        l.Add(new Row(Btn(L("명령줄 받기", "Get the command line"), (_, _) => App.OpenUrl("https://github.com/kgy9948/PassOver/releases/latest"), glyph: Ui.GDownload)));
    }

    // ───────────── 테마 · 정보 ─────────────
    void BuildTheme(FlowLayoutPanel page)
    {
        var c = Card(page, L("창 테마", "Window theme"), L("누르면 바로 바뀝니다.", "Changes right away."));
        var auto = c.Add(new Switch(L("Windows 밝은/어두운 모드 따라가기 (자동)", "Follow Windows light/dark mode (auto)"), L("지금 Windows: ", "Windows now: ") + (Pal.SystemDark() ? L("어두움", "dark") : L("밝음", "light"))));
        var light = new ThemeTile(L("심플 라이트", "Simple light"), L("깔끔한 평면 · 라이트", "Clean and flat · light"), Pal.Light);
        var dark = new ThemeTile(L("심플 다크", "Simple dark"), L("깔끔한 평면 · 다크", "Clean and flat · dark"), Pal.DarkPal);
        c.Add(new Row(light, dark));
        auto.Checked = S.Theme is not ("dark" or "light");
        light.Selected = !P.Dark; dark.Selected = P.Dark;
        void Set(string t) { S.Theme = t; S.Save(); var np = Pal.For(t); if (np != Pal.Cur) { Pal.Cur = np; BeginInvoke(_app.ReopenMain); } }
        auto.CheckedChanged += (_, _) => Set(auto.Checked ? "auto" : P.Dark ? "dark" : "light");
        light.Click += (_, _) => Set("light");
        dark.Click += (_, _) => Set("dark");

        var bc = Card(page, L("시작 화면", "Startup"), null);
        var boot = bc.Add(new Switch(L("부팅 애니메이션", "Startup animation"), L("앱을 켤 때 부팅 애니메이션 보기", "Plays when the app opens")));
        boot.Checked = NowBoot.Wanted;
        boot.CheckedChanged += (_, _) => NowBoot.Wanted = boot.Checked;

        var lc = Card(page, L("언어 · Language", "Language"), L("창 · 알림 영역 메뉴 · 알림의 언어", "Language of the window, tray menu and notifications"));
        var lang = Ui.Input(new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 220 });
        lang.Items.AddRange(new object[] { L("자동 (Windows 언어)", "Auto (Windows language)"), "한국어", "English" });
        lang.SelectedIndex = S.Lang switch { "ko" => 1, "en" => 2, _ => 0 };
        lang.SelectedIndexChanged += (_, _) =>
        {
            S.Lang = lang.SelectedIndex switch { 1 => "ko", 2 => "en", _ => "auto" }; S.Save();
            bool was = I18n.En; I18n.Set(S.Lang);
            if (was != I18n.En) { _app.BuildTrayMenu(); BeginInvoke(_app.ReopenMain); }
        };
        lc.Add(lang);
    }

    // ───────────── 실험실 (Labs) ─────────────
    void BuildLabs(FlowLayoutPanel page)
    {
        var w = Card(page, L("⚠ 주의", "⚠ Caution"));
        w.Add(Ui.Text(L("실험 기능은 불안정하거나 예고 없이 바뀌거나 빠질 수 있습니다. 문제가 생기면 끄세요.", "Lab features may be unstable and may change or disappear without notice. If something goes wrong, turn them off."), Pal.Bold, P.Warn));
        var c = Card(page, L("실험 기능", "Experimental features"), L("켜고 끄면 다음 보내기 · 받기부터 바로 적용됩니다.", "Changes apply from the next send or receive."));
        LabSwitch(c, "lab.zipMany", L("🧪 여러 파일을 zip 하나로 보내기", "🧪 Send many files as one zip"),
            L("10개 이상 보낼 때 이 PC 에서 zip 으로 묶어 한 번에 보냅니다 (작은 파일이 많을 때 빠름). 받는 쪽이 직접 풀어야 합니다.", "With 10 or more files, they are zipped on this PC and sent at once (faster for many small files). The other side has to unzip."));
        LabSwitch(c, "lab.speedLimit", L("🧪 보내기 속도 제한 (초당 5 MB)", "🧪 Limit send speed (5 MB/s)"),
            L("큰 파일을 보내는 동안에도 같은 Wi-Fi 의 다른 기기 인터넷이 느려지지 않게 합니다.", "Keeps the Wi-Fi usable for other devices while big files are sent."));
        LabSwitch(c, "lab.autoOpenLinks", L("🧪 짝지은 기기가 보낸 링크 바로 열기", "🧪 Open links from paired devices right away"),
            L("짝지은 기기가 링크(주소 하나)만 보내면 묻지 않고 브라우저로 엽니다.", "When a paired device sends just a link, it opens in the browser without asking."),
            L("짝지은 기기가 보낸 링크를 묻지 않고 바로 엽니다. 그 기기를 다른 사람이 쓰면 원하지 않는 페이지가 열릴 수 있습니다. 켤까요?", "Links from paired devices will open without asking. If someone else uses that device, unwanted pages may open. Turn this on?"));
        LabSwitch(c, "lab.delta", L("🧪 달라진 곳만 보내기", "🧪 Send only what changed"),
            L("전에 받은 같은 이름의 파일이 저장 폴더에 있으면 달라진 곳만 옵니다. 두 PC 에서 모두 켜야 하고, 압축된 파일은 별로 줄지 않습니다.", "If the save folder already has an earlier file of that name, only the changes travel. Both PCs need it on; compressed files gain little."));
        LabSwitch(c, "lab.pairAuto", L("🧪 폴더 짝 알아서 맞추기", "🧪 Match folder pairs by itself"),
            L("상대가 켜져 있으면 10분마다 새 파일과 한쪽만 바뀐 파일을 맞춥니다. 지우기와 둘 다 바뀐 파일은 하지 않고 알려만 줍니다.", "While the other device is on, new files and one-sided changes are matched every 10 minutes. Deletes and clashes are only reported."), changed: _app.StartPairLab);
        LabSwitch(c, "lab.autoRetry", L("🧪 끊기면 다시 보내기 (3번까지)", "🧪 Retry when the connection drops (up to 3 times)"),
            L("짝짓지 않았거나 1.11.0 보다 옛 기기에 보낼 때 못 간 파일부터 다시 보냅니다. 짝지은 새 기기와는 이 스위치 없이도 이어 보냅니다.", "For unpaired devices and versions before 1.11.0: resends what didn't arrive. Paired newer devices continue without this switch."));

        var sys = Card(page, L("🧪 시스템 튜닝 (Windows 설정을 건드림)", "🧪 System tuning (touches Windows settings)"),
            L("주고받는 동안에만 켜지고, 끝나고 15초 뒤 · 끌 때 · 앱을 끌 때 · 제거할 때 원래 값으로 돌아갑니다. 켤 때 무엇을 바꾸는지 보여 줍니다.", "Active only while sending or receiving; restored 15 s after, when turned off, when PassOver quits and on uninstall. You'll see exactly what changes before turning one on."));
        LabSwitch(sys, "lab.keepAwake", L("🧪 주고받는 동안 PC 잠들지 않게", "🧪 Keep the PC awake while transferring"),
            L("큰 파일을 받는 중에 PC 가 절전 모드로 들어가 끊기는 것을 막습니다.", "Stops the PC from going to sleep in the middle of a big transfer."),
            warn: () => LabWarnForm.Ask(this, L("주고받는 동안 PC 잠들지 않게", "Keep the PC awake while transferring"),
                L("• 주고받는 동안 Windows 에 'PassOver 가 시스템을 쓰는 중' 전원 요청을 겁니다 (SetThreadExecutionState · ES_SYSTEM_REQUIRED).\n• 레지스트리 · 전원 계획은 바꾸지 않습니다. 'powercfg /requests' 에 PassOver 가 보입니다.",
                  "• While transferring, PassOver tells Windows the system is in use (SetThreadExecutionState · ES_SYSTEM_REQUIRED).\n• No registry or power plan values change. PassOver shows up in 'powercfg /requests'."),
                L("• 전송이 멈춘 채 오래 남아 있으면 그동안 PC 가 자동으로 잠들지 않아 배터리가 더 닳습니다.\n• 노트북 덮개를 닫거나 직접 절전하는 것은 막지 않습니다.",
                  "• If a transfer hangs, the PC won't fall asleep on its own meanwhile, using more battery.\n• Closing the lid or choosing Sleep yourself still works."),
                L("이 스위치를 끄거나 PassOver 를 끄면 바로 풀립니다 (Windows 가 자동으로 풉니다).", "Turn this switch off or quit PassOver; Windows releases it right away.")));
        LabSwitch(sys, "lab.wifiPerf", L("🧪 주고받는 동안 Wi-Fi 절전 끄기", "🧪 Turn off Wi-Fi power saving while transferring"),
            L("노트북에서 Wi-Fi 어댑터 절전 때문에 속도가 들쭉날쭉하거나 끊기는 것을 줄입니다.", "On laptops, reduces the stutter and drops caused by Wi-Fi adapter power saving."),
            warn: () =>
            {
                var w = SysLabs.ReadWifiPower();
                if (w == null) { MessageBox.Show(this, L("이 PC 의 전원 계획에는 '무선 어댑터 설정' 이 없어 켤 수 없습니다.", "This PC's power plan has no 'Wireless Adapter Settings', so this can't be turned on."), L("실험실", "Labs")); return false; }
                return LabWarnForm.Ask(this, L("주고받는 동안 Wi-Fi 절전 끄기", "Turn off Wi-Fi power saving while transferring"),
                    L($"• 지금 전원 계획 ({w.Value.scheme}) 의 '무선 어댑터 설정 › 절전 모드'\n   (powercfg 19cbb8fa-5279-450e-9fac-8a3d5fedd0c1 / 12bbebe6-58d6-4636-95bb-3217ef867c1a)\n• 전원 연결 {w.Value.ac} → 0, 배터리 {w.Value.dc} → 0 (0 = 최대 성능)\n• 주고받는 동안만 바꾸고, 끝나고 15초 뒤 원래 값으로. 원래 값은 설정 폴더의 labs-backup.json 에 저장합니다.",
                      $"• 'Wireless Adapter Settings › Power Saving Mode' of the current power plan ({w.Value.scheme})\n   (powercfg 19cbb8fa-5279-450e-9fac-8a3d5fedd0c1 / 12bbebe6-58d6-4636-95bb-3217ef867c1a)\n• Plugged in {w.Value.ac} → 0, on battery {w.Value.dc} → 0 (0 = maximum performance)\n• Only while transferring, restored 15 s after. The original values are saved in labs-backup.json in the settings folder."),
                    L("• 전송 중에는 노트북 배터리가 조금 더 빨리 닳습니다.\n• 회사 · 학교 PC 는 정책으로 막혀 있을 수 있습니다 (그러면 알림을 띄우고 아무것도 바꾸지 않습니다).\n• 전송 중에 PC 가 갑자기 꺼지면, 다음에 PassOver 를 켤 때 되돌립니다.",
                      "• Laptop battery drains a bit faster during transfers.\n• Work or school PCs may block this by policy (you'll get a notice and nothing changes).\n• If the PC shuts down mid-transfer, PassOver restores it the next time it starts."),
                    L($"• 이 스위치 끄기 · '모두 되돌리기' 버튼 · PassOver 끄기 · 앱 제거 때 자동으로 되돌립니다.\n• 직접: 제어판 › 전원 옵션 › 고급 설정 › 무선 어댑터 설정, 또는\n   powercfg /setacvalueindex SCHEME_CURRENT 19cbb8fa-5279-450e-9fac-8a3d5fedd0c1 12bbebe6-58d6-4636-95bb-3217ef867c1a {w.Value.ac}\n   powercfg /setdcvalueindex SCHEME_CURRENT 19cbb8fa-5279-450e-9fac-8a3d5fedd0c1 12bbebe6-58d6-4636-95bb-3217ef867c1a {w.Value.dc}",
                      $"• Turn this switch off, press 'Undo everything', quit PassOver or uninstall it — all restore automatically.\n• By hand: Control Panel › Power Options › Advanced settings › Wireless Adapter Settings, or\n   powercfg /setacvalueindex SCHEME_CURRENT 19cbb8fa-5279-450e-9fac-8a3d5fedd0c1 12bbebe6-58d6-4636-95bb-3217ef867c1a {w.Value.ac}\n   powercfg /setdcvalueindex SCHEME_CURRENT 19cbb8fa-5279-450e-9fac-8a3d5fedd0c1 12bbebe6-58d6-4636-95bb-3217ef867c1a {w.Value.dc}"));
            });

        var undo = Card(page, L("모두 되돌리기", "Undo everything"), L("실험 기능을 모두 끄고, 실험실이 바꾼 Windows 설정을 원래 값으로 돌려놓습니다.", "Turns every lab feature off and puts any Windows setting the Labs changed back to its original value."));
        undo.Add(new Row(Btn(L("실험실 › 모두 되돌리기", "Labs › Undo everything"), (_, _) =>
        {
            if (MessageBox.Show(this, L("실험 기능을 모두 끄고 바꾼 시스템 설정을 되돌릴까요?", "Turn every lab feature off and restore the system settings?"), L("실험실", "Labs"), MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
            S.Labs.Clear(); S.Save();
            var fails = SysLabs.RestoreAll();
            MessageBox.Show(this, fails.Count == 0 ? L("모두 되돌렸습니다 ✓", "Everything is back to normal ✓") : L("일부를 되돌리지 못했습니다:\n", "Some settings could not be restored:\n") + string.Join("\n", fails), L("실험실", "Labs"));
            BeginInvoke(_app.ReopenMain);
        }, FlatButton.Kind.Danger, Ui.GSync)));
    }

    /// <summary>실험실 스위치. confirm: 켤 때 한 번 더 묻기, warn: 시스템을 건드리는 것 — 경고 창에서 '이해했고 켭니다' 를 눌러야 켜짐</summary>
    void LabSwitch(Card c, string key, string title, string desc, string confirm = null, Func<bool> warn = null, Action changed = null)
    {
        var sw = c.Add(new Switch(title, desc)); sw.Checked = S.Lab(key);
        bool busy = false;
        sw.CheckedChanged += (_, _) =>
        {
            if (busy) return;
            if (sw.Checked && ((confirm != null && MessageBox.Show(this, confirm, L("실험실", "Labs"), MessageBoxButtons.OKCancel, MessageBoxIcon.Warning) != DialogResult.OK) || (warn != null && !warn())))
            { busy = true; sw.Checked = false; busy = false; return; }
            S.SetLab(key, sw.Checked); changed?.Invoke();
        };
    }

    void BuildAbout(FlowLayoutPanel page)
    {
        var v = Card(page, L("업데이트", "Updates"));
        v.Add(Ui.Text(L("지금 버전 ", "Version ") + Program.Version, Pal.Bold));
        v.Add(Ui.Sub(L("새 버전을 PassOver 안에서 바로 받아 설치합니다.", "Download and install new versions right inside PassOver.")));
        v.Add(new Row(Btn(L("업데이트 확인", "Check for updates"), (_, _) => CheckUpdate(), glyph: Ui.GSync),
            Btn(L("처음 설정 다시 하기", "Run setup again"), (_, _) => SetupForm.Run(_app, this), glyph: Ui.GSync)));
        var again = v.Add(new Switch(L("업데이트한 뒤 다시 켜기", "Reopen after updating"), L("끄면 설치만 하고 PassOver 는 꺼진 채로 둡니다", "When off, PassOver is installed and stays closed")));
        again.Checked = S.Relaunch; again.CheckedChanged += (_, _) => { S.Relaunch = again.Checked; S.Save(); };
        var a = Card(page, "PassOver", L("어디서나 · 어떤 기기에서나 보내고 받기. MIT 라이선스 · AI(Claude Code)로 만들었습니다.", "Send and receive anywhere, on any device. MIT license · made with AI (Claude Code)."));
        a.Add(new Row(Btn(L("웹사이트", "Website"), (_, _) => App.OpenUrl("https://kgy9948.github.io/PassOver/"), glyph: Ui.GGlobe),
            Btn("GitHub", (_, _) => App.OpenUrl("https://github.com/kgy9948/PassOver"), glyph: Ui.GLink),
            Btn(L("설정 폴더", "Settings folder"), (_, _) => App.OpenFolder(Settings.Dir), glyph: Ui.GFolder)));
        a.Add(new Row(
            Btn(L("버그 리포트", "Bug report"), (_, _) => NamuLabs.SupportCore.ShowBugReport(this, new NamuLabs.SupportInfo
            {
                App = "PassOver", Version = Program.Version, ReportDir = Path.Combine(Settings.Dir, "reports"),
                English = !System.Globalization.CultureInfo.CurrentUICulture.Name.StartsWith("ko"), Dark = P.Dark, Accent = P.Accent
            })),
            Btn(L("이메일", "Email"), (_, _) => NamuLabs.SupportCore.OpenEmail()), Btn("X", (_, _) => NamuLabs.SupportCore.OpenX()), Btn(L("후원", "Donate"), (_, _) => NamuLabs.SupportCore.OpenDonate())));
    }

    /// <summary>업데이트 창: 확인 → 달라진 점 → 받기 → 설치 → 다시 열기 (앱 안에서)</summary>
    void CheckUpdate() => NamuLabs.UpdateCore.Show(this, new NamuLabs.UpdateInfo
    {
        App = "PassOver", Version = Program.Version, Portable = File.Exists(Path.Combine(AppContext.BaseDirectory, "portable.txt")), English = I18n.En, Dark = P.Dark, Accent = P.Accent, Font = Pal.Body,
        Note = L("설치하는 동안 이 PC 는 파일을 받을 수 없고, 만들어 둔 QR · 링크는 끝납니다. 받은 파일과 기억한 기기는 그대로입니다.", "While it installs, this PC cannot receive files, and QR codes and links you made stop working. Received files and remembered devices are kept."),
        Block = () => _app.Busy ? L("파일을 주고받는 중입니다. 전송이 끝난 뒤 업데이트하세요.", "A transfer is running. Update after it finishes.") : null,
        Quit = _app.Shutdown, Relaunch = S.Relaunch
    });
}
