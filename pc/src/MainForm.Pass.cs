// 창에 1.11.0 에서 더한 칸: 묶음 이름 · 메모, 켜지면 보내기, 거두기, 받을 자리 규칙, 폴더 짝
using System.Drawing;

namespace ShareNow.App;

public sealed partial class MainForm
{
    // ───────────── 묶음 이름 · 메모 ─────────────
    TextBox _bTitle, _bNote; CheckBox _bFolder; Row _bundle; FlatButton _bOpen;
    void BuildBundle(Card c)
    {
        _bOpen = Btn(L("묶음 이름 · 메모 붙이기", "Add a name and note"), (_, _) => ShowBundle(true), glyph: Ui.GNote);
        c.Add(new Row(_bOpen));
        _bTitle = Box(230); _bTitle.PlaceholderText = L("묶음 이름 (예: 여름 여행)", "Bundle name (e.g. Summer trip)"); _bTitle.MaxLength = 80;
        _bNote = Box(330); _bNote.PlaceholderText = L("메모 (받는 쪽 창과 기록에 함께 보임)", "Note (shown to the receiver and in the history)"); _bNote.MaxLength = 1000;
        _bFolder = new CheckBox { Text = L("이 이름의 폴더에 담기", "Put into a folder of this name"), AutoSize = true, Checked = true, ForeColor = P.Text, Margin = new Padding(0, 9, 8, 4) };
        _bundle = c.Add(new Row(_bTitle, _bNote, _bFolder, Btn(L("빼기", "Remove"), (_, _) => ShowBundle(false), glyph: Ui.GCancel))); _bundle.Visible = false;
    }
    void ShowBundle(bool on) { _bundle.Visible = on; _bOpen.Parent.Visible = !on; if (on) _bTitle.Focus(); else _bTitle.Text = _bNote.Text = ""; FitPage(_pages[0].page); }
    /// <summary>적어 둔 이름 · 메모를 꺼냄. '폴더에 담기' 면 파일 이름 앞에 폴더를 붙임 (옛 버전도 폴더째 받을 줄 앎)</summary>
    (string title, string note) TakeBundle(List<string> files, List<string> names)
    {
        string t = Net.OneLine(_bTitle.Text, 80), n = Net.Clip(_bNote.Text, 1000);
        if (files.Count == 0) return (null, null);
        if (t != null && _bFolder.Checked) { string d = Net.SafeName(t); for (int i = 0; i < files.Count; i++) names[i] = d + "/" + (names[i] ?? Path.GetFileName(files[i])); }
        ShowBundle(false); return (t, n);
    }
    /// <summary>올려 둔 것과 함께 갈 것: 묶음 이름 · 메모 · 빈 폴더 · 빠진 폴더 (올려 둔 것을 비우기 전에 부를 것)</summary>
    SendInfo TakeInfo(List<string> files, List<string> names)
    {
        string d = Net.OneLine(_bTitle.Text, 80) is { } b && _bFolder.Checked && files.Count > 0 ? Net.SafeName(b) + "/" : "";
        var i = new SendInfo { Dirs = _app.StagedDirs.Select(x => d + x).ToList(), Missing = _app.StagedMissing.ToList() }; (i.Title, i.Note) = TakeBundle(files, names); return i;
    }

    // ───────────── 보안 업데이트 뒤 한 번: 짝지은 기기 살펴보기 ─────────────
    void BuildLook(FlowLayoutPanel page)
    {
        if (S.PairsLooked || S.Trusted.Count == 0) return;
        var c = Card(page, L("짝지은 기기를 확인해 주세요", "Please look through your paired devices"), L("이번 업데이트는 중요한 보안 문제를 고쳤습니다. 아래 기기는 묻지 않고 이 PC 로 보낼 수 있습니다. 모르는 기기가 있으면 짝을 끊으세요.", "This update fixes an important security problem. The devices below can send to this PC without asking. Unpair any you don't recognise."));
        var list = c.Add(List());
        foreach (var t in S.Trusted.OrderByDescending(Settings.PairedFromHere))
        {
            bool here = Settings.PairedFromHere(t); Entry e = null;
            var l = new Label { AutoSize = true, MaximumSize = new Size(480, 0), Margin = new Padding(0, 6, 10, 4), ForeColor = here ? P.Danger : P.Text, UseMnemonic = false,
                Text = t.Name + (here ? "\n" + L("이 PC 안에서 짝지은 것입니다. 직접 하지 않았다면 끊으세요.", "Paired from inside this PC. Unpair it unless you did that yourself.") : string.IsNullOrEmpty(t.Addr) ? "" : "\n" + L("짝지을 때 주소 ", "Address when paired ") + t.Addr) };
            e = new Entry(l, new Control[] { Btn(L("짝 끊기", "Unpair"), (_, _) => { S.Trust(x => x.Where(y => y.Id != t.Id)); _app.SyncSendToDevices(); e.Visible = false; if (S.Trusted.Count == 0) Seen(); MarkDirty(); }, glyph: Ui.GDelete) });
            list.Controls.Add(e);
        }
        c.Add(new Row(Btn(L("확인했습니다", "I've checked them"), (_, _) => Seen(), FlatButton.Kind.Primary, Ui.GCheck)));
        void Seen() { S.PairsLooked = true; S.Save(); c.Visible = false; MarkDirty(); }
    }

    // ───────────── 켜지면 보내기 ─────────────
    Card _waitCard; FlowLayoutPanel _waits; string _waitSig;
    void BuildWait(FlowLayoutPanel page)
    {
        _waitCard = Card(page, L("켜지면 보낼 것", "Waiting to send"), L("상대 기기가 켜지면 알아서 보냅니다. 파일은 복사해 두지 않으니 있던 자리에 그대로 두세요. PassOver 를 껐다 켜도 남습니다.", "Sent on its own when the other device comes on. Files are not copied, so leave them where they are. The list survives a restart."));
        _waits = _waitCard.Add(List()); _waitCard.Visible = false;
    }
    /// <summary>짝지었지만 지금 안 보이는 기기</summary>
    void AddAsleep(List<Peer> peers)
    {
        foreach (var t in S.Trusted.Where(t => peers.All(p => p.Id != t.Id)).Take(8))
        {
            var tile = new TargetTile(Ui.GPc, t.Name, L("켜지면 보내기", "Send when it's on"), dim: true);
            tile.Click += async (_, _) => Later(t, await TakeOrPick());
            tile.Dropped += async f => { await _app.Stage(f); Later(t, await TakeOrPick()); };
            _targets.Controls.Add(tile);
        }
    }
    async void Later(TrustedPeer t, List<string> files)
    {
        string text = _sendText.Text.Trim(); if (files.Count == 0 && text.Length == 0) return;
        if (files.Count > 0 && text.Length == 0 && await LeaveWith(t, files)) return;
        var names = files.Select(f => _app.StagedName.TryGetValue(f, out var n) ? n : null).ToList(); var info = TakeInfo(files, names);
        _app.Wait.Add(t.Id, t.Name, files, names, info.Title, info.Note, text.Length > 0 ? text : null, info.Dirs);
        _app.ClearStaged(); _sendText.Text = ""; _app.WaitTick(true); RefreshAll(); if (_waitCard.Visible) _pages[0].page.ScrollControlIntoView(_waitCard);
    }
    void RefreshWait()
    {
        var items = _app.Wait.Items; string sig = string.Join("|", items.Select(w => w.Id + w.Hold + w.HoldText + w.Started + _app.WaitSending.Contains(w.Id)));
        _waitCard.Visible = items.Count > 0; if (sig == _waitSig) return; _waitSig = sig;
        _waits.SuspendLayout(); Clear(_waits);
        foreach (var w in items)
        {
            bool stop = w.Hold.Length > 0, sending = _app.WaitSending.Contains(w.Id);
            var l = new Label { AutoSize = true, MaximumSize = new Size(480, 0), Margin = new Padding(0, 6, 10, 4), ForeColor = stop ? P.Danger : P.Text, UseMnemonic = false,
                Text = $"{w.Label} → {w.PeerName}" + (w.Files.Count > 0 ? " · " + Net.NiceSize(w.Total) : "") + "\n" + (sending ? L("보내는 중", "Sending") : App.WaitText(w)) };
            var acts = new List<Control> { l };
            if (!sending)
            {
                if (w.Hold is "changed") acts.Add(Btn(L("바뀐 대로 보내기", "Send the new version"), (_, _) => Go(w), FlatButton.Kind.Primary, Ui.GSend));
                if (w.Hold is "gone") acts.Add(Btn(L("남은 것만 보내기", "Send what is left"), (_, _) => Go(w), glyph: Ui.GSend));
                if (w.Hold is "no" or "fail") acts.Add(Btn(L("다시 해 보기", "Try again"), (_, _) => Go(w), glyph: Ui.GSync));
                if (w.Hold is "old") acts.Add(Btn(L("지금 보내기", "Send now"), async (_, _) => { if (_app.Node.Disc.Peers.FirstOrDefault(p => p.Id == w.PeerId) is { } p && w.TakeAsIs()) await _app.SendWaiting(w, p.BaseUrl); else _app.Notify("PassOver", L("그 기기가 지금 보이지 않습니다", "That device isn't visible now")); }, glyph: Ui.GSend));
                acts.Add(Btn(L("빼기", "Remove"), (_, _) => { _app.Wait.Remove(w); if (w.Started) DropFor(w); MarkDirty(); }, glyph: Ui.GDelete));
            }
            _waits.Controls.Add(new Entry(l, acts.Skip(1)));
        }
        _waits.ResumeLayout();
        void Go(WaitItem w) { if (!w.TakeAsIs()) _app.Wait.Remove(w); else { _app.Wait.Save(); _app.WaitTick(true); } MarkDirty(); }
        async void DropFor(WaitItem w) { if (await Client.FindRoute(S, w.PeerId, _app.Node.Disc.Peers.Where(p => p.Id == w.PeerId).Select(p => p.BaseUrl)) is { } way) await Client.Drop(S, way.url, w.PeerId, w.Xid); }
    }

    // ───────────── 보낸 것 거두기 ─────────────
    async void TakeBack(HistItem h)
    {
        string title = L("보낸 것 거두기", "Take back what you sent"); RecallResult r;
        try { r = await _app.Recall(h, false); } catch (Exception ex) { Dlg.Say(this, title, ex.Message); return; }
        if (Dlg.Ask(this, title, $"{h.Title} → {h.Peer}", RecallText(r), r.Taken > 0 ? L($"{r.Taken}개 거두기", $"Take back {r.Taken}") : null) != true) return;
        try { r = await _app.Recall(h, true); Dlg.Say(this, title, r.Taken > 0 ? L($"{h.Peer} 에서 {r.Taken}개를 지웠습니다. 상대에게도 거두었다고 알렸습니다.", $"{r.Taken} removed from {h.Peer}. They were told about it.") : L("그사이 거둘 수 있는 것이 없어졌습니다.", "Meanwhile nothing was left to take back.")); }
        catch (Exception ex) { Dlg.Say(this, title, ex.Message); }
        MarkDirty();
    }
    internal static string RecallText(RecallResult r)
    {
        if (r.Off) return L("상대 기기에서 거두기를 꺼 두었습니다. 거둘 수 없습니다.", "Taking back is switched off on the other device.");
        if (r.Late) return L("보낸 지 하루가 지나 거둘 수 없습니다.", "More than a day has passed, so nothing can be taken back.");
        var l = new List<string> { r.Taken > 0 ? L($"• {r.Taken}개는 아직 열지 않아 거둘 수 있습니다 (상대 기기에서 지웁니다)", $"• {r.Taken} not opened yet: can be taken back (deleted on the other device)") : L("• 거둘 수 있는 파일이 없습니다", "• No file can be taken back") };
        if (r.Opened > 0) l.Add(L($"• {r.Opened}개는 이미 열어 보았습니다", $"• {r.Opened} already opened")); if (r.Changed > 0) l.Add(L($"• {r.Changed}개는 받은 뒤 고쳤습니다", $"• {r.Changed} edited since")); if (r.Gone > 0) l.Add(L($"• {r.Gone}개는 옮기거나 지워 그 자리에 없습니다", $"• {r.Gone} moved or deleted there"));
        l.Add(""); l.Add(L("PassOver 로 열었는지만 알 수 있습니다. 탐색기에서 보았거나 다른 곳에 복사해 둔 것은 알 수도, 거둘 수도 없습니다.", "Only opening through PassOver is known. If it was viewed in a file manager or copied elsewhere, PassOver can neither tell nor undo that."));
        return string.Join("\n", l);
    }

    // ───────────── 받을 자리 규칙 ─────────────
    FlowLayoutPanel _rules; string _ruleSig;
    void BuildRules(FlowLayoutPanel page)
    {
        var c = Card(page, L("받을 자리 규칙", "Where things go"), L("종류나 보낸 기기에 따라 다른 폴더 · 다른 이름으로 저장합니다. 위에서부터 처음 맞는 규칙 하나만 쓰고, 맞는 게 없으면 원래 저장 폴더로 갑니다.", "Save to another folder or name depending on the kind of file or the sender. The first rule that fits is used; everything else goes to the usual folder."));
        _rules = c.Add(List());
        c.Add(new Row(Btn(L("규칙 더하기…", "Add a rule…"), (_, _) => EditRule(null), glyph: Ui.GAdd)));
    }
    void EditRule(SaveRule r)
    {
        using var f = new RuleForm(S, r); if (f.ShowDialog(this) != DialogResult.OK) return;
        if (r == null) S.Rules.Add(f.Rule); else S.Rules[S.Rules.IndexOf(r)] = f.Rule;
        S.Save(); MarkDirty();
    }
    internal static string KindName(string k) => k switch { "image" => L("사진", "Pictures"), "video" => L("영상", "Videos"), "audio" => L("소리", "Audio"), "doc" => L("문서", "Documents"), "zip" => L("압축 파일", "Archives"), "app" => L("설치 파일", "Installers"), _ => L("모든 파일", "Any file") };
    static string RuleText(SaveRule r) => KindName(r.Kind) + (r.From.Length > 0 ? " · " + r.FromName : "") + (r.Has.Length > 0 ? L($" · 이름에 '{r.Has}'", $" · name has '{r.Has}'") : "") + "  →  " + (r.Dir.Length > 0 ? r.Dir : L("원래 저장 폴더", "usual folder")) + (r.Pattern.Length > 0 ? "  ·  " + r.Pattern : "");
    void RefreshRules()
    {
        string sig = string.Join("|", S.Rules.Select(r => RuleText(r) + r.On)); if (sig == _ruleSig) return; _ruleSig = sig;
        _rules.SuspendLayout(); Clear(_rules); int i = 0;
        foreach (var r in S.Rules.ToList())
        {
            int at = i++; var on = new CheckBox { AutoSize = true, Checked = r.On, Margin = new Padding(0, 11, 4, 0), AccessibleName = L("이 규칙 쓰기", "Use this rule") }; on.CheckedChanged += (_, _) => { r.On = on.Checked; S.Save(); MarkDirty(); };
            var acts = new List<Control> { Btn(L("고치기", "Edit"), (_, _) => EditRule(r)) };
            if (at > 0) acts.Insert(0, Btn(L("위로", "Up"), (_, _) => { S.Rules.RemoveAt(at); S.Rules.Insert(at - 1, r); S.Save(); MarkDirty(); }));
            acts.Add(Btn(L("지우기", "Delete"), (_, _) => { S.Rules.Remove(r); S.Save(); MarkDirty(); }, glyph: Ui.GDelete));
            _rules.Controls.Add(new Entry(new Label { AutoSize = true, Text = RuleText(r), ForeColor = r.On ? P.Text : P.SubText, UseMnemonic = false }, acts, on));
        }
        if (i == 0) _rules.Controls.Add(Ui.Sub(L("규칙이 없습니다. 예: 사진은 사진 폴더에 달마다 나눠 담기", "No rules yet. Example: pictures into your photo folder, one folder a month")));
        _rules.ResumeLayout();
    }

    // ───────────── 폴더 짝 ─────────────
    FlowLayoutPanel _pairs; string _pairSig; FlatButton _pairAdd; readonly HashSet<string> _pairBusy = new();
    void BuildPairs(FlowLayoutPanel page)
    {
        var c = Card(page, L("폴더 짝", "Folder pairs"), L("짝지은 PC 와 폴더 하나를 똑같이 맞춥니다. 무엇이 바뀌는지 먼저 보여 주고, 시킨 것만 합니다. 바꿔 끼거나 지운 옛 파일은 그 폴더의 보관함(.passover-bin)에 남습니다.", "Keep one folder the same on two paired PCs. You see what would change first, and only what you confirm is done. Replaced and removed files stay in that folder's bin (.passover-bin)."));
        _pairs = c.Add(List()); _pairAdd = Btn(L("폴더 짝짓기…", "Pair a folder…"), async (_, _) => await NewPair(), glyph: Ui.GAdd); c.Add(new Row(_pairAdd));
    }
    async Task<string> PairUrl(string peerId)
    {
        if (await Client.FindRoute(S, peerId, _app.Node.Disc.Peers.Where(p => p.Id == peerId).Select(p => p.BaseUrl)) is not { } way) throw new IOException(L("상대 기기에 닿지 않습니다. 켜져 있는지 확인하세요.", "The other device can't be reached. Check that it is on."));
        if (!Client.CanDo(way.info, "pair")) throw new InvalidOperationException(L("상대 기기는 폴더 짝을 할 수 없습니다 (PC · 명령줄 1.11.0 이상에서 됩니다).", "The other device can't pair folders (needs a PC or the command line, 1.11.0 or newer)."));
        return way.url;
    }
    async Task NewPair()
    {
        if (S.Trusted.Count == 0) { Dlg.Say(this, L("폴더 짝", "Folder pairs"), L("먼저 위의 '짝짓기' 로 다른 PC 와 짝지으세요.", "Pair with another PC first, under 'Pairing' above.")); return; }
        using var f = new PairForm(S); if (f.ShowDialog(this) != DialogResult.OK) return;
        try { await _app.Node.Pairs.Invite(f.Dir, f.PairName, f.Peer.Id, f.Peer.Name, await PairUrl(f.Peer.Id)); Dlg.Say(this, L("폴더 짝", "Folder pairs"), L($"{f.Peer.Name} 에 청했습니다. 그쪽에서 폴더를 고르면 맞출 수 있습니다.", $"Asked {f.Peer.Name}. Once a folder is chosen there, you can match them.")); }
        catch (Exception ex) { Dlg.Say(this, L("폴더 짝", "Folder pairs"), ex.Message); }
        MarkDirty();
    }
    async void MatchPair(FolderPair p)
    {
        if (!_pairBusy.Add(p.Id)) return; MarkDirty(); string t = L("폴더 짝 · ", "Folder pair · ") + p.Name;
        try
        {
            string url = await PairUrl(p.PeerId); var plan = await Task.Run(() => _app.Node.Pairs.Preview(p, url));
            using var f = new PairPlanForm(_app.Node, p, plan); f.ShowDialog(this);
        }
        catch (Exception ex) { Dlg.Say(this, t, ex.Message); }
        finally { _pairBusy.Remove(p.Id); MarkDirty(); }
    }
    void RefreshPairs()
    {
        var list = _app.Node.Pairs.List; string sig = string.Join("|", list.Select(p => p.Id + p.State + p.Dir + p.Last.Ticks + p.LastNote + _pairBusy.Contains(p.Id))) + "·"; if (sig == _pairSig) return; _pairSig = sig;
        _pairs.SuspendLayout(); Clear(_pairs);
        foreach (var p in list)
        {
            bool busy = _pairBusy.Contains(p.Id); var acts = new List<Control>(); string s = p.State switch
            {
                "asked" => L($"{p.PeerName} 가 이 폴더를 함께 맞추자고 합니다. 이 PC 에서 쓸 폴더를 고르면 시작합니다.", $"{p.PeerName} wants to keep this folder the same. Choose a folder on this PC to start."),
                "wait" => L($"{p.PeerName} 에서 폴더를 고르기를 기다리는 중", $"Waiting for {p.PeerName} to choose a folder") + "\n" + p.Dir,
                _ => $"{p.PeerName} · {p.Dir}\n" + (p.Last == default ? L("아직 맞춘 적 없음", "Never matched") : L("마지막으로 맞춤 ", "Last matched ") + p.Last.ToLocalTime().ToString("M/d HH:mm")) + (p.LastNote != null ? " · " + p.LastNote : "")
            };
            acts.Add(new Label { AutoSize = true, MaximumSize = new Size(460, 0), Margin = new Padding(0, 6, 12, 4), ForeColor = P.Text, Text = p.Name + "\n" + s, UseMnemonic = false });
            if (p.State == "asked") acts.Add(Btn(L("폴더 고르고 시작…", "Choose a folder…"), (_, _) =>
            {
                using var d = new FolderBrowserDialog { Description = L($"'{p.Name}' 과 맞출 이 PC 의 폴더", $"This PC's folder for '{p.Name}'"), UseDescriptionForTitle = true }; if (d.ShowDialog(this) != DialogResult.OK) return;
                try { _app.Node.Pairs.Accept(p.Id, d.SelectedPath); MatchPair(_app.Node.Pairs.List.First(x => x.Id == p.Id)); } catch (Exception ex) { Dlg.Say(this, L("폴더 짝", "Folder pairs"), ex.Message); } MarkDirty();
            }, FlatButton.Kind.Primary, Ui.GFolder));
            else { var m = Btn(busy ? L("살펴보는 중…", "Looking…") : L("맞춰 보기", "Compare"), (_, _) => MatchPair(p), FlatButton.Kind.Primary, Ui.GSync); m.Enabled = !busy; acts.Add(m); acts.Add(Btn(L("열기", "Open"), (_, _) => App.OpenFolder(p.Dir), glyph: Ui.GOpen)); }
            acts.Add(Btn(p.State == "asked" ? L("거절", "Decline") : L("짝 끊기", "Unpair"), (_, _) => { if (p.State == "asked" || Dlg.Ask(this, L("폴더 짝 끊기", "Unpair folder"), p.Name, L("더 이상 맞추지 않습니다. 두 기기의 파일은 그대로 둡니다.", "The folders are no longer matched. Files stay on both devices."), L("짝 끊기", "Unpair")) == true) _app.Node.Pairs.Remove(p.Id); MarkDirty(); }, glyph: Ui.GDelete));
            _pairs.Controls.Add(new Entry((Label)acts[0], acts.Skip(1)));
        }
        if (list.Count == 0) _pairs.Controls.Add(Ui.Sub(L("아직 맞추는 폴더가 없습니다", "No folder pairs yet")));
        _pairs.ResumeLayout();
    }
}
