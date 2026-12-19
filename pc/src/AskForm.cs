// 모르는 기기 · 브라우저에서 파일이 오면 묻는 작은 창 (오른쪽 아래, 맨 위, 85초 뒤 자동 거절)
using System.Drawing;

namespace ShareNow.App;

sealed class AskForm : Form
{
    public static void Show(App app, Incoming inc, TaskCompletionSource<bool> tcs)
    {
        var f = new AskForm(app, inc, tcs);
        f.Show();
        f.Activate();
    }

    readonly TaskCompletionSource<bool> _tcs;
    int _left = 85;

    AskForm(App app, Incoming inc, TaskCompletionSource<bool> tcs)
    {
        _tcs = tcs;
        var p = Pal.Cur;
        Text = L("ShareNow · 파일 받기", "ShareNow · Incoming files"); FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = MinimizeBox = false; TopMost = true; ShowInTaskbar = true;
        BackColor = p.Surface; ForeColor = p.Text; Font = Pal.Body; Padding = new Padding(18);
        ClientSize = new Size(420, 340); StartPosition = FormStartPosition.Manual;
        var wa = Screen.PrimaryScreen.WorkingArea; Location = new Point(wa.Right - Width - 16, wa.Bottom - Height - 16);
        try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

        var body = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, BackColor = p.Surface };
        body.Controls.Add(Ui.Text(L($"{inc.FromName} 가 보내려 합니다", $"{inc.FromName} wants to send"), Pal.CardTitle));
        body.Controls.Add(Ui.Sub($"{L($"{inc.Files.Count}개", $"{inc.Files.Count} files")} · {Net.NiceSize(inc.Total)}{(inc.Browser ? L(" · 브라우저에서", " · from a browser") : "")}{(inc.FromIp != null ? " · " + inc.FromIp : "")}"));
        var list = new Label { AutoSize = true, MaximumSize = new Size(380, 110), Font = Pal.Small, ForeColor = p.SubText, Margin = new Padding(0, 4, 0, 8),
            Text = string.Join("\n", inc.Files.Take(6).Select(x => $"• {x.Name}  ({Net.NiceSize(x.Size)})")) + (inc.Files.Count > 6 ? L($"\n… 외 {inc.Files.Count - 6}개", $"\n… and {inc.Files.Count - 6} more") : "") };
        body.Controls.Add(list);
        // 저장 위치: 이번 묶음만 다른 폴더로
        var where = new Label { AutoSize = true, MaximumSize = new Size(380, 0), ForeColor = p.SubText, Margin = new Padding(0, 0, 0, 6), Text = L("저장: ", "Save to: ") + inc.BaseDir };
        var change = new FlatButton(L("저장 위치 바꾸기…", "Change folder…"), FlatButton.Kind.Normal, Ui.GFolder);
        change.Click += (_, _) => { _left = Math.Max(_left, 60); using var d = new FolderBrowserDialog { SelectedPath = inc.BaseDir, Description = L("이번에 받을 폴더", "Folder for this transfer") }; if (d.ShowDialog(this) == DialogResult.OK) { inc.BaseDir = app.Node.SaveDirFor(d.SelectedPath, inc.FromName); where.Text = L("저장: ", "Save to: ") + inc.BaseDir; } };
        body.Controls.Add(where); body.Controls.Add(change);
        var yes = new FlatButton(L("받기", "Accept"), FlatButton.Kind.Primary, Ui.GDownload);
        var no = new FlatButton(L("거절 (85)", "Decline (85)"), FlatButton.Kind.Normal, Ui.GCancel);
        body.Controls.Add(new Row(yes, no));
        Controls.Add(body);
        yes.Click += (_, _) => Done(true);
        no.Click += (_, _) => Done(false);
        var t = new System.Windows.Forms.Timer { Interval = 1000 };
        t.Tick += (_, _) => { _left--; no.Text = L($"거절 ({_left})", $"Decline ({_left})"); if (_left <= 0) Done(false); };
        t.Start();
        FormClosed += (_, _) => { t.Dispose(); _tcs.TrySetResult(false); };
        System.Media.SystemSounds.Asterisk.Play();
    }

    /// <summary>화면 찍기 (shot &lt;png&gt; ask)</summary>
    public static int Shot(App app, string png)
    {
        var inc = new Incoming { FromName = "Galaxy S24", FromIp = System.Net.IPAddress.Parse("192.168.0.12"), BaseDir = app.Node.SaveDirFor(app.S.SaveDir, "Galaxy S24"),
            Files = { new InFile { Name = "IMG_2041.jpg", Size = 3_400_000 }, new InFile { Name = "영상.mp4", Size = 81_000_000 } } };
        using var f = new AskForm(app, inc, new TaskCompletionSource<bool>()) { StartPosition = FormStartPosition.Manual, Location = new Point(-4000, -4000), ShowInTaskbar = false };
        f.Show(); for (int i = 0; i < 8; i++) { Application.DoEvents(); Thread.Sleep(80); }
        using var bmp = new Bitmap(f.Width, f.Height); f.DrawToBitmap(bmp, new Rectangle(0, 0, f.Width, f.Height)); bmp.Save(png, System.Drawing.Imaging.ImageFormat.Png);
        app.Shutdown(); return 0;
    }

    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Pal.DarkTitle(Handle, Pal.Cur.Dark); }
    void Done(bool ok) { _tcs.TrySetResult(ok); Close(); }
}
