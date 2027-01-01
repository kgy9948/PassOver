// NAMU.LABS 공용: 앱 안에서 끝나는 업데이트 창 (NowKit 을 쓰지 않는 .NET 앱용 — RemoteNow · ShareNow · ClaNotiNow)
// 원본: G:\as\github\NowKit\Shared\UpdateCore.cs  (고치면 각 앱에 복사)
//  새 버전 확인 → 이 앱의 달라진 점 → 받기 → 설치 → 다시 열기. 브라우저를 열지 않는다. 안내 글은 앱마다 UpdateInfo.Note 로 준다.
//  설치형: <앱>-<버전>-Setup.exe /S /run (모든 사용자용이면 UAC, 취소하면 앱은 그대로) · 포터블: zip 을 풀어 파일을 바꿔 끼우고 다시 실행
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace NamuLabs
{
    public sealed class UpdateInfo
    {
        public string App = "", Version = "";
        /// <summary>이 앱만의 안내 (업데이트하는 동안 무엇이 멈추는지 · 언제 하면 좋은지)</summary>
        public string Note = "";
        public bool English, Dark = true, Portable;
        public Color Accent = Color.FromArgb(79, 107, 255);
        public Font Font;
        /// <summary>지금 업데이트하면 안 되는 이유 (전송 중 등). 괜찮으면 null</summary>
        public Func<string> Block;
        /// <summary>묻지 않고 앱을 끝냄</summary>
        public Action Quit = () => Application.Exit();
        /// <summary>업데이트한 뒤 다시 켜기 (앱 설정 update.relaunch, 기본 켜짐). false = 설치만 하고 켜지 않음</summary>
        public bool Relaunch = true;
        /// <summary>릴리스 파일 고르기를 바꿀 때 (기본: 설치형 = -Setup.exe, 포터블 = -Portable.zip)</summary>
        public Func<string, bool> Asset;
        /// <summary>받은 파일을 직접 설치할 때 (기본 방식 대신)</summary>
        public Action<string> Apply;
    }

    public sealed class UpdateRelease
    {
        public Version Ver; public string Tag = "", Notes = "", FileUrl, FileName, Error; public long Size;
        /// <summary>릴리스에 적힌 파일의 SHA-256 (소문자 16진, 모르면 null)</summary>
        public string Sha;
        public string VerText => Ver?.ToString(3) ?? "";
    }

    public static class UpdateCore
    {
        static readonly HttpClient Http = new HttpClient { Timeout = TimeSpan.FromMinutes(30) };

        public static Version Parse(string s)
        {
            var m = Regex.Match(s ?? "", @"(\d+)\.(\d+)(?:\.(\d+))?");
            return m.Success ? new Version(int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value), m.Groups[3].Success ? int.Parse(m.Groups[3].Value) : 0) : null;
        }

        public static async Task<UpdateRelease> Latest(UpdateInfo i)
        {
            var r = new UpdateRelease();
            try
            {
                using var ct = new CancellationTokenSource(TimeSpan.FromSeconds(20));
                if (Http.DefaultRequestHeaders.UserAgent.Count == 0) Http.DefaultRequestHeaders.UserAgent.ParseAdd("NAMU.LABS-" + i.App + "/" + i.Version);
                var j = await SiteReleases.Latest(Http, i.App)   // 사이트 releases.json 먼저 (GitHub 한도에 덜 걸림)
                        ?? JsonNode.Parse(await Http.GetStringAsync("https://api.github.com/repos/kgy9948/" + i.App + "/releases/latest", ct.Token));
                r.Tag = (string)j?["tag_name"] ?? ""; r.Ver = Parse(r.Tag); r.Notes = (string)j?["body"] ?? "";
                var ok = i.Asset ?? (n => n.StartsWith(i.App + "-", StringComparison.OrdinalIgnoreCase) && n.EndsWith(i.Portable ? "-Portable.zip" : "-Setup.exe", StringComparison.OrdinalIgnoreCase));
                if (j?["assets"] is JsonArray a)
                    foreach (var x in a)
                        if ((string)x?["name"] is { } n && ok(n)) { r.FileName = n; r.FileUrl = (string)x["browser_download_url"]; r.Size = (long?)x["size"] ?? 0; r.Sha = Digest((string)x["digest"]); break; }
                if (r.Ver == null) r.Error = i.English ? "Could not read the latest version" : "최신 버전 번호를 읽지 못했습니다";
            }
            catch (OperationCanceledException) { r.Error = i.English ? "The server did not answer in time" : "서버가 제때 답하지 않았습니다"; }
            catch (Exception ex) { r.Error = ex.GetBaseException().Message; }
            return r;
        }

        // ── 받은 파일이 정말 이 앱이 낸 것인지: 이 저장소의 릴리스 주소 + 릴리스에 적힌 SHA-256 이 맞을 때만 실행 (값을 알 수 없어도 실행하지 않음) ──
        public static string Digest(string s) { var m = Regex.Match(s ?? "", "^sha256:([0-9a-fA-F]{64})$"); return m.Success ? m.Groups[1].Value.ToLowerInvariant() : null; }
        internal static bool Ours(string app, string url) => Regex.IsMatch(url ?? "", "^https://github\\.com/kgy9948/" + Regex.Escape(app) + @"/releases/download/[^/?#\\]+/[^/?#\\]+$", RegexOptions.IgnoreCase) && !url.Contains("..");
        /// <summary>릴리스 목록에 확인값이 없을 때: GitHub 에 그 태그를 묻고, 안 되면 사이트 목록에서 같은 주소의 것을 찾음</summary>
        internal static async Task<string> FindDigest(string app, string tag, string url, Func<string, Task<string>> get)
        {
            string In(JsonNode a) => (a as JsonArray)?.Where(x => string.Equals((string)x?["browser_download_url"], url, StringComparison.OrdinalIgnoreCase)).Select(x => Digest((string)x["digest"])).FirstOrDefault(d => d != null);
            try { if (In(JsonNode.Parse(await get("https://api.github.com/repos/kgy9948/" + app + "/releases/tags/" + Uri.EscapeDataString(tag)))?["assets"]) is { } d) return d; } catch (Exception e) when (e is not OutOfMemoryException) { }
            try { return (JsonNode.Parse(await get("https://kgy9948.github.io/releases.json"))?["repos"]?[app] as JsonArray)?.Select(r => In(r?["assets"])).FirstOrDefault(d => d != null); } catch (Exception e) when (e is not OutOfMemoryException) { return null; }
        }
        static string Unsure(UpdateInfo i) => i.English ? "This release can't be confirmed as the real one right now, so it was not installed. Please try again in a while." : "이 릴리스의 파일이 진짜인지 지금은 확인할 수 없어 설치하지 않았습니다. 잠시 뒤 다시 해 보세요.";
        static FileStream _hold;
        /// <summary>크기와 SHA-256 을 견줌. 맞으면 실행할 때까지 아무도 바꿔치기하지 못하게 붙잡아 둠. 다르면 까닭</summary>
        internal static string Wrong(UpdateInfo i, UpdateRelease r, string path)
        {
            _hold?.Dispose(); _hold = null; if (r.Sha == null) return Unsure(i); if (!File.Exists(path)) return i.English ? "The file is missing" : "파일이 없습니다";
            var s = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            if ((r.Size <= 0 || s.Length == r.Size) && Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(s)).ToLowerInvariant() == r.Sha) { _hold = s; return null; }
            s.Dispose(); return i.English ? "The downloaded file is not the one that was released, so it was deleted." : "받은 파일이 릴리스의 파일과 달라 지웠습니다.";
        }
        /// <summary>이만큼 아무것도 오지 않으면 받기를 멈춤 (초)</summary>
        public static int StallSeconds = 30;

        public static async Task<string> Download(UpdateInfo i, UpdateRelease r, IProgress<double> progress, CancellationToken cancel)
        {
            if (!Ours(i.App, r.FileUrl)) throw new IOException(Unsure(i));
            r.Sha ??= await FindDigest(i.App, r.Tag, r.FileUrl, u => Http.GetStringAsync(u, cancel).WaitAsync(TimeSpan.FromSeconds(20), cancel)); if (r.Sha == null) throw new IOException(Unsure(i));
            using var quiet = CancellationTokenSource.CreateLinkedTokenSource(cancel); void Alive() => quiet.CancelAfter(TimeSpan.FromSeconds(StallSeconds)); Alive();
            try { return await Download0(i, r, progress, quiet.Token, Alive); }
            catch (OperationCanceledException) when (!cancel.IsCancellationRequested) { throw new IOException(i.English ? $"Nothing arrived for {StallSeconds} seconds, so the download was stopped. Check the connection and try again." : $"{StallSeconds}초 동안 아무것도 오지 않아 받기를 멈췄습니다. 연결을 확인하고 다시 해 보세요."); }
        }
        static async Task<string> Download0(UpdateInfo i, UpdateRelease r, IProgress<double> progress, CancellationToken ct, Action alive)
        {
            string dir = Path.Combine(Path.GetTempPath(), "NAMU.LABS", "update"); Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, r.VerText + "-" + Path.GetFileName(r.FileName)), part = path + ".part";
            if (File.Exists(path) && Wrong(i, r, path) == null) { progress?.Report(1); return path; }
            using (var resp = await Http.GetAsync(r.FileUrl, HttpCompletionOption.ResponseHeadersRead, ct))
            {
                resp.EnsureSuccessStatusCode();
                long total = resp.Content.Headers.ContentLength ?? r.Size, done = 0; int last = -1;
                using (var src = await resp.Content.ReadAsStreamAsync(ct))
                using (var dst = new FileStream(part, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16, true))
                {
                    var buf = new byte[1 << 16]; int n;
                    while ((n = await src.ReadAsync(buf, ct)) > 0)
                    {
                        alive(); await dst.WriteAsync(buf.AsMemory(0, n), ct); done += n;
                        if (total > 0 && (int)(done * 100 / total) is var p && p != last) { last = p; progress?.Report(done / (double)total); }
                    }
                }
                if (total > 0 && done != total) throw new IOException(i.English ? "The download is incomplete" : "받은 크기가 맞지 않습니다 (" + done + " / " + total + ")");
            }
            File.Move(part, path, true);
            if (Wrong(i, r, path) is { } bad) { try { File.Delete(path); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } throw new IOException(bad); }
            return path;
        }

        /// <summary>모든 사용자용으로 설치돼 있나. 설치 기록(uninstall.dat)의 범위를 보고, 기록이 없으면 Program Files 아래인지로 앎
        /// (폴더를 직접 고른 모든 사용자용 설치를 '나만'으로 잘못 보면 업데이트가 사용자 폴더에 하나 더 깔리고, 쓰던 것은 옛 버전으로 남음)</summary>
        internal static bool ForAll(string exe)
        {
            string scope = Recorded(Path.GetDirectoryName(exe), "scope"); if (!string.IsNullOrEmpty(scope)) return scope == "all";
            return new[] { Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86 }.Select(Environment.GetFolderPath).Any(d => d.Length > 0 && exe.StartsWith(d.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase));
        }
        /// <summary>그 폴더의 설치 기록에서 값 하나 (기록이 없으면 null)</summary>
        static string Recorded(string dir, string key)
        {
            try { string f = Path.Combine(dir ?? "", "uninstall.dat"); return File.Exists(f) ? File.ReadAllLines(f, System.Text.Encoding.UTF8).FirstOrDefault(l => l.StartsWith(key + "=", StringComparison.Ordinal))?.Substring(key.Length + 1).Trim() : null; }
            catch (Exception) { return null; }
        }
        /// <summary>업데이트할 때 설치 프로그램에 줄 인자: 지금 범위 · 지금 폴더 그대로 (폴더는 설치 기록이 있을 때만)</summary>
        internal static string SetupArgs(string exe, bool run)
        {
            string dir = (Path.GetDirectoryName(exe) ?? "").TrimEnd('\\');
            return "/S" + (ForAll(exe) ? " /allusers" : " /me") + (Recorded(dir, "name") != null && dir.Length > 3 ? " \"/D=" + dir + "\"" : "") + (run ? " /run" : "");
        }

        /// <summary>설치를 시작 (뒤이어 앱을 끝낼 것). 권한 요청을 취소하면 OperationCanceledException</summary>
        public static void Install(UpdateInfo i, string file)
        {
            if (i.Apply != null) { i.Apply(file); return; }
            string exe = Path.GetFullPath(Environment.ProcessPath ?? Application.ExecutablePath);
            if (_hold == null || !_hold.Name.Equals(Path.GetFullPath(file), StringComparison.OrdinalIgnoreCase)) throw new IOException(Unsure(i));   // 확인하고 붙잡아 둔 그 파일만
            if (file.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) { SwapPortable(file, exe, i.Relaunch); return; }
            bool all = ForAll(exe);
            var psi = new ProcessStartInfo(file, SetupArgs(exe, i.Relaunch)) { UseShellExecute = true, WorkingDirectory = Path.GetTempPath() };
            if (all && !Environment.IsPrivilegedProcess) psi.Verb = "runas";
            try { Process.Start(psi); }
            catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223) { throw new OperationCanceledException(); }
        }

        /// <summary>포터블: 쓰는 중인 파일도 이름은 바꿀 수 있으므로 옛 파일을 .old 로 밀어내고 새 파일을 넣는다. 도중에 실패하면 모두 되돌림</summary>
        static void SwapPortable(string zip, string exe, bool run)
        {
            string dir = Path.GetDirectoryName(exe), tmp = Path.Combine(Path.GetDirectoryName(zip), Path.GetFileNameWithoutExtension(zip));
            if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
            ZipFile.ExtractToDirectory(zip, tmp);
            string root = Path.GetDirectoryName(Directory.GetFiles(tmp, Path.GetFileName(exe), SearchOption.AllDirectories).FirstOrDefault() ?? throw new IOException(Path.GetFileName(exe) + " ?"));
            var moved = new List<string>(); var added = new List<string>();
            try
            {
                foreach (var f in Directory.GetFiles(root, "*", SearchOption.AllDirectories))
                {
                    string rel = Path.GetRelativePath(root, f), dst = Path.Combine(dir, rel);
                    if (rel.StartsWith("data\\", StringComparison.OrdinalIgnoreCase)) continue;   // 설정은 건드리지 않음
                    Directory.CreateDirectory(Path.GetDirectoryName(dst));
                    if (File.Exists(dst)) { File.Move(dst, dst + ".old", true); moved.Add(dst); }
                    File.Copy(f, dst); added.Add(dst);
                }
            }
            catch
            {
                foreach (var d in added) try { File.Delete(d); } catch { }
                foreach (var d in moved) try { File.Move(d + ".old", d, true); } catch { }
                throw;
            }
            try { Directory.Delete(tmp, true); } catch { }
            // 옛 프로세스가 끝난 뒤 새 버전을 열고 .old 를 지움 (한 번만 켜지는 앱이라 먼저 켜면 옛 창으로 넘어가 버림)
            string q(string s) => "'" + s.Replace("'", "''") + "'";
            string ps = "Wait-Process -Id " + Environment.ProcessId + " -Timeout 30 -ErrorAction SilentlyContinue; " + (run ? "Start-Process -FilePath " + q(exe) + "; " : "") + "Start-Sleep 1; "
                + string.Join("; ", moved.Select(d => "Remove-Item -LiteralPath " + q(d + ".old") + " -Force -ErrorAction SilentlyContinue"));
            Process.Start(new ProcessStartInfo("powershell.exe", "-NoProfile -WindowStyle Hidden -EncodedCommand " + Convert.ToBase64String(System.Text.Encoding.Unicode.GetBytes(ps))) { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Path.GetTempPath() });
        }

        static Form _open;
        /// <summary>업데이트 창. known = 이미 확인한 릴리스 (없으면 창이 열리면서 확인)</summary>
        public static void Show(IWin32Window owner, UpdateInfo i, UpdateRelease known = null)
        {
            if (_open is { IsDisposed: false }) { _open.Activate(); return; }
            using var f = new UpdateWindow(i, known); _open = f;
            try { f.ShowDialog(owner); } finally { _open = null; }
        }
    }

    public sealed class UpdateWindow : Form
    {
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int a, ref int v, int s);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern uint PrivateExtractIcons(string file, int index, int cx, int cy, IntPtr[] icons, uint[] ids, uint n, uint flags);
        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);
        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] static extern int SetWindowTheme(IntPtr h, string app, string id);

        readonly UpdateInfo _i; UpdateRelease _r; readonly bool _demo;
        readonly Label _head, _sub, _note, _status; readonly RichTextBox _notes; readonly Panel _bar; readonly Button _go, _close;
        readonly CancellationTokenSource _cts = new CancellationTokenSource();
        readonly Color _back, _field, _text, _subc; double _p; bool _working;
        string Tx(string ko, string en) => _i.English ? en : ko;
        int D(int v) => v * DeviceDpi / 96;

        public UpdateWindow(UpdateInfo i, UpdateRelease known, bool demo = false)
        {
            _i = i; _r = known; _demo = demo;
            _back = i.Dark ? Color.FromArgb(24, 25, 29) : Color.FromArgb(249, 249, 250); _field = i.Dark ? Color.FromArgb(45, 46, 52) : Color.White;
            _text = i.Dark ? Color.FromArgb(235, 235, 238) : Color.FromArgb(28, 28, 30); _subc = i.Dark ? Color.FromArgb(160, 160, 166) : Color.FromArgb(96, 96, 102);
            var font = i.Font ?? new Font("Malgun Gothic", 9.5f);
            Text = i.App + Tx(" 업데이트", " update"); Font = font; BackColor = _back; ForeColor = _text; AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = MinimizeBox = false; ShowInTaskbar = false; StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(D(560), D(460));
            try { Icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath ?? Application.ExecutablePath); } catch { }

            int w = ClientSize.Width - D(48);
            var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 6, BackColor = _back, Padding = new Padding(D(24), D(18), D(24), D(16)) };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            for (int k = 0; k < 6; k++) root.RowStyles.Add(k == 2 ? new RowStyle(SizeType.Percent, 100) : new RowStyle(SizeType.AutoSize));
            var top = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, Dock = DockStyle.Top, BackColor = _back, Margin = new Padding(0, 0, 0, D(10)) };
            var pic = new PictureBox { Size = new Size(D(48), D(48)), SizeMode = PictureBoxSizeMode.Zoom, BackColor = _back, Margin = new Padding(0, 0, D(14), 0), Image = BigIcon(D(48)) };
            _head = new Label { AutoSize = true, MaximumSize = new Size(w - D(64), 0), Font = new Font(font.FontFamily, font.Size + 5, FontStyle.Bold), ForeColor = _text, BackColor = _back, Margin = new Padding(0, 0, 0, D(3)), UseMnemonic = false };
            _sub = new Label { AutoSize = true, MaximumSize = new Size(w - D(64), 0), ForeColor = _subc, BackColor = _back, Margin = Padding.Empty, UseMnemonic = false };
            var tx = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, BackColor = _back, Margin = Padding.Empty };
            tx.Controls.Add(_head); tx.Controls.Add(_sub); top.Controls.Add(pic, 0, 0); top.Controls.Add(tx, 1, 0);
            _note = new Label { AutoSize = true, MaximumSize = new Size(w, 0), MinimumSize = new Size(w, 0), ForeColor = _text, BackColor = Mix(_back, i.Accent, i.Dark ? 0.22 : 0.12), Padding = new Padding(D(12), D(9), D(12), D(9)), Margin = new Padding(0, 0, 0, D(12)), Text = i.Note, Visible = false, UseMnemonic = false };
            _notes = new RichTextBox { Dock = DockStyle.Fill, ReadOnly = true, BorderStyle = BorderStyle.None, BackColor = _back, ForeColor = _text, Font = font, DetectUrls = false, TabStop = false, Margin = Padding.Empty, AccessibleName = Tx("달라진 점", "What changed") };
            if (i.Dark) _notes.HandleCreated += (s, e) => { try { SetWindowTheme(_notes.Handle, "DarkMode_Explorer", null); } catch { } };   // 어두운 스크롤 막대
            _bar = new Panel { Height = D(6), Width = w, Margin = new Padding(0, D(12), 0, 0), BackColor = _field, Visible = false };
            _bar.Paint += (s, e) => { using var b = new SolidBrush(i.Accent); e.Graphics.FillRectangle(b, 0, 0, (int)(_bar.Width * _p), _bar.Height); };
            _status = new Label { AutoSize = true, MaximumSize = new Size(w, 0), ForeColor = _subc, BackColor = _back, Margin = new Padding(0, D(8), 0, 0), UseMnemonic = false };
            _go = Btn(Tx("지금 업데이트", "Update now"), true); _close = Btn(Tx("닫기", "Close"), false); _go.Visible = false;
            var btns = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, AutoSize = true, Dock = DockStyle.Top, BackColor = _back, Margin = new Padding(0, D(12), 0, 0) };
            btns.Controls.Add(_go); btns.Controls.Add(_close);
            root.Controls.Add(top, 0, 0); root.Controls.Add(_note, 0, 1); root.Controls.Add(_notes, 0, 2); root.Controls.Add(_bar, 0, 3); root.Controls.Add(_status, 0, 4); root.Controls.Add(btns, 0, 5);
            Controls.Add(root); CancelButton = _close; ActiveControl = _close;

            _close.Click += (s, e) => Close();
            _go.Click += async (s, e) => { if (_r?.Ver == null) await Check(); else await Go(); };
            FormClosing += (s, e) => _cts.Cancel();
            if (_r != null) ShowNew(); else { Checking(); Shown += async (s, e) => await Check(); }
        }

        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); int v = _i.Dark ? 1 : 0; try { DwmSetWindowAttribute(Handle, 20, ref v, 4); } catch { } }

        Button Btn(string t, bool primary)
        {
            var b = new Button { Text = t, AutoSize = true, FlatStyle = FlatStyle.Flat, Padding = new Padding(D(10), D(4), D(10), D(4)), Margin = new Padding(D(8), 0, 0, 0), BackColor = primary ? _i.Accent : _field, ForeColor = primary ? (_i.Dark ? Color.FromArgb(16, 17, 20) : Color.White) : _text, UseVisualStyleBackColor = false };
            b.FlatAppearance.BorderColor = primary ? _i.Accent : Mix(_field, _text, 0.18); return b;
        }
        static Color Mix(Color a, Color b, double k) => Color.FromArgb((int)(a.R + (b.R - a.R) * k), (int)(a.G + (b.G - a.G) * k), (int)(a.B + (b.B - a.B) * k));
        static Image BigIcon(int px)
        {
            var h = new IntPtr[1];
            try { if (PrivateExtractIcons(Environment.ProcessPath, 0, px, px, h, new uint[1], 1, 0) == 0 || h[0] == IntPtr.Zero) return null; using var ic = Icon.FromHandle(h[0]); return ic.ToBitmap(); }
            catch { return null; } finally { if (h[0] != IntPtr.Zero) DestroyIcon(h[0]); }
        }
        static string Mb(long b) => (b / 1048576.0).ToString("0.0") + " MB";

        void Checking() { _head.Text = Tx("새 버전을 확인하는 중…", "Checking for a new version…"); _sub.Text = Tx("지금 버전 v", "Version v") + _i.Version; }

        async Task Check()
        {
            _go.Visible = false; _status.Text = ""; Checking();
            var r = await UpdateCore.Latest(_i);
            if (IsDisposed) return;
            if (r.Error != null)
            {
                _head.Text = Tx(_i.App + " 의 새 버전을 확인하지 못했습니다", "Couldn't check for a new version of " + _i.App);
                _status.Text = r.Error; _r = null; _go.Text = Tx("다시 확인", "Check again"); _go.Visible = true; return;
            }
            if (r.Ver > UpdateCore.Parse(_i.Version)) { _r = r; ShowNew(); return; }
            _head.Text = Tx(_i.App + " 최신 버전을 쓰고 있습니다", _i.App + " is up to date");
            if (r.Ver == UpdateCore.Parse(_i.Version)) Notes(r.Notes);
        }

        void ShowNew()
        {
            _head.Text = Tx(_i.App + " " + _r.VerText + " 버전이 나왔습니다", _i.App + " " + _r.VerText + " is available");
            _sub.Text = Tx("지금 버전 v" + _i.Version + " → 새 버전 v" + _r.VerText, "v" + _i.Version + " → v" + _r.VerText) + (_r.Size > 0 ? "  ·  " + Mb(_r.Size) : "");
            _note.Visible = !string.IsNullOrEmpty(_i.Note); Notes(_r.Notes);
            _go.Text = Tx("지금 업데이트", "Update now"); _go.Visible = _r.FileUrl != null || _demo; _close.Text = Tx("나중에", "Later");
            if (!_go.Visible) _status.Text = Tx("이 릴리스에 설치 파일이 없습니다", "This release has no installer");
            else Blocked();
        }

        bool Blocked() { string why = _demo ? null : _i.Block?.Invoke(); _status.ForeColor = why != null ? _i.Accent : _subc; if (why != null) _status.Text = why; return why != null; }

        public async Task Go()
        {
            if (_working || _demo || Blocked()) return;
            _working = true; _go.Enabled = false; _close.Text = Tx("취소", "Cancel"); _p = 0; _bar.Visible = true;
            string name = _i.App + " " + _r.VerText;
            try
            {
                _status.Text = Tx(name + " 받는 중…", "Downloading " + name + "…");
                string f = await UpdateCore.Download(_i, _r, new Progress<double>(p =>
                {
                    if (IsDisposed || !_working) return;
                    _p = p; _bar.Invalidate(); _status.Text = Tx(name + " 받는 중… ", "Downloading " + name + "… ") + (int)(p * 100) + "%" + (_r.Size > 0 ? "  (" + Mb((long)(_r.Size * p)) + " / " + Mb(_r.Size) + ")" : "");
                }), _cts.Token);
                if (IsDisposed) return;
                if (Blocked()) { Reset(false); return; }
                _working = false; _close.Enabled = false; _status.Text = _i.Relaunch ? Tx(_i.App + " 새 버전을 설치하는 중… 끝나면 다시 열립니다.", "Installing " + _i.App + "… it will reopen when done.")
                    : Tx(_i.App + " 새 버전을 설치하는 중… 끝나도 다시 켜지지 않습니다.", "Installing " + _i.App + "… it will stay closed when done.");
                await Task.Run(() => UpdateCore.Install(_i, f));
                _i.Quit();
            }
            catch (OperationCanceledException) { if (!IsDisposed && !_cts.IsCancellationRequested) { _status.Text = Tx("관리자 권한 요청을 취소해 업데이트하지 않았습니다. 지금 버전을 그대로 씁니다.", "Not updated because the administrator prompt was cancelled. You still have the current version."); Reset(true); } }
            catch (Exception ex) { if (IsDisposed) return; _status.Text = Tx("업데이트하지 못했습니다: ", "Update failed: ") + ex.GetBaseException().Message; Reset(true); }
        }
        void Reset(bool retry) { _working = false; _bar.Visible = false; _go.Enabled = _close.Enabled = true; _close.Text = Tx("나중에", "Later"); if (retry) _go.Text = Tx("다시 시도", "Try again"); }

        /// <summary>릴리스 글에서 지금 언어 부분만 (한국어 --- 영어)</summary>
        static string PickLang(string md, bool en)
        {
            md = (md ?? "").Replace("\r", "");
            var parts = Regex.Split(md, @"\n\s*(?:---+|\*\*\*+)\s*\n").Where(p => p.Trim().Length > 0).ToArray();
            if (parts.Length < 2) return md;
            bool Ko(string p) => p.Count(c => c >= 0xAC00 && c <= 0xD7A3) * 2 > p.Count(c => c < 128 && char.IsLetter(c));
            var pick = parts.Where(p => Ko(p) != en).ToArray();
            return pick.Length > 0 ? string.Join("\n\n", pick) : md;
        }
        void Notes(string md)
        {
            _notes.Clear(); var bold = new Font(Font, FontStyle.Bold); var h = new Font(Font.FontFamily, Font.Size + 2, FontStyle.Bold);
            foreach (var raw in PickLang(md, _i.English).Split('\n'))
            {
                string line = raw.TrimEnd(), b = line.TrimStart(); int sp = line.Length - b.Length; bool head = b.StartsWith("#"); if (head) b = b.TrimStart('#', ' ');
                if (b.StartsWith("- ") || b.StartsWith("* ")) { b = b.Substring(2); Put(new string(' ', sp) + "•  ", Font, _i.Accent); }
                b = Regex.Replace(Regex.Replace(b, @"!\[[^\]]*\]\([^)]*\)", ""), @"\[([^\]]+)\]\([^)]+\)", "$1").Replace("`", "");
                if (b.Length == 0 && _notes.TextLength == 0) continue;
                var seg = b.Split("**"); for (int k = 0; k < seg.Length; k++) Put(seg[k], head ? h : k % 2 == 1 ? bold : Font, _text);
                Put("\n", Font, _text);
            }
            _notes.SelectionStart = 0; _notes.ScrollToCaret();
        }
        void Put(string s, Font f, Color c) { if (s.Length == 0) return; _notes.SelectionStart = _notes.TextLength; _notes.SelectionLength = 0; _notes.SelectionFont = f; _notes.SelectionColor = c; _notes.AppendText(s); }
    }
}
