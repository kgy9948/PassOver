// 작은 창들: 묻기 · 받을 자리 규칙 · 폴더 짝 고르기 · 맞출 것 미리 보기
using System.Drawing;

namespace ShareNow.App;

/// <summary>앱과 같은 색의 작은 창. 내용은 Body 에 위에서 아래로, 버튼은 맨 아래</summary>
class Dlg : Form
{
    protected readonly FlowLayoutPanel Body;
    protected static Pal P => Pal.Cur;
    protected int S(int v) => LogicalToDeviceUnits(v);
    public Dlg(string title)
    {
        Text = title; FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = MinimizeBox = false; ShowInTaskbar = false; StartPosition = FormStartPosition.CenterParent; KeyPreview = true;
        BackColor = P.Surface; ForeColor = P.Text; Font = Pal.Body; AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink;
        try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
        Body = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, BackColor = P.Surface, Padding = new Padding(20, 16, 20, 14) }; Controls.Add(Body);
        KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); } };
    }
    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Pal.DarkTitle(Handle, P.Dark); }
    protected Label Line(string t, Font f = null, Color? c = null, int top = 0, int w = 470) { var l = Ui.Text(t, f, c, new Padding(0, top, 0, 2)); l.MaximumSize = new Size(S(w), 0); l.UseMnemonic = false; Body.Controls.Add(l); return l; }
    protected (FlatButton yes, FlatButton no) Buttons(string yes, string no, string glyph = null)
    {
        var n = new FlatButton(no); n.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); }; FlatButton y = null; var row = new Row { Margin = new Padding(0, 14, 0, 0) };
        if (yes != null) { y = new FlatButton(yes, FlatButton.Kind.Primary, glyph ?? Ui.GCheck); row.Controls.Add(y); }
        row.Controls.Add(n); Body.Controls.Add(row); return (y, n);
    }

    public static bool? Ask(IWin32Window owner, string title, string head, string text, string yes)
    {
        using var f = new Dlg(title); if (head != null) f.Line(head, Pal.CardTitle); f.Line(text, top: 6);
        var (y, n) = f.Buttons(yes, yes == null ? L("닫기", "Close") : L("그만두기", "Cancel")); if (y != null) y.Click += (_, _) => { f.DialogResult = DialogResult.OK; f.Close(); };
        f.Shown += (_, _) => n.Focus(); return f.ShowDialog(owner) == DialogResult.OK;
    }
    public static void Say(IWin32Window owner, string title, string text) => Ask(owner, title, null, text, null);

    /// <summary>(개발용) 창을 그려 저장</summary>
    public void ShotTo(string png)
    {
        StartPosition = FormStartPosition.Manual; Location = new Point(-4000, -4000); Show(); for (int i = 0; i < 8; i++) { Application.DoEvents(); Thread.Sleep(40); }
        using var bmp = new Bitmap(Width, Height); DrawToBitmap(bmp, new Rectangle(0, 0, Width, Height)); bmp.Save(png, System.Drawing.Imaging.ImageFormat.Png);
    }
    public static Dlg Of(string title, string head, string text, string yes) { var f = new Dlg(title); f.Line(head, Pal.CardTitle); f.Line(text, top: 6); f.Buttons(yes, L("그만두기", "Cancel")); return f; }
}

sealed class RuleForm : Dlg
{
    public SaveRule Rule { get; private set; }
    public RuleForm(Settings s, SaveRule r) : base(L("받을 자리 규칙", "Save rule"))
    {
        r ??= new SaveRule { Kind = "image" }; Line(L("이런 파일이 오면", "When this arrives"), Pal.Bold);
        var kind = Ui.Input(new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat, Width = S(150), Margin = new Padding(0, 6, 8, 4) }); kind.Items.AddRange(SaveRule.Kinds.Select(MainForm.KindName).ToArray<object>()); kind.SelectedIndex = Math.Max(0, Array.IndexOf(SaveRule.Kinds, r.Kind));
        var from = Ui.Input(new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat, Width = S(200), Margin = new Padding(0, 6, 8, 4) }); var ids = new List<(string id, string name)> { ("", L("모든 기기에서", "from any device")) }; ids.AddRange(s.Trusted.Select(t => (t.Id, t.Name)));
        if (r.From.Length > 0 && ids.All(x => x.id != r.From)) ids.Add((r.From, r.FromName)); from.Items.AddRange(ids.Select(x => x.name).ToArray<object>()); from.SelectedIndex = ids.FindIndex(x => x.id == r.From);
        Body.Controls.Add(new Row(kind, from));
        var has = Input(L("이름에 이 말이 들어 있을 때만 (선택)", "Only if the name contains (optional)"), r.Has, 358);
        Line(L("여기에 저장", "Save it here"), Pal.Bold, top: 10);
        var dir = Ui.Input(new TextBox { Width = S(330), Text = r.Dir, BorderStyle = BorderStyle.FixedSingle, PlaceholderText = L("비우면 원래 저장 폴더", "Empty: the usual folder"), Margin = new Padding(0, 8, 8, 4) }); var pick = new FlatButton(L("고르기…", "Choose…"), glyph: Ui.GFolder);
        pick.Click += (_, _) => { using var d = new FolderBrowserDialog { SelectedPath = dir.Text }; if (d.ShowDialog(this) == DialogResult.OK) dir.Text = d.SelectedPath; }; Body.Controls.Add(new Row(dir, pick));
        Line(L("이름 틀 (선택)", "Name pattern (optional)"), Pal.Bold, top: 10); var pat = Ui.Input(new TextBox { Width = S(450), Text = r.Pattern, BorderStyle = BorderStyle.FixedSingle, PlaceholderText = L("비우면 원래 이름", "Empty: the original name") }); Body.Controls.Add(pat);
        var chips = new Row(); foreach (var k in I18n.En ? new[] { "{name}", "{date}", "{time}", "{from}", "{year}/", "{month}/" } : new[] { "{이름}", "{날짜}", "{시간}", "{기기}", "{년}/", "{월}/" }) { var b = new FlatButton(k) { Margin = new Padding(0, 4, 4, 2), Padding = new Padding(6, 0, 6, 0) }; b.Width = b.GetPreferredSize(Size.Empty).Width; b.Click += (_, _) => { pat.SelectedText = k; pat.Focus(); }; chips.Controls.Add(b); }
        Body.Controls.Add(chips); Line(L("'/' 앞은 하위 폴더가 됩니다. 확장자는 늘 그대로 둡니다. 폴더째 온 것은 흩어지지 않게 '모든 파일' 규칙에만 맞고 이름도 바꾸지 않습니다.", "Text before '/' becomes a subfolder. The extension always stays. Whole folders stay together: only 'Any file' rules apply to them, and names are kept."), Pal.Small, P.SubText, w: 450);
        var show = Line("", Pal.Body, P.Accent, 8, 450); var (ok, _) = Buttons(L("저장", "Save"), L("그만두기", "Cancel"));
        SaveRule Now() => new() { Kind = SaveRule.Kinds[kind.SelectedIndex], From = ids[Math.Max(0, from.SelectedIndex)].id, FromName = from.SelectedIndex > 0 ? ids[from.SelectedIndex].name : "", Has = has.Text.Trim(), Dir = dir.Text.Trim(), Pattern = pat.Text.Trim(), On = r.On };
        void Preview()
        {
            var n = Now(); string name = n.Kind switch { "video" => "VID_1203.mp4", "audio" => L("녹음 3.m4a", "Recording 3.m4a"), "doc" => L("견적서.pdf", "Quote.pdf"), "zip" => "backup.zip", "app" => "tool-setup.exe", _ => "IMG_2041.jpg" }; var (sub, nm) = SaveRule.Fill(n.Pattern, name, n.FromName.Length > 0 ? n.FromName : "Galaxy S24", DateTime.Now);
            bool good = n.Dir.Length == 0 || Path.IsPathFullyQualified(n.Dir); ok.Enabled = good && (n.Dir.Length > 0 || n.Pattern.Length > 0); show.ForeColor = good ? P.Accent : P.Danger;
            show.Text = good ? L("예: ", "Example: ") + name + "  →  " + Path.Combine(n.Dir.Length > 0 ? n.Dir : s.SaveDir, sub, nm) : L("폴더를 드라이브부터 적어 주세요 (예: D:\\사진)", "Give the full folder path, like D:\\Photos");
        }
        foreach (Control c in new Control[] { kind, from, has, dir, pat }) c.TextChanged += (_, _) => Preview(); kind.SelectedIndexChanged += (_, _) => Preview(); from.SelectedIndexChanged += (_, _) => Preview(); Preview();
        ok.Click += (_, _) => { Rule = Now(); DialogResult = DialogResult.OK; Close(); };
    }
    TextBox Input(string hint, string v, int w) { var t = Ui.Input(new TextBox { Width = S(w), Text = v, BorderStyle = BorderStyle.FixedSingle, PlaceholderText = hint, Margin = new Padding(0, 4, 0, 4) }); Body.Controls.Add(t); return t; }
}

sealed class PairForm : Dlg
{
    public string Dir, PairName; public TrustedPeer Peer;
    public PairForm(Settings s) : base(L("폴더 짝짓기", "Pair a folder"))
    {
        Line(L("이 PC 의 폴더", "Folder on this PC"), Pal.Bold); var dir = Ui.Input(new TextBox { Width = S(330), BorderStyle = BorderStyle.FixedSingle, Margin = new Padding(0, 8, 8, 4) }); var pick = new FlatButton(L("고르기…", "Choose…"), glyph: Ui.GFolder); Body.Controls.Add(new Row(dir, pick));
        Line(L("함께 맞출 기기", "Device to pair with"), Pal.Bold, top: 8); var who = Ui.Input(new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat, Width = S(260), Margin = new Padding(0, 6, 0, 4) }); who.Items.AddRange(s.Trusted.Select(t => t.Name).ToArray<object>()); if (who.Items.Count > 0) who.SelectedIndex = 0; Body.Controls.Add(who);
        Line(L("짝 이름", "Name of the pair"), Pal.Bold, top: 8); var name = Ui.Input(new TextBox { Width = S(260), MaxLength = 60, BorderStyle = BorderStyle.FixedSingle }); Body.Controls.Add(name);
        Line(L("상대 기기에서 폴더를 고르면 시작합니다. 그때도 바로 옮기지 않고 먼저 보여 드립니다. 폰과는 아직 폴더를 짝지을 수 없습니다.", "It starts when a folder is chosen on the other device; even then you see everything first. Phones can't pair folders yet."), Pal.Small, P.SubText, 8);
        var (ok, _) = Buttons(L("청하기", "Ask"), L("그만두기", "Cancel"), Ui.GSend); ok.Enabled = false; dir.TextChanged += (_, _) => ok.Enabled = Directory.Exists(dir.Text.Trim()) && who.SelectedIndex >= 0;
        pick.Click += (_, _) => { using var d = new FolderBrowserDialog { SelectedPath = dir.Text }; if (d.ShowDialog(this) != DialogResult.OK) return; dir.Text = d.SelectedPath; if (name.Text.Length == 0) name.Text = Path.GetFileName(d.SelectedPath); };
        ok.Click += (_, _) => { Dir = dir.Text.Trim(); PairName = name.Text.Trim(); Peer = s.Trusted[who.SelectedIndex]; DialogResult = DialogResult.OK; Close(); };
    }
}

/// <summary>맞추기 전에 무엇이 어떻게 되는지 보여 줌. 지우기는 처음에 꺼져 있음</summary>
sealed class PairPlanForm : Dlg
{
    readonly ListView _list; readonly PairPlan _plan; readonly CancellationTokenSource _cts = new(); bool _running;
    public PairPlanForm(Node node, FolderPair p, PairPlan plan) : base(L("맞출 것 살펴보기 · ", "What would change · ") + p.Name)
    {
        _plan = plan; int N(PairAct a) => plan.Items.Count(x => x.Act == a); int dels = N(PairAct.DelHere) + N(PairAct.DelThere);
        Line(plan.Items.Count == 0 ? L("두 폴더가 똑같습니다", "Both folders are the same") : L($"{p.PeerName} 폴더와 다른 것 {plan.Items.Count}개", $"{plan.Items.Count} differences with {p.PeerName}"), Pal.CardTitle);
        Line(L($"보낼 것 {N(PairAct.Send)} · 받을 것 {N(PairAct.Get)} · 둘 다 바뀜 {N(PairAct.Both)} · 한쪽에서 지움 {dels} · 같은 것 {plan.Same}", $"{N(PairAct.Send)} to send · {N(PairAct.Get)} to get · {N(PairAct.Both)} changed on both · {dels} deleted on one side · {plan.Same} the same"), c: P.SubText, w: 640);
        _list = Ui.Input(new ListView { View = View.Details, CheckBoxes = true, FullRowSelect = true, HeaderStyle = ColumnHeaderStyle.None, BorderStyle = BorderStyle.FixedSingle, Size = new Size(S(680), S(300)), ShowItemToolTips = true, Margin = new Padding(0, 8, 0, 6) }); _list.Columns.Add("", S(230)); _list.Columns.Add("", S(340)); _list.Columns.Add("", S(85), HorizontalAlignment.Right);
        foreach (var i in plan.Items.OrderBy(x => x.Act is PairAct.DelHere or PairAct.DelThere ? 1 : 0)) _list.Items.Add(new ListViewItem(new[] { What(i, p.PeerName), i.Path, Net.NiceSize(i.Size) }) { Tag = i, Checked = i.On, ToolTipText = i.Path, ForeColor = i.Act is PairAct.DelHere or PairAct.DelThere ? P.Danger : i.Act == PairAct.Both ? P.Warn : P.Text });
        if (plan.Items.Count > 0) Body.Controls.Add(_list);
        CheckBox del = null;
        if (dels > 0) { del = new CheckBox { AutoSize = true, ForeColor = P.Text, Text = L($"지운 것도 따라 지우기 ({dels}개 · 보관함으로 옮김)", $"Follow the deletions too ({dels} · moved to the bin)"), Margin = new Padding(0, 4, 0, 2) }; del.CheckedChanged += (_, _) => { foreach (ListViewItem x in _list.Items) if (((PairItem)x.Tag).Act is PairAct.DelHere or PairAct.DelThere) x.Checked = del.Checked; }; Body.Controls.Add(del); }
        if (N(PairAct.Both) > 0) Line(L($"둘 다 바뀐 파일은 둘 다 남깁니다: 이쪽 것이 원래 이름을 갖고, 저쪽 것은 '이름 ({p.PeerName})' 으로 양쪽에 둡니다.", $"Files changed on both sides are both kept: yours keeps the name, theirs becomes 'name ({p.PeerName})' on both devices."), Pal.Small, P.SubText, w: 660);
        if (plan.Skipped.Count > 0) { Line(L($"건너뛴 것 {plan.Skipped.Count}개 (지우거나 바꾸지 않음): ", $"{plan.Skipped.Count} skipped (left alone): ") + string.Join(", ", plan.Skipped.Take(3).Select(x => $"{x.path} ({x.why})")) + (plan.Skipped.Count > 3 ? " …" : ""), Pal.Small, P.SubText, w: 660); }
        var (bn, bs) = FolderPairs.BinSize(p.Dir); if (bn > 0) Line(L($"이 PC 의 보관함: 옛 파일 {bn}개 · {Net.NiceSize(bs)} (알아서 비우지 않습니다)", $"This PC's bin: {bn} old files · {Net.NiceSize(bs)} (never emptied by itself)"), Pal.Small, P.SubText, w: 660);
        var status = Line("", c: P.Accent, w: 660); var (ok, no) = Buttons(plan.Items.Count == 0 ? null : L("맞추기", "Match"), plan.Items.Count == 0 ? L("닫기", "Close") : L("그만두기", "Cancel"), Ui.GSync);
        if (bn > 0) { var open = new FlatButton(L("보관함 열기", "Open the bin"), glyph: Ui.GOpen); open.Click += (_, _) => App.OpenFolder(Path.Combine(p.Dir, SafePath.Bin)); no.Parent.Controls.Add(open); }
        FormClosing += (_, e) => { if (_running) { _cts.Cancel(); e.Cancel = true; status.Text = L("멈추는 중…", "Stopping…"); } };
        if (ok == null) return;
        void Count() { int n = _list.CheckedItems.Count; ok.Enabled = n > 0 && !_running; ok.Text = n > 0 ? L($"{n}개 맞추기", $"Match {n}") : L("맞추기", "Match"); } _list.ItemChecked += (_, _) => Count(); Count();
        ok.Click += async (_, _) =>
        {
            foreach (ListViewItem x in _list.Items) ((PairItem)x.Tag).On = x.Checked;
            _running = true; ok.Enabled = _list.Enabled = false; if (del != null) del.Enabled = false; string end;
            try { var (done, failed) = await Task.Run(() => node.Pairs.Apply(p, plan, (k, n, path) => { try { BeginInvoke(() => { if (_running) status.Text = $"{k + 1} / {n} · {path}"; }); } catch { } }, _cts.Token)); end = L($"{done}개를 맞췄습니다", $"{done} matched") + (failed > 0 ? L($" · {failed}개는 못 했습니다: ", $" · {failed} not done: ") + plan.Items.First(x => x.Error != null).Path + " · " + plan.Items.First(x => x.Error != null).Error : " ✓"); }
            catch (OperationCanceledException) { end = L("멈췄습니다. 맞춘 것까지는 그대로입니다", "Stopped. What was matched stays"); }
            catch (Exception ex) { end = L("멈췄습니다: ", "Stopped: ") + ex.Message; }
            _running = false; status.Text = end; no.Text = L("닫기", "Close"); _list.Enabled = true; foreach (ListViewItem x in _list.Items) { var i = (PairItem)x.Tag; if (i.Done) x.SubItems[0].Text = "✓ " + x.SubItems[0].Text; else if (i.Error != null) { x.SubItems[0].Text = "✗ " + x.SubItems[0].Text; x.ToolTipText = i.Error; } }
        };
    }
    static string What(PairItem i, string who) => i.Act switch
    {
        PairAct.Send => i.New ? L("→ 보냄 (새 파일)", "→ send (new)") : L("→ 보냄 (여기서 고침)", "→ send (edited here)"),
        PairAct.Get => i.New ? L("← 받음 (새 파일)", "← get (new)") : L("← 받음 (저쪽에서 고침)", "← get (edited there)"),
        PairAct.Both => L("⇄ 둘 다 바뀜 · 둘 다 남김", "⇄ both changed · keep both"),
        PairAct.DelThere => L("여기서 지움 · 저쪽도 지울까요", "deleted here · delete there too?"),
        _ => L("저쪽에서 지움 · 여기도 지울까요", "deleted there · delete here too?"),
    };
}
