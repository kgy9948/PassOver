// (검수용) --shot 으로 화면을 그릴 때의 지어낸 자료. 배포본에서는 쓰이지 않음
using NowKit;
using ShareNow.App;

namespace ShareNow.Linux;

static class Demo
{
    public static Hub Hub()
    {
#if NOWSHOT
        string d = Path.Combine(Path.GetTempPath(), "passover-shot-" + Environment.ProcessId); Directory.CreateDirectory(d); Environment.SetEnvironmentVariable("SHARENOW_HOME", d); Environment.SetEnvironmentVariable("SHARENOW_LOCAL", "1"); File.WriteAllText(Path.Combine(d, "a.txt"), "x");
        var h = new Hub(); h.S.Name = Net.T("서재 노트북", "Study laptop"); h.S.SaveDir = Path.Combine(Kit.Home, "Downloads", "PassOver"); h.S.PairsLooked = true;
        h.S.Trusted = new() { new("pc-1", Net.T("거실 PC", "Living room PC"), "k", "192.168.0.10") { Proves = true, Locks = true, Fresh = true }, new("ph-1", "Galaxy S24", "k", "192.168.0.23") { Proves = true, Locks = true } }; h.S.Keep = true; h.Node.Disc.Fake(new Peer { Id = "pc-1", Name = Net.T("거실 PC", "Living room PC"), Os = "windows", Addr = "192.168.0.10", Port = 47290, Seen = DateTime.Now.AddDays(1) }, new Peer { Id = "x-9", Name = Net.T("작업실 리눅스", "Workshop Linux"), Os = "linux", Addr = "192.168.0.31", Port = 47290, Seen = DateTime.Now.AddDays(1) });
        h.Out.Add(new Sending { Title = Net.T("여름 여행 영상.mp4", "Summer trip.mp4"), To = Net.T("거실 PC", "Living room PC"), State = Net.T("보내는 중", "Sending"), Began = DateTime.Now.AddSeconds(-8), Sent = 412_000_000, Total = 980_000_000 });
        History.Add(new HistItem { Out = false, T = DateTime.Today.AddHours(9.2), Peer = "Galaxy S24", Title = Net.T("영수증 & 견적서.pdf", "Receipts & quote.pdf"), State = Net.T("받음", "Received"), Ok = true, Bytes = 1_840_000, Paths = { Path.Combine(d, "a.txt") } }); History.Add(new HistItem { Out = true, T = DateTime.Today.AddHours(9.6), Peer = Net.T("거실 PC", "Living room PC"), PeerId = "pc-1", Title = Net.T("보고서 폴더", "Report folder"), State = Net.T("보냄", "Sent"), Ok = true, Bytes = 48_200_000, CanTake = true, Paths = { Path.Combine(d, "a.txt") } });
        h.Node.CreateShare(new[] { Path.Combine(d, "a.txt") }, null, TimeSpan.FromMinutes(58)); h.Node.Inbox.Add(new TextMsg { FromName = "Galaxy S24", Text = "https://example.org/map" }); return h;
#else
        throw new NotSupportedException();
#endif
    }
    public static Incoming Ask(Node n) => new() { FromName = "Galaxy S24", FromIp = System.Net.IPAddress.Parse("192.168.0.23"), Bundle = Net.T("여름 여행", "Summer trip"), Note = Net.T("첫날 사진부터 보세요", "Start with the first day"), BaseDir = "~/Downloads/PassOver", State = XferState.Asking, Files = Enumerable.Range(1, 9).Select(i => new InFile { Name = $"IMG_{2040 + i}.jpg", Size = 3_100_000 + i * 90_000 }).ToList() };
}
