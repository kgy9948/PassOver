// PassOver — 리눅스. 화면 없이 부르면(passover send …) 명령줄, 아니면 창
using NowKit;
using NowKit.UI;

namespace ShareNow.Linux;

static class Program
{
    /// <summary>명령줄(cli/PassCli.cs)이 아는 명령</summary>
    static readonly HashSet<string> Own = new() { "send", "text", "clip", "recv", "receive", "daemon", "link", "share", "list", "ls", "pin", "pair", "untrust", "add-peer", "memo", "recall", "kept", "rule", "rules", "folder", "folders", "config", "service", "web" };
    [STAThread]
    static int Main(string[] args)
    {
        var meta = new AppMeta
        {
            Name = "PassOver", Repo = "kgy9948/PassOver", Brand = System.Drawing.Color.FromArgb(0x36, 0x47, 0xC9), BrandDark = System.Drawing.Color.FromArgb(0x86, 0x91, 0xDF), DescKo = "기기끼리 파일 · 글 · 폴더 주고받기", DescEn = "Send files, text and folders between devices",
            UpdateKo = "설치하는 동안 이 컴퓨터는 파일을 받을 수 없고, 만들어 둔 QR · 링크는 끝납니다. 받은 파일과 기억한 기기는 그대로입니다.", UpdateEn = "While it installs, this computer cannot receive files, and QR codes and links you made stop working. Received files and remembered devices are kept.",
            Categories = "Network;FileTransfer;", CanAutostart = true, Boot = () => (BootScene.Light, BootScene.Dark, BootScene.Ms, BootScene.Parts),
        };
        if (args.Length > 0 && Own.Contains(args[0])) { Ready(meta); return PassCli.Run(args).GetAwaiter().GetResult(); }
        return NowApp.Run(args, meta, () => new MainWindow(), null, () => { Ready(meta); PassCli.Run(new[] { "help" }).GetAwaiter().GetResult(); });
    }
    static void Ready(AppMeta m) { Kit.Meta = m; I18n.Init(Kit.Get("lang", "auto")); PassCli.Lang = I18n.En ? "en" : "ko"; PassCli.SelfPath = Kit.LaunchPath; PassCli.More = I18n.Tx("이 앱의 명령 (창 없이)", "Commands of this app (no window)"); }
}
