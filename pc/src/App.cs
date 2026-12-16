// 앱 본체: 노드(받기 서버 · 찾기) · 트레이 · 클립보드 동기화 · 보내기 기록. 창(MainForm)은 열 때만 만듦
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace ShareNow.App;

public sealed class OutXfer
{
    public string To, Title; public long Sent, Total; public string State = L("보내는 중", "Sending"); public bool Done, Failed; public DateTime Time = DateTime.Now;
}

public sealed class App : ApplicationContext
{
    public readonly Settings S;
    public readonly Node Node;
    readonly NotifyIcon _tray;
    readonly Control _ui = new();          // UI 스레드로 넘기기용
    public MainForm Form;
    public readonly List<string> Staged = new();      // 보낼 파일 (끌어다 놓은 것)
    public readonly List<OutXfer> Outgoing = new();
    public event Action Changed;            // 기기 · 기록 · 올려 둔 파일이 바뀜
    readonly ClipWatcher _clip;
    string _lastClipSet;
    readonly bool _shot;

    public App(Settings s, string[] args)
    {
        S = s;
        _shot = args.Contains("--shot");
        _ui.CreateControl();
        Node = new Node(S);
        Node.Ask = inc => { var tcs = new TaskCompletionSource<bool>(); Post(() => AskForm.Show(this, inc, tcs)); return tcs.Task; };
        Node.InChanged += inc => Post(() => OnIncoming(inc));
        Node.TextReceived += m => Post(() => OnText(m));
        Node.Paired += t => Post(() => { Notify(L("짝지었습니다", "Paired"), t.Name + L(" 와 이제 묻지 않고 주고받습니다", " will now send and receive without asking")); Changed?.Invoke(); });
        Node.Disc.Changed += () => Post(() => Changed?.Invoke());
        if (!_shot)
        {
            try { Node.Start(); } catch (Exception ex) { MessageBox.Show(L("받기 서버를 열지 못했습니다: ", "Could not open the receiver: ") + ex.Message, "ShareNow"); }
        }

        _tray = new NotifyIcon { Text = "ShareNow", Visible = !_shot };
        try { _tray.Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { _tray.Icon = SystemIcons.Application; }
        BuildTrayMenu();
        _tray.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) ShowMain(); };
        _tray.BalloonTipClicked += (_, _) => _balloonClick?.Invoke();

        _clip = new ClipWatcher(OnClipboard);
        if (!_shot) HandleArgs(args, false);
        SystemEvents.UserPreferenceChanged += OnSystemTheme;
    }

    void OnSystemTheme(object s, UserPreferenceChangedEventArgs e)
    {
        if (e.Category != UserPreferenceCategory.General || S.Theme is "light" or "dark") return;
        Post(() => { var p = Pal.For(S.Theme); if (p != Pal.Cur) { Pal.Cur = p; ReopenMain(); } });
    }

    public void Post(Action a) { try { if (_ui.IsHandleCreated) _ui.BeginInvoke(a); } catch { } }

    public void HandleArgs(string[] args, bool fromOther)
    {
        int si = Array.IndexOf(args, "--send");
        if (si >= 0)
        {
            Stage(args.Skip(si + 1).Where(a => File.Exists(a) || Directory.Exists(a)));
            ShowMain("home");
            return;
        }
        if (args.Contains("--tray") && !fromOther) return;
        ShowMain();
    }

    public void Stage(IEnumerable<string> paths)
    {
        foreach (var p in paths)
        {
            if (Directory.Exists(p)) { try { Staged.AddRange(Directory.EnumerateFiles(p, "*", SearchOption.AllDirectories).Take(5000)); } catch { } }
            else if (File.Exists(p) && !Staged.Contains(p)) Staged.Add(p);
        }
        Changed?.Invoke();
    }

    /// <summary>알림 영역 메뉴 (언어를 바꾸면 다시 만듦)</summary>
    public void BuildTrayMenu()
    {
        var old = _tray.ContextMenuStrip; var menu = new ContextMenuStrip();
        menu.Items.Add(L("열기", "Open"), null, (_, _) => ShowMain());
        menu.Items.Add(L("파일 보내기…", "Send files…"), null, (_, _) => { ShowMain(); Form?.PickFiles(); });
        menu.Items.Add(L("클립보드 보내기…", "Send clipboard…"), null, (_, _) => { ShowMain("clip"); });
        menu.Items.Add(L("QR · 링크", "QR · Link"), null, (_, _) => ShowMain("links"));
        menu.Items.Add(L("받은 폴더 열기", "Open received folder"), null, (_, _) => OpenFolder(S.SaveDir));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(L("끝내기", "Quit"), null, (_, _) => Shutdown());
        _tray.ContextMenuStrip = menu; old?.Dispose();
    }

    public void ShowMain(string page = null)
    {
        if (Form == null || Form.IsDisposed)
        {
            Form = new MainForm(this);
            Form.FormClosed += (_, _) => { Form = null; GC.Collect(); };
            if (page != null) Form.ShowPage(page);
            Form.Show();
        }
        else
        {
            if (page != null) Form.ShowPage(page);
            NoFlicker.ShowSmooth(Form, () => { if (Form.WindowState == FormWindowState.Minimized) Form.WindowState = FormWindowState.Normal; Form.Show(); });
        }
        Form.Activate();
    }

    /// <summary>테마를 바꾸면 창을 새로 만듦 (같은 페이지로)</summary>
    public void ReopenMain()
    {
        if (Form == null) return;
        string page = Form.Current; var loc = Form.Location; var size = Form.Size;
        var old = Form; Form = null; old.Close();
        Form = new MainForm(this) { StartPosition = FormStartPosition.Manual, Location = loc, Size = size };
        Form.FormClosed += (_, _) => { Form = null; GC.Collect(); };
        Form.ShowPage(page); Form.Show();
    }

    Action _balloonClick;
    public void Notify(string title, string text, Action click = null)
    {
        _balloonClick = click;
        try { _tray.ShowBalloonTip(5000, title, text.Length > 200 ? text[..200] + "…" : text, ToolTipIcon.None); } catch { }
    }

    readonly HashSet<string> _notified = new();
    void OnIncoming(Incoming inc)
    {
        if (inc.State == XferState.Done && _notified.Add(inc.Token))
        {
            string dir = Path.GetDirectoryName(inc.Files[0].SavedPath);
            Notify(L($"{inc.FromName} 에서 받음", $"Received from {inc.FromName}"), inc.Files.Count == 1 ? inc.Files[0].Name : L($"{inc.Files.Count}개 파일 · {Net.NiceSize(inc.Total)}", $"{inc.Files.Count} files · {Net.NiceSize(inc.Total)}"),
                () => { if (inc.Files.Count == 1) Process.Start("explorer.exe", $"/select,\"{inc.Files[0].SavedPath}\""); else OpenFolder(dir); });
        }
        Changed?.Invoke();
    }

    void OnText(TextMsg m)
    {
        if (m.Clip)
        {
            _lastClipSet = m.Text;
            try { Clipboard.SetText(m.Text); } catch { }
            Notify(L("클립보드 · ", "Clipboard · ") + m.FromName, m.Text);
        }
        else Notify(m.FromName + L(" 가 보낸 글", " sent text"), m.Text + L("\n(누르면 복사)", "\n(click to copy)"), () => { try { Clipboard.SetText(m.Text); } catch { } });
        Changed?.Invoke();
    }

    // 클립보드 동기화: 바뀌면 짝지은 기기 중 지금 보이는 곳으로
    void OnClipboard()
    {
        if (!S.ClipSync) return;
        string t; try { if (!Clipboard.ContainsText()) return; t = Clipboard.GetText(); } catch { return; }
        if (string.IsNullOrEmpty(t) || t == _lastClipSet || t.Length > 200_000) return;
        _lastClipSet = t;
        var targets = Node.Disc.Peers.Where(p => S.Trusted.Any(x => x.Id == p.Id)).ToList();
        foreach (var p in targets) _ = Client.SendText(S, p.BaseUrl, p.Id, t, true).ContinueWith(_ => { });
    }

    /// <summary>파일 보내기 (진행은 Outgoing 에)</summary>
    public async Task SendTo(string baseUrl, string peerId, string name, List<string> files)
    {
        if (files.Count == 0) return;
        var x = new OutXfer { To = name, Title = files.Count == 1 ? Path.GetFileName(files[0]) : L($"{files.Count}개 파일", $"{files.Count} files"), Total = files.Sum(f => new FileInfo(f).Length), State = L("수락 기다리는 중", "Waiting for them to accept") };
        Outgoing.Insert(0, x); Changed?.Invoke();
        try
        {
            await Client.SendFiles(S, baseUrl, peerId, files, (d, t, what) => Post(() => { x.Sent = d; x.State = L("보내는 중", "Sending"); Changed?.Invoke(); }));
            x.Done = true; x.State = L("보냄", "Sent"); x.Sent = x.Total;
        }
        catch (Exception ex) { x.Failed = true; x.State = L("실패: ", "Failed: ") + ex.Message; }
        Changed?.Invoke();
    }

    public static void OpenFolder(string dir) { try { Directory.CreateDirectory(dir); Process.Start("explorer.exe", $"\"{dir}\""); } catch { } }
    public static void OpenUrl(string u) { try { Process.Start(new ProcessStartInfo(u) { UseShellExecute = true }); } catch { } }

    // ── Windows 시작 · 탐색기 '보내기' ──
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    public static bool StartWithWindows
    {
        get { using var k = Registry.CurrentUser.OpenSubKey(RunKey); return k?.GetValue("ShareNow") != null; }
        set
        {
            using var k = Registry.CurrentUser.CreateSubKey(RunKey);
            if (value) k.SetValue("ShareNow", $"\"{Application.ExecutablePath}\" --tray"); else k.DeleteValue("ShareNow", false);
        }
    }
    static string SendToLink => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.SendTo), "ShareNow.lnk");
    public static bool InSendTo
    {
        get => File.Exists(SendToLink);
        set
        {
            try
            {
                if (!value) { File.Delete(SendToLink); return; }
                dynamic wsh = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
                dynamic l = wsh.CreateShortcut(SendToLink);
                l.TargetPath = Application.ExecutablePath; l.Arguments = "--send"; l.IconLocation = Application.ExecutablePath + ",0"; l.Description = L("ShareNow 로 보내기", "Send with ShareNow");
                l.Save();
            }
            catch { }
        }
    }

    public void Shutdown()
    {
        SystemEvents.UserPreferenceChanged -= OnSystemTheme;
        _tray.Visible = false; _tray.Dispose();
        _clip.Dispose();
        Node.Dispose();
        Form?.Close();
        ExitThread();
    }
}

/// <summary>클립보드가 바뀌면 알림 (AddClipboardFormatListener)</summary>
sealed class ClipWatcher : NativeWindow, IDisposable
{
    [DllImport("user32.dll")] static extern bool AddClipboardFormatListener(IntPtr h);
    [DllImport("user32.dll")] static extern bool RemoveClipboardFormatListener(IntPtr h);
    readonly Action _changed; DateTime _last;
    public ClipWatcher(Action changed)
    {
        _changed = changed;
        CreateHandle(new CreateParams { Parent = new IntPtr(-3) });   // HWND_MESSAGE
        AddClipboardFormatListener(Handle);
    }
    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x031D && (DateTime.Now - _last).TotalMilliseconds > 300) { _last = DateTime.Now; try { _changed(); } catch { } }
        base.WndProc(ref m);
    }
    public void Dispose() { try { RemoveClipboardFormatListener(Handle); DestroyHandle(); } catch { } }
}
