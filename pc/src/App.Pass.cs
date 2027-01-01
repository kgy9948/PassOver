// 앱 본체 (1.11.0 에서 더한 것): 켜지면 보내기 · 끊긴 것 이어 보내기 · 보낸 것 거두기 · 폴더 짝 알아서 맞추기(실험실)
namespace ShareNow.App;

public sealed partial class App
{
    System.Windows.Forms.Timer _waitTimer, _pairTimer;
    readonly Dictionary<string, DateTime> _waitNext = new(); bool _waitBusy;
    /// <summary>지금 보내고 있는 기다림 묶음</summary>
    public readonly HashSet<string> WaitSending = new();

    /// <summary>켜지면 보내기: 상대가 보이거나 닿으면 하나씩 보냄. 원본이 바뀌었으면 보내지 않고 알림</summary>
    public async void WaitTick(bool now = false)
    {
        if (_waitBusy || _shot) return;
        _waitBusy = true;
        try
        {
            foreach (var w in Wait.Items)
            {
                if (!now && _waitNext.TryGetValue(w.Id, out var t) && DateTime.Now < t) continue;
                if (Outgoing.Any(x => x.Active && x.Info?.Xid == w.Xid)) continue;
                string was = w.Hold, url = await Task.Run(() => Wait.Ready(S, w, Node.Disc.Peers.Where(p => p.Id == w.PeerId).Select(p => p.BaseUrl)));
                if (w.Hold != was && w.Hold is "changed" or "gone" && w.Hold != was)
                    Notify(L($"기다리던 묶음을 멈췄습니다 · {w.Label}", $"Waiting bundle paused · {w.Label}"), WaitText(w), () => ShowMain("home"));
                if (url == null) { _waitNext[w.Id] = DateTime.Now.AddSeconds(15); continue; }
                await SendWaiting(w, url);
            }
        }
        catch { }
        finally { _waitBusy = false; }
    }

    /// <summary>기다리던 묶음 하나를 보냄. 끊기면 그대로 두고 다음에 이어서, 거절 · 다른 문제면 멈춰 둠</summary>
    public async Task SendWaiting(WaitItem w, string url)
    {
        if (!WaitSending.Add(w.Id)) return;
        try
        {
            if (w.Text != null) { try { await Client.SendText(S, url, w.PeerId, w.Text); History.Add(new HistItem { Out = true, Peer = w.PeerName, PeerId = w.PeerId, Title = "✉ " + Short(w.Text), Ok = true, State = L("보냄", "Sent"), Text = w.Text }); w.Text = null; Wait.Save(); } catch (Exception ex) { if (Client.IsNetError(ex)) { _waitNext[w.Id] = DateTime.Now.AddSeconds(30); return; } Wait.Stop(w, "fail", ex.Message); return; } }
            if (w.Files.Count == 0) { Wait.Remove(w); return; }
            var info = new SendInfo { Xid = w.Xid, Title = w.Title, Note = w.Note, Dirs = w.Dirs }; bool resume = w.Started; info.Asked = () => { if (!w.Started) { w.Started = true; Wait.Save(); } };
            var x = await SendTo(url, w.PeerId, w.PeerName, w.Files.Select(f => f.Path).ToList(), w.Files.Select(f => f.Name).ToList(), info, resume);
            if (x.Done || x.Cts.IsCancellationRequested) Wait.Remove(w);
            else if (x.NetLost) _waitNext[w.Id] = DateTime.Now.AddSeconds(30);
            else Wait.Stop(w, "no", x.State);
        }
        finally { WaitSending.Remove(w.Id); Changed?.Invoke(); }
    }

    public static string WaitText(WaitItem w) => w.Hold switch
    {
        "changed" => L("올려 둔 뒤 원본이 바뀌었습니다: ", "The original changed since you queued it: ") + w.HoldText,
        "gone" => L("원본이 그 자리에 없습니다: ", "The original is no longer there: ") + w.HoldText,
        "old" => L("상대 기기의 PassOver 가 1.11.0 보다 옛 버전이라 혼자 보내지 않습니다", "The other device has a version before 1.11.0, so it is not sent on its own"),
        "no" or "fail" => w.HoldText,
        _ => w.Started ? L("끊긴 데부터 이어 보내려고 기다리는 중", "Waiting to continue where it stopped") : L("켜지기를 기다리는 중 · 파일은 있던 자리에 그대로 두세요", "Waiting for it to come on · leave the files where they are"),
    };

    /// <summary>끊긴 묶음을 '켜지면 이어 보내기' 로</summary>
    public void GoOnLater(HistItem h)
    {
        var w = Wait.Add(h.PeerId, h.Peer, h.Paths, h.Names, h.Bundle, h.Note, null);
        w.Xid = h.Xid; w.Started = true; Wait.Save(); History.Update(h.Xid, true, x => x.CanGoOn = false); WaitTick(true);
    }

    /// <summary>맡긴 것을 도로 물림</summary>
    public async Task<string> TakeKept(HistItem h)
    {
        if (await Client.FindRoute(S, h.Keeper, Node.Disc.Peers.Where(p => p.Id == h.Keeper).Select(p => p.BaseUrl).Append(h.Base), true) is not { } way) throw new IOException(L("맡은 기기에 닿지 않습니다. 켜져 있어야 물릴 수 있습니다.", "The keeping device can't be reached. It has to be on."));
        string st = await Client.TakeKept(S, way.url, h.Keeper, h.Xid); History.Update(h.Xid, true, x => { x.Keeper = null; if (st == "back") { x.State = L("맡긴 것을 도로 물림", "Taken back from the keeper"); x.Ok = false; } }); Changed?.Invoke(); return st;
    }

    /// <summary>보낸 것 거두기: 먼저 물어보고(몇 개나 되는지), 시키면 거둠</summary>
    public async Task<RecallResult> Recall(HistItem h, bool take)
    {
        string url = Node.Disc.Peers.FirstOrDefault(p => p.Id == h.PeerId)?.BaseUrl; bool paired = S.Trusted.Any(t => t.Id == h.PeerId);
        if (paired) url = (await Client.FindRoute(S, h.PeerId, new[] { url, h.Base }))?.url;
        url ??= paired ? null : h.Base;
        if (url == null) throw new IOException(L("상대 기기에 닿지 않습니다. 켜져 있어야 거둘 수 있습니다.", "The other device can't be reached. It has to be on to take files back."));
        using var t = new CancellationTokenSource(TimeSpan.FromSeconds(15)); var r = await Client.Recall(S, url, h.PeerId, h.Xid, h.Token, take, t.Token);
        if (take) { History.Update(h.Xid, true, x => { if (r.Taken > 0) x.State = L($"{r.Taken}개를 거둠", $"Took back {r.Taken}"); x.CanTake = false; }); Changed?.Invoke(); }
        return r;
    }

    // ── 실험실 lab.pairAuto: 폴더 짝을 알아서 맞춤 (새 파일 · 한쪽만 바뀐 파일만) ──
    readonly Dictionary<string, DateTime> _pairLast = new(); bool _pairBusy;
    public void StartPairLab()
    {
        _pairTimer?.Dispose(); _pairTimer = null;
        if (_shot || !S.Lab("lab.pairAuto")) return;
        _pairTimer = new System.Windows.Forms.Timer { Interval = 60_000 }; _pairTimer.Tick += (_, _) => PairTick(); _pairTimer.Start(); PairTick();
    }
    async void PairTick()
    {
        if (_pairBusy) return;
        _pairBusy = true;
        try
        {
            foreach (var p in Node.Pairs.List.Where(p => p.State == "on" && p.Dir != null))
            {
                if (_pairLast.TryGetValue(p.Id, out var t) && (DateTime.Now - t).TotalMinutes < 10) continue;
                if (await Client.FindRoute(S, p.PeerId, Node.Disc.Peers.Where(x => x.Id == p.PeerId).Select(x => x.BaseUrl), true) is not { proven: true } way) continue;
                _pairLast[p.Id] = DateTime.Now;
                try
                {
                    var plan = await Node.Pairs.Preview(p, way.url); int left = FolderPairs.SafeOnly(plan); var (done, failed) = plan.Items.Any(i => i.On) ? await Node.Pairs.Apply(p, plan) : (0, 0);
                    Node.Pairs.Note(p, left + failed > 0 ? L($"직접 살펴볼 것 {left + failed}개", $"{left + failed} to look at yourself") : null);
                    if (done > 0) Notify(L("폴더 짝을 맞췄습니다 · ", "Folder pair matched · ") + p.Name, L($"{done}개를 맞췄습니다", $"{done} changes") + (left > 0 ? L($" · 직접 살펴볼 것 {left}개", $" · {left} to look at yourself") : ""), () => ShowMain("devices"));
                }
                catch (Exception ex) { Node.Pairs.Note(p, ex.Message); }
            }
        }
        catch { }
        finally { _pairBusy = false; Changed?.Invoke(); }
    }
}
