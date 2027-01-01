// 모르는 기기 · 브라우저에서 파일이 오면 묻는 작은 창 (오른쪽 아래, 맨 위, 85초 뒤 자동 거절)
using System.Drawing;

namespace ShareNow.App;

sealed class AskForm : Form
{
    public static void Show(App app, Incoming inc, TaskCompletionSource<bool> tcs)
    {
        var f = new AskForm(app, inc, tcs);
        f.Show();   // 앞에 띄우되 쓰던 창의 키보드는 뺏지 않음 (치던 글자가 '받기' 나 '거절' 을 누르지 않게)
    }

    protected override bool ShowWithoutActivation => true;
    readonly TaskCompletionSource<bool> _tcs;
    int _left = 85;

    AskForm(App app, Incoming inc, TaskCompletionSource<bool> tcs)
    {
        _tcs = tcs;
        var p = Pal.Cur;
        Text = L("PassOver · 파일 받기", "PassOver · Incoming files"); FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = MinimizeBox = false; TopMost = true; ShowInTaskbar = true;
        BackColor = p.Surface; ForeColor = p.Text; Font = Pal.Body; Padding = new Padding(18);
        ClientSize = new Size(420, 340 + (inc.Trusted ? 0 : inc.Lookalike ? 44 : 20) + (inc.Bundle != null ? 24 : 0) + (inc.Note != null ? 64 : 0) + (inc.Files.Any(x => x.RuleBase != null) ? 22 : 0)); StartPosition = FormStartPosition.Manual;
        var wa = Screen.PrimaryScreen.WorkingArea; Location = new Point(wa.Right - Width - 16, wa.Bottom - Height - 16);
        try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

        var body = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, BackColor = p.Surface };
        body.Controls.Add(Ui.Text(L($"{inc.FromName} 가 보내려 합니다", $"{inc.FromName} wants to send"), Pal.CardTitle));
        body.Controls.Add(Ui.Sub($"{L($"{inc.Files.Count}개", $"{inc.Files.Count} files")} · {Net.NiceSize(inc.Total)}{(inc.Browser ? L(" · 브라우저에서", " · from a browser") : "")}{(inc.FromIp != null ? " · " + inc.FromIp : "")}"));
        if (!inc.Trusted) body.Controls.Add(new Label { AutoSize = true, MaximumSize = new Size(380, 44), ForeColor = inc.Lookalike ? p.Danger : p.SubText, Font = inc.Lookalike ? Pal.Bold : Pal.Small, UseMnemonic = false, Text = inc.Lookalike ? L("짝지은 기기와 이름이 같지만 다른 기기입니다. 아는 사람이 보낸 것인지 확인하세요.", "Same name as a paired device, but it is a different one. Check who is sending.") : L("짝짓지 않은 기기", "Not a paired device") });
        if (inc.Bundle != null) body.Controls.Add(new Label { AutoSize = true, MaximumSize = new Size(380, 22), AutoEllipsis = true, Font = Pal.Bold, ForeColor = p.Text, Text = inc.Bundle, UseMnemonic = false });
        if (inc.Note != null) body.Controls.Add(new Label { AutoSize = true, MaximumSize = new Size(380, 58), AutoEllipsis = true, ForeColor = p.Text, Text = "“" + inc.Note + "”", UseMnemonic = false });
        var list = new Label { AutoSize = true, MaximumSize = new Size(380, 110), UseMnemonic = false, Font = Pal.Small, ForeColor = p.SubText, Margin = new Padding(0, 4, 0, 8),
            Text = string.Join("\n", inc.Files.Take(6).Select(x => $"• {x.Name}  ({Net.NiceSize(x.Size)})")) + (inc.Files.Count > 6 ? L($"\n… 외 {inc.Files.Count - 6}개", $"\n… and {inc.Files.Count - 6} more") : "") };
        body.Controls.Add(list);
        // 저장 위치: 이번 묶음만 다른 폴더로
        var where = new Label { AutoSize = true, MaximumSize = new Size(380, 0), ForeColor = p.SubText, Margin = new Padding(0, 0, 0, 6), Text = L("저장: ", "Save to: ") + inc.BaseDir };
        int ruled = inc.Files.Count(x => x.RuleBase != null);
        var rule = new Label { AutoSize = true, Visible = ruled > 0, ForeColor = p.Accent, Margin = new Padding(0, 0, 0, 4), Text = L($"받을 자리 규칙: {ruled}개는 정한 폴더로", $"Save rules: {ruled} go to their own folder") };
        var change = new FlatButton(L("저장 위치 바꾸기…", "Change folder…"), FlatButton.Kind.Normal, Ui.GFolder);
        change.Click += (_, _) => { _left = Math.Max(_left, 60); using var d = new FolderBrowserDialog { SelectedPath = inc.BaseDir, Description = L("이번에 받을 폴더", "Folder for this transfer") }; if (d.ShowDialog(this) == DialogResult.OK) { inc.BaseDir = app.Node.SaveDirFor(d.SelectedPath, inc.FromName); inc.DirChosen = true; rule.Visible = false; where.Text = L("저장: ", "Save to: ") + inc.BaseDir; } };
        body.Controls.Add(where); body.Controls.Add(rule); body.Controls.Add(change);
        var yes = new FlatButton(L("받기", "Accept"), FlatButton.Kind.Primary, Ui.GDownload);
        var no = new FlatButton(L("거절 (85)", "Decline (85)"), FlatButton.Kind.Normal, Ui.GCancel);
        body.Controls.Add(new Row(yes, no));
        Controls.Add(body);
        yes.Click += (_, _) => Done(true);
        no.Click += (_, _) => Done(false);
        var t = new System.Windows.Forms.Timer { Interval = 1000 };
        t.Tick += (_, _) => { if (inc.State != XferState.Asking) { Close(); return; } /* 보내는 쪽이 취소함 */ _left--; no.Text = L($"거절 ({_left})", $"Decline ({_left})"); if (_left <= 0) Done(false); };
        t.Start();
        FormClosed += (_, _) => { t.Dispose(); _tcs.TrySetResult(false); };
        if (!MiniHttp.LocalOnly) System.Media.SystemSounds.Asterisk.Play();
    }

    /// <summary>화면 찍기 (shot &lt;png&gt; ask)</summary>
    public static int Shot(App app, string png)
    {
        var inc = new Incoming { FromName = "Galaxy S24", Lookalike = Environment.GetEnvironmentVariable("SHOT_TWIN") == "1", Bundle = L("여름 여행 둘째 날", "Summer trip, day 2"), Note = L("바다 사진만 골랐어요. 영상은 소리가 커요.", "Only the beach shots. The video is loud."), FromIp = System.Net.IPAddress.Parse("192.168.0.12"), BaseDir = app.Node.SaveDirFor(app.S.SaveDir, "Galaxy S24"),
            Files = { new InFile { Name = "IMG_2041.jpg", Size = 3_400_000, RuleBase = @"D:\Photos" }, new InFile { Name = "영상.mp4", Size = 81_000_000 } } };
        using var f = new AskForm(app, inc, new TaskCompletionSource<bool>()) { StartPosition = FormStartPosition.Manual, Location = new Point(-4000, -4000), ShowInTaskbar = false };
        f.Show(); for (int i = 0; i < 8; i++) { Application.DoEvents(); Thread.Sleep(80); }
        using var bmp = new Bitmap(f.Width, f.Height); f.DrawToBitmap(bmp, new Rectangle(0, 0, f.Width, f.Height)); bmp.Save(png, System.Drawing.Imaging.ImageFormat.Png);
        app.Shutdown(); return 0;
    }

    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Pal.DarkTitle(Handle, Pal.Cur.Dark); }
    void Done(bool ok) { _tcs.TrySetResult(ok); Close(); }
}
