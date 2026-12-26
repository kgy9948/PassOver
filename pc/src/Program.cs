// ShareNow (Windows)
//   ShareNow.exe                 창 열기 (이미 켜져 있으면 그 창을 앞으로)
//   ShareNow.exe --tray          트레이로만 켜기 (Windows 시작할 때)
//   ShareNow.exe --send <파일…>  보낼 파일로 올려 두고 창 열기 (탐색기 '보내기' 메뉴)
//   ShareNow.exe status · receive on|off · port <번호> [--json]  켜져 있는 ShareNow 에게 묻기 (Commands.cs)
//   ShareNow.exe --labs-restore  실험실이 바꾼 시스템 값을 원래대로 (제거할 때)
//   ShareNow.exe shot <png> <페이지> [light|dark]   (개발용) 창을 그려 저장
using System.IO.Pipes;
using System.Text;

namespace ShareNow.App;

static class Program
{
    public static string Version => Settings.Version;
    /// <summary>시험용 실행 (설정 폴더를 따로 준 경우): 사용자가 켜 둔 ShareNow 와 섞이지 않게</summary>
    static bool Test => Environment.GetEnvironmentVariable("SHARENOW_HOME") is { Length: > 0 };
    /// <summary>시험용끼리도 설정 폴더가 다르면 따로 켜지게</summary>
    internal static string TestTag => !Test ? "" : ".test" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(Path.GetFullPath(Environment.GetEnvironmentVariable("SHARENOW_HOME")).ToLowerInvariant())))[..8];
    static string PipeName => "ShareNow-" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(Environment.UserDomainName + "\\" + Environment.UserName)))[..12] + TestTag;

    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(int pid);
    [STAThread]
    static int Main(string[] args)
    {
        // 옛 이름(ShareNow.exe)으로 켜졌으면 새 exe 로 (옛 포터블판의 업데이트가 옛 이름을 다시 켬)
        if (NowKit.Renamed.Handover(args, "PassOver", new[] { "ShareNow" }, out int hc, args.Length > 0 && (!args[0].StartsWith('-') || args[0] == "--labs-restore"))) return hc;
        if (args.Length >= 2 && args[0] == "shot") return Shot(args);
        if (Commands.Handle(args) is >= 0 and int code) return code;   // 명령줄 (status · receive · port)
        // 제거할 때 (setup.ini cleanup.exec): 실험실이 바꾼 시스템 값을 원래대로. 창 없이 끝남
        if (args.Length >= 2 && args[0] == "--hotspot-check") { File.WriteAllText(args[1], Hotspot.WhyNot() ?? "ok"); return 0; }   // 켤 수 있는지 읽기만 (진단)
        if (args.Length >= 1 && args[0] == "--labs-restore")
        {
            // 제거할 때 (설치 프로그램 cleanup.exec): 실험실 되돌리기 + 탐색기 '보내기' 메뉴의 ShareNow 항목 지우기
            try { foreach (var f in Directory.EnumerateFiles(Environment.GetFolderPath(Environment.SpecialFolder.SendTo), "*.lnk").Where(x => Path.GetFileName(x).StartsWith("PassOver") || Path.GetFileName(x).StartsWith("ShareNow"))) File.Delete(f); } catch { }
            try { var us = Settings.Load(); if (us.UpnpPort > 0) Upnp.RemoveAsync(us, CancellationToken.None).Wait(TimeSpan.FromSeconds(10)); } catch { }   // 공유기에 열어 둔 포트 닫기
            return SysLabs.RestoreAll().Count == 0 ? 0 : 1;
        }
#if DEBUG
        if (args.Length >= 2 && args[0] == "--labs-selftest") { File.WriteAllText(args[1], SysLabs.SelfTest()); return 0; }
        if (args.Length >= 2 && args[0] == "--labs-warnshot") { ApplicationConfiguration.Initialize(); I18n.Set("ko"); Pal.Cur = Pal.DarkPal;
            LabWarnForm.Shot(args[1], "주고받는 동안 Wi-Fi 절전 끄기", "• 지금 전원 계획 (8c5e...) 의 '무선 어댑터 설정 › 절전 모드'\n   (powercfg 19cbb8fa-5279-450e-9fac-8a3d5fedd0c1 / 12bbebe6-58d6-4636-95bb-3217ef867c1a)\n• 전원 연결 3 → 0, 배터리 3 → 0", "• 전송 중에는 배터리가 조금 더 빨리 닳습니다.\n• 회사 PC 는 막혀 있을 수 있습니다.", "• 이 스위치 끄기 · 모두 되돌리기\n   powercfg /setacvalueindex SCHEME_CURRENT 19cbb8fa-5279-450e-9fac-8a3d5fedd0c1 12bbebe6-58d6-4636-95bb-3217ef867c1a 3"); return 0; }
#endif
        using var mutex = new Mutex(true, @"Local\ShareNow.App" + TestTag, out bool first);
        if (!first)
        {
            // 이미 켜진 ShareNow 에 넘기고 끝
            try
            {
                using var c = new NamedPipeClientStream(".", PipeName, PipeDirection.Out);
                c.Connect(3000); AllowSetForegroundWindow(-1);   // 켜져 있는 쪽이 자기 창을 앞으로 가져올 수 있게
                var msg = Encoding.UTF8.GetBytes(string.Join("\n", args.Length == 0 ? new[] { "--show" } : args));
                c.Write(msg); c.Flush();
            }
            catch { }
            return 0;
        }
        ApplicationConfiguration.Initialize();
        var s = Settings.Load();
        I18n.Set(s.Lang);
        Pal.Cur = Pal.For(s.Theme);
        var app = new App(s, args);
        _ = Task.Run(() => PipeLoop(app));
        if (!Test)
        {
            string a = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            NowKit.Renamed.Settle("PassOver", new[] { "ShareNow" }, new[] { (Path.Combine(a, "ShareNow"), Path.Combine(a, "PassOver")) }, null, null);
            App.OldSendTo();
            NowKit.TakeOver.Port(NowKit.PortFile.Folder, "sharenow");
        }
        Application.Run(app);
        return 0;
    }

    static async Task PipeLoop(App app)
    {
        while (true)
        {
            try
            {
                using var p = new NamedPipeServerStream(PipeName, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
                await p.WaitForConnectionAsync();
                using var r = new StreamReader(p, Encoding.UTF8);
                var args = (await r.ReadToEndAsync()).Split('\n', StringSplitOptions.RemoveEmptyEntries);
                app.Post(() => app.HandleArgs(args, true));
            }
            catch { await Task.Delay(500); }
        }
    }

    static int Shot(string[] args)
    {
        ApplicationConfiguration.Initialize();
        Environment.SetEnvironmentVariable("SHARENOW_HOME", Path.Combine(Path.GetTempPath(), "PassOver-shot"));
        var s = Settings.Load(); s.Lang = args.Length > 4 ? args[4] : "ko"; I18n.Set(s.Lang);
        s.Name = L("내 PC", "My PC"); s.GistToken = ""; s.SaveDir = @"D:\Downloads\PassOver";
        s.Theme = args.Length > 3 ? args[3] : "light"; Pal.Cur = Pal.For(s.Theme);
        var app = new App(s, new[] { "--shot" });
        if (args.Length > 2 && args[2] == "ask") return AskForm.Shot(app, args[1]);
        if (args.Length > 2 && args[2].StartsWith("setup")) return SetupForm.Shot(app, args[1], args[2].Length > 5 ? args[2][5] - '0' : 0);
        using var f = new MainForm(app) { StartPosition = FormStartPosition.Manual, Location = new System.Drawing.Point(-4000, -4000), ShowInTaskbar = false };
        if (args.Length > 5 && int.TryParse(args[5], out int h)) f.Height = h;   // shot <png> <page> <theme> <lang> <height>: 아래쪽 칸까지 찍기
        f.Show(); f.ShowPage(args.Length > 2 ? args[2] : "home");
        for (int i = 0; i < 15; i++) { Application.DoEvents(); Thread.Sleep(100); }
        using var bmp = new System.Drawing.Bitmap(f.Width, f.Height);
        f.DrawToBitmap(bmp, new System.Drawing.Rectangle(0, 0, f.Width, f.Height));
        bmp.Save(args[1], System.Drawing.Imaging.ImageFormat.Png);
        app.Shutdown();
        return 0;
    }
}
