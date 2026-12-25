// 명령줄: ShareNow.exe status | receive on|off | port <번호>  (--json 이면 한 줄 JSON)
//   켜져 있는 ShareNow 에게 묻고 창 없이 끝남. 기기 이름 · 파일 이름은 알려 주지 않음 (개수만)
// 포트 알림: 다른 앱이 이 PC 의 포트가 무엇인지 알 수 있게 (NowKit/PORTS.md)
using NamuLabs;
using NowKit;

namespace ShareNow.App;

static class Commands
{
    /// <summary>명령 통로 이름. 시험용(설정 폴더를 따로 준 것)은 설치된 앱의 통로와 섞이지 않게</summary>
    static string Pipe => "PassOver" + Program.TestTag;
    public static int Handle(string[] args)
    {
        if (!CmdPipe.IsCommand(args, "status", "receive", "port")) return -1;
        I18n.Set(Settings.Load().Lang);
        return CmdPipe.Run(Pipe, args, Program.Version, !I18n.En);
    }

    public static void Start(App app)
    {
        if (MiniHttp.LocalOnly) PortFile.UseFolder(Path.Combine(Settings.Dir, "ports"));   // 시험용
        CmdPipe.Serve(Pipe, a => Answer(app, a));
        WritePorts(app.Node);
    }
    public static void Stop() { CmdPipe.Stop(); PortFile.Remove("passover"); }

    static Dictionary<string, object> Answer(App app, string[] a)
    {
        var n = app.Node;
        switch (string.Join(" ", a.Take(a[0] == "port" ? 1 : 2)))
        {
            case "status" when a.Length == 1:
                var inc = n.Transfers; var o = app.Ui(() => app.Outgoing.Where(x => x.Active).Select(x => x.SendStarted != default).ToList()) ?? new();
                return CmdPipe.Ok("version", Program.Version, "running", true, "receiving", n.Receiving,
                    "active", inc.Count(x => x.State == XferState.Receiving) + o.Count(x => x), "waiting", inc.Count(x => x.State == XferState.Asking) + o.Count(x => !x),
                    "devices", n.Disc.Peers.Count, "port", n.Port);
            case "receive on" when a.Length == 2:
            case "receive off" when a.Length == 2:
                bool on = a[1] == "on"; app.Post(() => app.SetReceiving(on)); n.Receiving = on;
                return CmdPipe.Ok("receiving", on, "message", on ? L("파일을 받습니다.", "Receiving is on.") : L("파일을 받지 않습니다. PassOver 를 다시 켜면 다시 받습니다.", "Receiving is off. It turns on again when PassOver restarts."));
            case "port" when a.Length == 2:
                if (!int.TryParse(a[1], out int p) || p < 1024 || p > 65535) return CmdPipe.Fail("bad-value", L("포트는 1024에서 65535 사이로 적어 주세요.", "Please give a port between 1024 and 65535."));
                if (app.Busy) return CmdPipe.Fail("busy", L("파일을 주고받는 중입니다. 끝난 뒤 다시 해 주세요.", "A transfer is running. Try again after it finishes."));
                if (!n.Rebind(p)) return CmdPipe.Fail("port-in-use", L("그 포트는 다른 프로그램이 쓰고 있습니다.", "Another program is using that port."));
                WritePorts(n);
                return CmdPipe.Ok("port", p, "message", L("받는 포트를 바꿨습니다.", "The receiving port was changed."));
        }
        return null;
    }

    static void WritePorts(Node n) => PortFile.Write(new PortApp
    {
        Id = "passover", Name = "PassOver", Version = Program.Version, SetPort = "port {port}",
        Ports =
        {
            new PortInfo { Port = n.Port, Purpose = "파일 받기", PurposeEn = "Receive files", WebPath = "/", WebTitle = "PassOver" },
            new PortInfo { Port = Discovery.UdpPort, Proto = "udp", Purpose = "주변 기기 찾기", PurposeEn = "Find nearby devices" }
        }
    });
}
