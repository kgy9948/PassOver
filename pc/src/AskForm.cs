// 모르는 기기 · 브라우저에서 파일이 오면 묻는 작은 창 (오른쪽 아래, 맨 위, 85초 뒤 자동 거절)
using System.Drawing;

namespace ShareNow.App;

sealed class AskForm : Form
{
    public static void Show(App app, Incoming inc, TaskCompletionSource<bool> tcs)
    {
        var f = new AskForm(inc, tcs);
        f.Show();
        f.Activate();
    }

    readonly TaskCompletionSource<bool> _tcs;
    int _left = 85;

    AskForm(Incoming inc, TaskCompletionSource<bool> tcs)
    {
        _tcs = tcs;
        var p = Pal.Cur;
        Text = L("ShareNow · 파일 받기", "ShareNow · Incoming files"); FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = MinimizeBox = false; TopMost = true; ShowInTaskbar = true;
        BackColor = p.Surface; ForeColor = p.Text; Font = Pal.Body; Padding = new Padding(18);
        ClientSize = new Size(420, 280); StartPosition = FormStartPosition.Manual;
        var wa = Screen.PrimaryScreen.WorkingArea; Location = new Point(wa.Right - Width - 16, wa.Bottom - Height - 16);
        try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

        var body = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, BackColor = p.Surface };
        body.Controls.Add(Ui.Text(L($"{inc.FromName} 가 보내려 합니다", $"{inc.FromName} wants to send"), Pal.CardTitle));
        body.Controls.Add(Ui.Sub($"{L($"{inc.Files.Count}개", $"{inc.Files.Count} files")} · {Net.NiceSize(inc.Total)}{(inc.Browser ? L(" · 브라우저에서", " · from a browser") : "")}{(inc.FromIp != null ? " · " + inc.FromIp : "")}"));
        var list = new Label { AutoSize = true, MaximumSize = new Size(380, 110), Font = Pal.Small, ForeColor = p.SubText, Margin = new Padding(0, 4, 0, 8),
            Text = string.Join("\n", inc.Files.Take(6).Select(x => $"• {x.Name}  ({Net.NiceSize(x.Size)})")) + (inc.Files.Count > 6 ? L($"\n… 외 {inc.Files.Count - 6}개", $"\n… and {inc.Files.Count - 6} more") : "") };
        body.Controls.Add(list);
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

    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Pal.DarkTitle(Handle, Pal.Cur.Dark); }
    void Done(bool ok) { _tcs.TrySetResult(ok); Close(); }
}
