// 실험실 2차: 시스템을 건드리는 실험 기능 (전송 중에만) — 바꾸기 전 값을 labs-backup.json 에 두고, 끄면 · 앱을 끄면 · 다음에 켤 때 · 제거할 때(--labs-restore) 정확히 되돌림
//   lab.keepAwake  : 주고받는 동안 PC 가 잠들지 않게 (SetThreadExecutionState ES_SYSTEM_REQUIRED, 앱이 꺼지면 Windows 가 자동 해제 · 설정은 안 바꿈)
//   lab.wifiPerf   : 주고받는 동안 지금 전원 계획의 '무선 어댑터 절전 모드' 를 최대 성능(0) 으로 (AC · DC), 끝나고 15초 뒤 원래 값
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text.Json.Nodes;

namespace ShareNow.App;

/// <summary>시스템 값 하나(여러 값 묶음)를 바꾸고 되돌리는 방법. Read: 지금 값 (대상 정보 포함), Target: 바꿀 값, Write: 쓰기</summary>
public sealed class Tweak
{
    public string Key;
    public Func<JsonObject> Read;
    public Func<JsonObject, JsonObject> Target;
    public Func<JsonObject, string> Write;     // null = 성공, 아니면 오류 글
}

public static class SysLabs
{
    // ── 백업 파일 ──
    public static string BackupPath => Path.Combine(Settings.Dir, "labs-backup.json");
    static readonly object Gate = new();
    static JsonObject LoadBackup() { try { return File.Exists(BackupPath) ? JsonNode.Parse(File.ReadAllText(BackupPath)) as JsonObject ?? new() : new(); } catch { return new(); } }
    static void SaveBackup(JsonObject o)
    {
        try
        {
            Directory.CreateDirectory(Settings.Dir);
            if (o.Count == 0) { File.Delete(BackupPath); return; }
            string tmp = BackupPath + ".tmp";
            File.WriteAllText(tmp, o.ToJsonString(new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
            File.Move(tmp, BackupPath, true);
        }
        catch { }
    }
    public static bool HasBackup(string key) { lock (Gate) return LoadBackup().ContainsKey(key); }

    /// <summary>바꾸기: 백업이 없을 때만 지금 값을 백업 (이미 있으면 그게 진짜 원래 값 — 덮어쓰지 않음). 실패하면 되돌리고 백업도 지움</summary>
    public static string Apply(Tweak t)
    {
        lock (Gate)
        {
            var b = LoadBackup();
            JsonObject orig;
            if (b[t.Key] is JsonObject old) orig = old;
            else
            {
                orig = t.Read();
                if (orig == null) return L("이 PC 에서는 이 설정을 읽을 수 없습니다", "This setting can't be read on this PC");
                orig["at"] = DateTime.Now.ToString("s");
                b[t.Key] = orig.DeepClone(); SaveBackup(b);
            }
            string err = t.Write(t.Target(orig));
            if (err != null) { t.Write(orig); b.Remove(t.Key); SaveBackup(b); }
            return err;
        }
    }

    /// <summary>되돌리기: 백업한 값을 그대로 쓰고, 성공하면 백업을 지움</summary>
    public static string Restore(Tweak t)
    {
        lock (Gate)
        {
            var b = LoadBackup();
            if (b[t.Key] is not JsonObject orig) return null;
            string err = t.Write(orig);
            if (err == null) { b.Remove(t.Key); SaveBackup(b); }
            return err;
        }
    }

    // ── 무선 어댑터 절전 모드 (전원 계획) ──
    static readonly Guid SubWireless = new("19cbb8fa-5279-450e-9fac-8a3d5fedd0c1"), WifiPowerMode = new("12bbebe6-58d6-4636-95bb-3217ef867c1a");
    [DllImport("powrprof.dll")] static extern uint PowerGetActiveScheme(IntPtr root, out IntPtr scheme);
    [DllImport("powrprof.dll")] static extern uint PowerReadACValueIndex(IntPtr root, ref Guid scheme, ref Guid sub, ref Guid setting, out uint v);
    [DllImport("powrprof.dll")] static extern uint PowerReadDCValueIndex(IntPtr root, ref Guid scheme, ref Guid sub, ref Guid setting, out uint v);
    [DllImport("powrprof.dll")] static extern uint PowerWriteACValueIndex(IntPtr root, ref Guid scheme, ref Guid sub, ref Guid setting, uint v);
    [DllImport("powrprof.dll")] static extern uint PowerWriteDCValueIndex(IntPtr root, ref Guid scheme, ref Guid sub, ref Guid setting, uint v);
    [DllImport("powrprof.dll")] static extern uint PowerSetActiveScheme(IntPtr root, ref Guid scheme);
    [DllImport("kernel32.dll")] static extern IntPtr LocalFree(IntPtr p);

    static Guid? ActiveScheme()
    {
        if (PowerGetActiveScheme(IntPtr.Zero, out var p) != 0 || p == IntPtr.Zero) return null;
        try { return Marshal.PtrToStructure<Guid>(p); } finally { LocalFree(p); }
    }

    /// <summary>지금 전원 계획의 무선 어댑터 절전 모드 (0 최대 성능 · 1 낮음 · 2 중간 · 3 최대 절전). 없으면 null</summary>
    public static (Guid scheme, uint ac, uint dc)? ReadWifiPower()
    {
        try
        {
            if (ActiveScheme() is not Guid s) return null;
            Guid sub = SubWireless, set = WifiPowerMode;
            if (PowerReadACValueIndex(IntPtr.Zero, ref s, ref sub, ref set, out uint ac) != 0) return null;
            if (PowerReadDCValueIndex(IntPtr.Zero, ref s, ref sub, ref set, out uint dc) != 0) return null;
            return (s, ac, dc);
        }
        catch { return null; }
    }

    public static readonly Tweak WifiPower = new()
    {
        Key = "wifiPerf",
        Read = () => ReadWifiPower() is var (s, ac, dc) ? new JsonObject { ["scheme"] = s.ToString(), ["ac"] = ac, ["dc"] = dc } : null,
        Target = o => new JsonObject { ["scheme"] = (string)o["scheme"], ["ac"] = 0u, ["dc"] = 0u },
        Write = o =>
        {
            try
            {
                Guid s = Guid.Parse((string)o["scheme"]), sub = SubWireless, set = WifiPowerMode;
                uint e1 = PowerWriteACValueIndex(IntPtr.Zero, ref s, ref sub, ref set, (uint)o["ac"]);
                uint e2 = PowerWriteDCValueIndex(IntPtr.Zero, ref s, ref sub, ref set, (uint)o["dc"]);
                if (e1 != 0 || e2 != 0) return L($"전원 설정을 쓰지 못했습니다 (오류 {Math.Max(e1, e2)} — 관리자 정책으로 막혔을 수 있음)", $"Could not write the power setting (error {Math.Max(e1, e2)} — it may be blocked by policy)");
                if (ActiveScheme() == s) PowerSetActiveScheme(IntPtr.Zero, ref s);   // 지금 계획이면 바로 적용
                return null;
            }
            catch (Exception ex) { return ex.Message; }
        }
    };

    // ── PC 잠들지 않게 (이 앱의 전원 요청 — 설정은 바꾸지 않음) ──
    [DllImport("kernel32.dll")] static extern uint SetThreadExecutionState(uint f);
    const uint ES_CONTINUOUS = 0x80000000, ES_SYSTEM_REQUIRED = 0x1;
    static bool _awake, _wifiOn, _wifiFailed;
    static DateTime _lastBusy;
    public static event Action<string> Error;

    /// <summary>UI 스레드 타이머(2초)에서: 주고받는 중이면 켜고, 끝나고 15초 지나면 끔</summary>
    public static void Tick(Settings s, bool busy)
    {
        if (busy) _lastBusy = DateTime.Now;
        bool want = busy || (DateTime.Now - _lastBusy).TotalSeconds < 15;

        bool awake = want && s.Lab("lab.keepAwake");
        if (awake != _awake) { SetThreadExecutionState(awake ? ES_CONTINUOUS | ES_SYSTEM_REQUIRED : ES_CONTINUOUS); _awake = awake; }

        bool wifi = want && s.Lab("lab.wifiPerf");
        if (!s.Lab("lab.wifiPerf")) _wifiFailed = false;
        if (wifi && !_wifiOn && !_wifiFailed)
        {
            string err = Apply(WifiPower);
            if (err == null) _wifiOn = true; else { _wifiFailed = true; Error?.Invoke(err); }
        }
        else if (!wifi && _wifiOn)   // 남은 백업(앱이 갑자기 꺼진 경우)은 켤 때 RestoreAll 이 되돌림
        {
            string err = Restore(WifiPower);
            _wifiOn = false;
            if (err != null) Error?.Invoke(L("Wi-Fi 절전 설정을 되돌리지 못했습니다: ", "Could not restore the Wi-Fi power setting: ") + err);
        }
    }

    /// <summary>모두 되돌리기 (앱 끌 때 · 실험실 버튼 · 제거할 때). 실패한 것의 글 목록</summary>
    public static List<string> RestoreAll()
    {
        var fails = new List<string>();
        try { SetThreadExecutionState(ES_CONTINUOUS); } catch { }
        _awake = false; _wifiOn = false; _wifiFailed = false;
        if (Restore(WifiPower) is string e) fails.Add("Wi-Fi: " + e);
        return fails;
    }

#if DEBUG
    /// <summary>(개발용) 백업 · 되돌리기 시험: 진짜 시스템 대신 HKCU\Software\NowTest\ShareNow 값으로. 끝나면 키를 지움</summary>
    public static string SelfTest()
    {
        const string K = @"Software\NowTest\ShareNow";
        var log = new System.Text.StringBuilder();
        void Check(bool ok, string what) => log.AppendLine((ok ? "PASS " : "FAIL ") + what);
        try
        {
            using (var k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(K)) { k.SetValue("ac", 3); k.SetValue("dc", 2); }
            uint Get(string n) { using var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(K); return (uint)(int)k.GetValue(n); }
            var t = new Tweak
            {
                Key = "selftest",
                Read = () => new JsonObject { ["ac"] = Get("ac"), ["dc"] = Get("dc") },
                Target = o => new JsonObject { ["ac"] = 0u, ["dc"] = 0u },
                Write = o => { using var k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(K); k.SetValue("ac", (int)(uint)o["ac"]); k.SetValue("dc", (int)(uint)o["dc"]); return null; }
            };
            Check(Apply(t) == null && Get("ac") == 0 && Get("dc") == 0, "apply → 0/0");
            Check(HasBackup("selftest"), "backup written");
            Check(Apply(t) == null && (uint)LoadBackup()["selftest"]["ac"] == 3, "second apply keeps the original backup (3)");
            Check(Restore(t) == null && Get("ac") == 3 && Get("dc") == 2, "restore → 3/2");
            Check(!HasBackup("selftest"), "backup removed after restore");
            Check(Restore(t) == null && Get("ac") == 3, "restore with no backup is a no-op");
            var bad = new Tweak { Key = "selftest", Read = t.Read, Target = t.Target, Write = o => (uint)o["ac"] == 0 ? "boom" : t.Write(o) };
            Check(Apply(bad) == "boom" && Get("ac") == 3 && !HasBackup("selftest"), "failed apply rolls back and drops the backup");
            Check(Apply(t) == null, "apply again"); var r = RestoreAllTest(t); Check(r && Get("ac") == 3 && Get("dc") == 2, "restore (as RestoreAll would) after apply");
            var w = ReadWifiPower(); log.AppendLine("INFO wifi power (read only): " + (w is var (s, ac, dc) ? $"{s} ac={ac} dc={dc}" : "n/a"));
        }
        catch (Exception ex) { log.AppendLine("FAIL exception " + ex); }
        finally { try { Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(@"Software\NowTest\ShareNow", false); using var p = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\NowTest"); if (p != null && p.SubKeyCount == 0 && p.ValueCount == 0) Microsoft.Win32.Registry.CurrentUser.DeleteSubKey(@"Software\NowTest", false); } catch { } }
        return log.ToString();
    }
    static bool RestoreAllTest(Tweak t) => Restore(t) == null;
#endif
}

/// <summary>시스템을 건드리는 실험 기능을 켤 때의 경고 창: 바꾸는 것 · 생길 수 있는 문제 · 되돌리는 법 → '이해했고 켭니다'</summary>
sealed class LabWarnForm : Form
{
    public static bool Ask(IWin32Window owner, string title, string changes, string risks, string undo)
    {
        using var f = new LabWarnForm(title, changes, risks, undo);
        return f.ShowDialog(owner) == DialogResult.OK;
    }

    LabWarnForm(string title, string changes, string risks, string undo)
    {
        var p = Pal.Cur;
        Text = L("실험실 · 시스템 설정 변경", "Labs · system change"); FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = MinimizeBox = false; ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent; BackColor = p.Surface; ForeColor = p.Text; Font = Pal.Body; Padding = new Padding(20);
        AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink;
        try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
        var body = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, BackColor = p.Surface, MaximumSize = new Size(560, 0), Padding = new Padding(20, 16, 20, 16) };
        Label T(string t, Font f, Color c, int top = 0) { var l = Ui.Text(t, f, c, new Padding(0, top, 0, 2)); l.MaximumSize = new Size(500, 0); return l; }
        body.Controls.Add(T("⚠ " + title, Pal.CardTitle, p.Warn));
        body.Controls.Add(T(L("이 기능은 Windows 설정을 바꿉니다. 바꾸기 전 값을 저장해 두고, 끄면 정확히 원래대로 되돌립니다.", "This feature changes a Windows setting. The previous value is saved and restored exactly when you turn it off."), Pal.Body, p.SubText, 4));
        body.Controls.Add(T(L("바꾸는 것", "What changes"), Pal.Bold, p.Text, 10)); body.Controls.Add(T(changes, Pal.Small, p.Text));
        body.Controls.Add(T(L("생길 수 있는 문제", "Possible problems"), Pal.Bold, p.Text, 10)); body.Controls.Add(T(risks, Pal.Small, p.Text));
        body.Controls.Add(T(L("되돌리는 법", "How to undo"), Pal.Bold, p.Text, 10)); body.Controls.Add(T(undo, Pal.Small, p.Text));
        var yes = new FlatButton(L("이해했고 켭니다", "I understand, turn on"), FlatButton.Kind.Primary, Ui.GCheck) { DialogResult = DialogResult.OK };
        var no = new FlatButton(L("취소", "Cancel"), FlatButton.Kind.Normal, Ui.GCancel) { DialogResult = DialogResult.Cancel };
        var row = new Row(yes, no) { Margin = new Padding(0, 14, 0, 0) };
        body.Controls.Add(row);
        Controls.Add(body);
        AcceptButton = null; CancelButton = no;   // Enter 로 실수로 켜지지 않게
        Shown += (_, _) => no.Focus();
    }

    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Pal.DarkTitle(Handle, Pal.Cur.Dark); }
#if DEBUG
    /// <summary>(개발용) 경고 창을 화면 밖에 그려 png 로</summary>
    public static void Shot(string png, string title, string a, string b, string c)
    {
        using var f = new LabWarnForm(title, a, b, c) { StartPosition = FormStartPosition.Manual, Location = new Point(-4000, -4000) };
        f.Show(); for (int i = 0; i < 5; i++) { Application.DoEvents(); Thread.Sleep(50); }
        using var bmp = new Bitmap(f.Width, f.Height); f.DrawToBitmap(bmp, new Rectangle(0, 0, f.Width, f.Height)); bmp.Save(png);
    }
#endif
}
